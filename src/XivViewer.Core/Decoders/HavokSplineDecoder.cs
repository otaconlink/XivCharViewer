using System.Numerics;
using System.Text;
using Lumina.Data;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Pure-C# decoder for FFXIV .pap animation files containing Havok hkaSplineCompressedAnimation
/// (or hkaInterleavedUncompressedAnimation). Supports POLAR32 (32-bit spherical-octant),
/// THREECOMP40 (40-bit), THREECOMP48 (48-bit) and uncompressed quaternion tracks, plus Cox-de Boor B-spline evaluation.
/// </summary>
public sealed class HavokSplineDecoder
{
    private readonly GameDataService _data;
    private readonly SkeletonDecoder _skeletons;

    public HavokSplineDecoder(GameDataService data, SkeletonDecoder skeletons)
    {
        _data = data;
        _skeletons = skeletons;
    }

    public DecodedAnimation? DecodePap(string papPath, string animName)
    {
        var anim = DecodePapSingle(papPath, animName);

        // Some race-specific .pap files (e.g. Miqo'te dance.pap) only contain a 6-bone tail overlay;
        // fall back to c0101 full-body emote animation when track count is < 20 AND merge the racial tail tracks onto it!
        if ((anim is null || anim.Tracks.Count < 20) && !papPath.Contains("/c0101/", StringComparison.OrdinalIgnoreCase))
        {
            int cIdx = papPath.IndexOf("/c", StringComparison.OrdinalIgnoreCase);
            if (cIdx >= 0 && cIdx + 6 <= papPath.Length)
            {
                string fallback = papPath[..(cIdx + 2)] + "0101" + papPath[(cIdx + 6)..];
                if (_data.FileExists(fallback))
                {
                    var fullBody = DecodePapSingle(fallback, animName);
                    if (fullBody is not null && fullBody.Tracks.Count > (anim?.Tracks.Count ?? 0))
                    {
                        if (anim is not null)
                        {
                            foreach (var (boneName, track) in anim.Tracks)
                            {
                                if (boneName.Contains("sippo", StringComparison.OrdinalIgnoreCase) ||
                                    boneName.Contains("zer", StringComparison.OrdinalIgnoreCase))
                                    fullBody.Tracks[boneName] = track;
                            }
                        }
                        return fullBody;
                    }
                }
            }
        }

        return anim;
    }

    /// <summary>
    /// Decodes only the racial tail tracks (n_sippo_a..e) from FFXIV's official standing idle clip (resident/idle.pap),
    /// giving Miqo'te, Au Ra, and Hrothgar tails their authentic natural hanging S-curve and subtle idle sway
    /// instead of sticking straight out in raw .sklb bind pose.
    /// </summary>
    public DecodedAnimation? DecodeTailIdleClip(int raceCode)
    {
        string papPath = $"chara/human/c{raceCode:D4}/animation/a0001/bt_common/resident/idle.pap";
        if (!_data.FileExists(papPath))
            return null;

        var baseSkel = _skeletons.GetBaseSkeleton(raceCode);
        if (baseSkel is null || baseSkel.FindBone("n_sippo_a") < 0)
            return null;

        var full = DecodeClipFromPap(papPath, baseSkel, clipNameFilter: "cbnm_id0", "TailIdle", raceCode)
                ?? DecodeClipFromPap(papPath, baseSkel, clipNameFilter: null, "TailIdle", raceCode);
        if (full is null)
            return null;

        var tailOnly = new DecodedAnimation
        {
            Name = "TailIdle",
            SourceRaceCode = raceCode,
            Duration = full.Duration,
            NumFrames = full.NumFrames,
            IsAdditive = full.IsAdditive
        };

        foreach (var (boneName, track) in full.Tracks)
        {
            if (boneName.Contains("sippo", StringComparison.OrdinalIgnoreCase))
                tailOnly.Tracks[boneName] = track;
        }

        return tailOnly.Tracks.Count > 0 ? tailOnly : null;
    }

    /// <summary>
    /// Decodes FFXIV's official standing idle (cbnm_id0) or per-weapon battle idle (cbbm_id0)
    /// from resident/idle.pap with cross-race fallback and racial tail merging.
    /// </summary>
    public DecodedAnimation? DecodeInGameIdleClip(int raceCode, string? weaponBtFolder = null)
    {
        bool drawn = !string.IsNullOrWhiteSpace(weaponBtFolder) &&
                     !weaponBtFolder.Equals("bt_common", StringComparison.OrdinalIgnoreCase);
        string folder = drawn ? weaponBtFolder! : "bt_common";
        string clipName = drawn ? "cbbm_id0" : "cbnm_id0";
        string label = drawn ? "Battle Idle" : "Standing Idle";

        int[] fallbacks = raceCode == 101
            ? [101, 201]
            : raceCode % 200 == 1
                ? [raceCode, 101, 201]
                : [raceCode, 201, 101];

        DecodedAnimation? fullBody = null;
        DecodedAnimation? racialOverlay = null;

        foreach (int rc in fallbacks)
        {
            string papPath = $"chara/human/c{rc:D4}/animation/a0001/{folder}/resident/idle.pap";
            if (!_data.FileExists(papPath))
                continue;

            var skel = _skeletons.GetBaseSkeleton(rc);
            if (skel is null) continue;

            var decoded = DecodeClipFromPap(papPath, skel, clipNameFilter: clipName, label, rc)
                       ?? DecodeClipFromPap(papPath, skel, clipNameFilter: null, label, rc);
            if (decoded is null) continue;

            if (decoded.Tracks.Count >= 20)
            {
                fullBody = decoded;
                break;
            }
            if (rc == raceCode && racialOverlay is null)
                racialOverlay = decoded;
        }

        if (fullBody is null)
            return racialOverlay;

        if (racialOverlay is not null)
        {
            foreach (var (boneName, track) in racialOverlay.Tracks)
            {
                if (boneName.Contains("sippo", StringComparison.OrdinalIgnoreCase) ||
                    boneName.Contains("zer", StringComparison.OrdinalIgnoreCase))
                    fullBody.Tracks[boneName] = track;
            }
        }
        return fullBody;
    }

    /// <summary>
    /// Enumerates all official FFXIV in-game idle + /cpose (Change Pose) animations available for the
    /// given race, weapon drawn state, weapon battle folder, and posture (Standing / Sit Chair / Sit Ground / Lie Down).
    /// </summary>
    public List<ChangePoseOption> GetInGameIdlePoseOptions(
        int raceCode,
        IdleStance stance,
        bool weaponDrawn,
        string? weaponBtFolder = null)
    {
        var list = new List<ChangePoseOption>();
        int[] fallbacks = raceCode == 101
            ? [101, 201]
            : raceCode % 200 == 1
                ? [raceCode, 101, 201]
                : [raceCode, 201, 101];

        string? FindPap(string folder, string key)
        {
            foreach (int rc in fallbacks)
            {
                string p = $"chara/human/c{rc:D4}/animation/a0001/{folder}/{key}.pap";
                if (_data.FileExists(p))
                    return p;
            }
            return null;
        }

        if (weaponDrawn && !string.IsNullOrWhiteSpace(weaponBtFolder))
        {
            // Drawn weapon: Pose 0 = job battle idle (cbbm_id0), Pose 1..2 = b_pose01_loop / b_pose02_loop
            string? idlePath = FindPap(weaponBtFolder, "resident/idle");
            if (idlePath is not null)
                list.Add(new ChangePoseOption(0, "Padrão", null, idlePath, "cbbm_id0"));

            for (int n = 1; n <= 2; n++)
            {
                string? lp = FindPap(weaponBtFolder, $"emote/b_pose{n:D2}_loop");
                if (lp is null) continue;
                string? sp = FindPap(weaponBtFolder, $"emote/b_pose{n:D2}_start");
                list.Add(new ChangePoseOption(list.Count, $"/cpose {n}", sp, lp));
            }
            return list;
        }

        switch (stance)
        {
            case IdleStance.Standing:
            {
                string? idlePath = FindPap("bt_common", "resident/idle");
                if (idlePath is not null)
                    list.Add(new ChangePoseOption(0, "Padrão", null, idlePath, "cbnm_id0"));
                for (int n = 1; n <= 7; n++)
                {
                    string? lp = FindPap("bt_common", $"emote/pose{n:D2}_loop");
                    if (lp is null) continue;
                    string? sp = FindPap("bt_common", $"emote/pose{n:D2}_start");
                    list.Add(new ChangePoseOption(list.Count, $"/cpose {n}", sp, lp));
                }
                break;
            }
            case IdleStance.SitChair:
            {
                string? baseSit = FindPap("bt_common", "emote/sit");
                string? baseStart = FindPap("bt_common", "event_base/event_base_chair_start");
                if (baseSit is not null)
                    list.Add(new ChangePoseOption(0, "Padrão", baseStart, baseSit));
                for (int n = 1; n <= 5; n++)
                {
                    string? lp = FindPap("bt_common", $"emote/s_pose{n:D2}_loop");
                    if (lp is null) continue;
                    string? sp = FindPap("bt_common", $"emote/s_pose{n:D2}_start");
                    list.Add(new ChangePoseOption(list.Count, $"/cpose {n}", sp, lp));
                }
                break;
            }
            case IdleStance.SitGround:
            {
                string? baseJmn = FindPap("bt_common", "emote/jmn");
                string? baseStart = FindPap("bt_common", "event_base/event_base_ground_start");
                if (baseJmn is not null)
                    list.Add(new ChangePoseOption(0, "Padrão", baseStart, baseJmn));
                for (int n = 1; n <= 5; n++)
                {
                    string? lp = FindPap("bt_common", $"emote/j_pose{n:D2}_loop");
                    if (lp is null) continue;
                    string? sp = FindPap("bt_common", $"emote/j_pose{n:D2}_start");
                    list.Add(new ChangePoseOption(list.Count, $"/cpose {n}", sp, lp));
                }
                break;
            }
            case IdleStance.LieDown:
            {
                string? baseLie = FindPap("bt_common", "emote/bed_liedown_loop");
                string? baseStart = FindPap("bt_common", "emote/bed_liedown_start");
                if (baseLie is not null)
                    list.Add(new ChangePoseOption(0, "Padrão", baseStart, baseLie));
                for (int n = 1; n <= 4; n++)
                {
                    string? lp = FindPap("bt_common", $"emote/l_pose{n:D2}_loop");
                    if (lp is null) continue;
                    string? sp = FindPap("bt_common", $"emote/l_pose{n:D2}_start");
                    list.Add(new ChangePoseOption(list.Count, $"/cpose {n}", sp, lp));
                }
                break;
            }
        }

        return list;
    }

    private DecodedAnimation? DecodePapSingle(string papPath, string animName)
    {
        var raw = _data.GetFile<FileResource>(papPath);
        if (raw is null || raw.Data.Length < 26)
            return null;

        int sourceRace = PathResolver.ExtractRaceCodeFromModelPath(papPath);
        // Extract race from path segment ".../c0101/animation/..."
        int cIdx = papPath.IndexOf("/c", StringComparison.OrdinalIgnoreCase);
        if (cIdx >= 0 && cIdx + 6 <= papPath.Length && int.TryParse(papPath.AsSpan(cIdx + 2, 4), out int rc))
            sourceRace = rc;

        int havokOff = BitConverter.ToInt32(raw.Data, 18);
        if (havokOff <= 0 || havokOff + 8 >= raw.Data.Length)
            return null;

        var objects = new HavokTagfileReader(raw.Data, havokOff).ParseAll();
        var binding = objects.FirstOrDefault(o => o.Class.Name == "hkaAnimationBinding");
        var trackToBone = binding?.Get<int[]>("transformTrackToBoneIndices");

        var sourceSkel = _skeletons.GetBaseSkeleton(sourceRace) ?? _skeletons.GetBaseSkeleton(101);
        if (sourceSkel is null)
            return null;

        var splineAnim = objects.FirstOrDefault(o => o.Class.Name == "hkaSplineCompressedAnimation");
        DecodedAnimation? result = null;
        bool isAdditive = (binding?.Get<int>("blendHint") ?? 0) == 1;

        if (splineAnim is not null)
            result = DecodeSplineAnimation(splineAnim, trackToBone, sourceSkel, animName, sourceRace, isAdditive);
        else
        {
            var interleavedAnim = objects.FirstOrDefault(o => o.Class.Name == "hkaInterleavedUncompressedAnimation");
            if (interleavedAnim is not null)
                result = DecodeInterleavedAnimation(interleavedAnim, trackToBone, sourceSkel, animName, sourceRace, isAdditive);
        }

        if (result is not null)
        {
            ExtractLinkedFacialClips(raw.Data, result.LinkedFacialClips);
            ExtractEmbeddedTmbMetadata(raw.Data, result.EmbeddedAvfxPaths, result.EmoteProps, result.FacialCues);
        }

        return result;
    }

    /// <summary>
    /// Decodes a facial animation clip (e.g. "smile", "cfxf_cheer", "facial/pose/wink", "cfxb_blink1")
    /// from the race's facial skeleton nonresident/*.pap or resident/face.pap container.
    /// </summary>
    public DecodedAnimation? DecodeFacialClip(int raceCode, int faceSkeletonId, string clipKey, string? displayName = null)
    {
        if (string.IsNullOrWhiteSpace(clipKey))
            return null;

        string normalized = clipKey.Trim().ToLowerInvariant();
        if (normalized.Contains('/'))
            normalized = normalized[(normalized.LastIndexOf('/') + 1)..];

        string shortName = normalized.StartsWith("cfxf_", StringComparison.Ordinal)
            ? normalized[5..]
            : normalized;
        // Special emote facial clips like cfxf_emot_bubble / cfxf_emot_mogchicken / cfxf_emot_sparkeyes
        // are stored in nonresident/{stem}.pap without the "emot_" prefix!
        string? emotStripped = shortName.StartsWith("emot_", StringComparison.Ordinal)
            ? shortName[5..]
            : null;

        int[] raceCandidates = raceCode is 101 or 201
            ? [raceCode, raceCode == 101 ? 201 : 101]
            : raceCode % 200 == 1
                ? [raceCode, 101, 201]
                : [raceCode, 201, 101];

        foreach (int rc in raceCandidates)
        {
            var faceSkel = _skeletons.GetFaceSkeleton(rc, rc == raceCode ? faceSkeletonId : 2);
            if (faceSkel is null || faceSkel.FaceSkeletonId <= 0)
                continue;

            int fId = faceSkel.FaceSkeletonId;

            // 1. Try nonresident/{shortName}.pap first (used by smile, cheer, laugh_st, wink, cry, etc.)
            string nonResPath = $"chara/human/c{rc:D4}/animation/f{fId:D4}/nonresident/{shortName}.pap";
            if (_data.FileExists(nonResPath))
            {
                var anim = DecodeClipFromPap(nonResPath, faceSkel, clipNameFilter: null, displayName ?? shortName, rc);
                if (anim is not null)
                    return anim;
            }

            if (emotStripped is not null)
            {
                string strippedPath = $"chara/human/c{rc:D4}/animation/f{fId:D4}/nonresident/{emotStripped}.pap";
                if (_data.FileExists(strippedPath))
                {
                    var anim = DecodeClipFromPap(strippedPath, faceSkel, clipNameFilter: null, displayName ?? emotStripped, rc);
                    if (anim is not null)
                        return anim;
                }
            }

            // 2. Try resident/face.pap (contains cfxb_blink1, cfxf_angry, cfxf_bow, cfxf_clench, cfxf_salute, cfxl_lip_*, etc.)
            string resPath = $"chara/human/c{rc:D4}/animation/f{fId:D4}/resident/face.pap";
            if (_data.FileExists(resPath))
            {
                var anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: normalized, displayName ?? shortName, rc);
                if (anim is not null)
                    return anim;

                if (!normalized.StartsWith("cfxf_", StringComparison.Ordinal) &&
                    !normalized.StartsWith("cfxb_", StringComparison.Ordinal) &&
                    !normalized.StartsWith("cfxl_", StringComparison.Ordinal))
                {
                    anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: "cfxf_" + shortName, displayName ?? shortName, rc);
                    if (anim is not null)
                        return anim;
                }

                // Eating bite (cfxf_eat_paku) and chew (cfxf_eat_mogu) synthesize a single smooth, natural
                // open-bite (0.57s) or gentle chew (0.60s) cycle calibrated directly from the target race's
                // native resident/face.pap jaw/lip rig (never sped-up multi-syllable lip-sync chatter!).
                if (shortName.Equals("eat_paku", StringComparison.Ordinal))
                {
                    anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: "cfxl_lip_sho1", displayName ?? "eat_paku", rc);
                    if (anim is not null)
                        return BuildSingleCycleEatingClip(anim, displayName ?? "eat_paku", targetDuration: 0.57f, numFrames: 18, amplitude: 0.85f);
                }
                else if (shortName.Equals("eat_mogu", StringComparison.Ordinal))
                {
                    anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: "cfxl_lip_nor1", displayName ?? "eat_mogu", rc);
                    if (anim is not null)
                        return BuildSingleCycleEatingClip(anim, displayName ?? "eat_mogu", targetDuration: 0.60f, numFrames: 19, amplitude: 0.40f);
                }
                else if (shortName.Equals("sleep", StringComparison.Ordinal))
                {
                    // Fallback for cfxf_sleep when nonresident/sleep.pap is absent: peaceful closed eyes (meditate or bow)
                    string medPath = $"chara/human/c{rc:D4}/animation/f{fId:D4}/nonresident/meditate.pap";
                    if (_data.FileExists(medPath))
                    {
                        anim = DecodeClipFromPap(medPath, faceSkel, clipNameFilter: null, displayName ?? "sleep", rc);
                        if (anim is not null)
                            return anim;
                    }
                    anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: "cfxf_bow", displayName ?? "sleep", rc);
                    if (anim is not null)
                        return anim;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Extracts the single peak mouth-opening pose from a race's native additive lip-sync clip and generates
    /// one smooth bell-curve cycle (0 -> peak -> 0) over the exact eating cue duration so biting and chewing
    /// move at natural speed rather than multi-syllable rapid talking chatter.
    /// </summary>
    private static DecodedAnimation BuildSingleCycleEatingClip(
        DecodedAnimation sourceLip,
        string displayName,
        float targetDuration,
        int numFrames,
        float amplitude)
    {
        // Locate the frame with maximum jaw opening (j_f_ago / j_ago rotation magnitude)
        int peakFrame = Math.Max(0, sourceLip.NumFrames / 2);
        if (sourceLip.Tracks.TryGetValue("j_f_ago", out var jawTrack) ||
            sourceLip.Tracks.TryGetValue("j_ago", out jawTrack))
        {
            float maxAngle = -1f;
            for (int f = 0; f < jawTrack.Rotations.Length; f++)
            {
                float w = MathF.Min(1f, MathF.Abs(jawTrack.Rotations[f].W));
                float angle = 2f * MathF.Acos(w);
                if (angle > maxAngle)
                {
                    maxAngle = angle;
                    peakFrame = f;
                }
            }
        }

        var result = new DecodedAnimation
        {
            Name = displayName,
            Duration = targetDuration,
            NumFrames = numFrames,
            SourceRaceCode = sourceLip.SourceRaceCode,
            IsAdditive = sourceLip.IsAdditive
        };

        foreach (var (boneName, srcTrack) in sourceLip.Tracks)
        {
            int pf = Math.Clamp(peakFrame, 0, Math.Max(0, srcTrack.Rotations.Length - 1));
            var peakPos = srcTrack.HasPosition && pf < srcTrack.Positions.Length ? srcTrack.Positions[pf] : Vector3.Zero;
            var peakRot = srcTrack.HasRotation && pf < srcTrack.Rotations.Length ? srcTrack.Rotations[pf] : Quaternion.Identity;
            if (peakRot.W < 0f) peakRot = -peakRot;
            var peakScale = srcTrack.HasScale && pf < srcTrack.Scales.Length ? srcTrack.Scales[pf] : Vector3.One;

            var positions = new Vector3[numFrames];
            var rotations = new Quaternion[numFrames];
            var scales = new Vector3[numFrames];

            for (int f = 0; f < numFrames; f++)
            {
                float u = numFrames > 1 ? f / (float)(numFrames - 1) : 0.5f;
                // Smooth single bell curve: 0 at start, smooth peak in middle, 0 at end
                float s = MathF.Sin(MathF.PI * u);
                float env = s * s * amplitude;

                positions[f] = srcTrack.HasPosition ? peakPos * env : Vector3.Zero;
                rotations[f] = srcTrack.HasRotation
                    ? Quaternion.Normalize(Quaternion.Slerp(Quaternion.Identity, peakRot, env))
                    : Quaternion.Identity;
                scales[f] = srcTrack.HasScale
                    ? Vector3.Lerp(Vector3.One, peakScale, env)
                    : Vector3.One;
            }

            result.Tracks[boneName] = new BoneAnimationTrack
            {
                BoneName = boneName,
                HasPosition = srcTrack.HasPosition,
                HasRotation = srcTrack.HasRotation,
                HasScale = srcTrack.HasScale,
                Positions = positions,
                Rotations = rotations,
                Scales = scales
            };
        }

        return result;
    }

    /// <summary>
    /// Decodes a weapon-specific animation clip (e.g. "cbbw_id0" drawn open idle, "cbnw_id0" sheathed closed idle,
    /// "cbbw_activ" draw/open, "cbbw_deact" sheathe/close, or a combat skill weapon clip) from weapon.pap.
    /// </summary>
    public DecodedAnimation? DecodeWeaponClip(
        ushort weaponId,
        ushort bodyId,
        string clipName,
        ushort fallbackWeaponId = 0)
    {
        if (weaponId == 0 || string.IsNullOrWhiteSpace(clipName))
            return null;

        var wepSkel = _skeletons.GetWeaponSkeleton(weaponId, bodyId);
        if (wepSkel is null && fallbackWeaponId > 0 && fallbackWeaponId != weaponId)
            wepSkel = _skeletons.GetWeaponSkeleton(fallbackWeaponId, 1);
        if (wepSkel is null || wepSkel.Bones.Count <= 2)
            return null;

        byte[]? papBytes = _data.GetWeaponPapBytes(weaponId);
        DecodedAnimation? anim = papBytes is not null
            ? DecodeClipFromBytes(papBytes, wepSkel, clipName, clipName, weaponId)
            : null;

        if (anim is null && fallbackWeaponId > 0 && fallbackWeaponId != weaponId)
        {
            byte[]? fbBytes = _data.GetWeaponPapBytes(fallbackWeaponId);
            if (fbBytes is not null)
                anim = DecodeClipFromBytes(fbBytes, wepSkel, clipName, clipName, fallbackWeaponId);
        }

        return anim;
    }

    /// <summary>
    /// Resolves a WeaponTimeline row ID to the actual cbbw_*/cbnw_* clip name inside weapon.pap
    /// by reading chara/action/{WeaponTimeline.File}.tmb.
    /// </summary>
    public string? ResolveWeaponTimelineClipName(uint weaponTimelineId)
    {
        if (weaponTimelineId == 0)
            return null;

        var wtSheet = _data.GetExcelSheet<Lumina.Excel.Sheets.WeaponTimeline>();
        if (wtSheet is null || !wtSheet.TryGetRow(weaponTimelineId, out var wt))
            return null;

        string file = wt.File.ToString();
        if (string.IsNullOrWhiteSpace(file))
            return null;

        string tmbPath = $"chara/action/{file}.tmb";
        var raw = _data.GetFile<FileResource>(tmbPath);
        if (raw is null || raw.Data.Length < 16)
            return null;

        string ascii = Encoding.ASCII.GetString(raw.Data);
        // Prefer cbbw_* (combat/active weapon clip) over cbnw_* (normal idle)
        var match = System.Text.RegularExpressions.Regex.Match(ascii, @"\b(cbbw_[a-zA-Z0-9_]+)\b");
        if (match.Success)
            return match.Groups[1].Value;

        match = System.Text.RegularExpressions.Regex.Match(ascii, @"\b(cbnw_[a-zA-Z0-9_]+)\b");
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// Decodes the character's official per-job Draw Weapon (cbbp_a_activ) or Sheathe Weapon (cbbp_a_deact)
    /// animation from {btFolder}/resident/sub.pap (with fallback to event/event_bt_active|deactive.pap).
    /// </summary>
    public DecodedAnimation? DecodeDrawOrSheatheClip(int raceCode, string btFolder, bool draw)
    {
        if (string.IsNullOrWhiteSpace(btFolder))
            btFolder = "bt_swd_sld";

        string clipName = draw ? "cbbp_a_activ" : "cbbp_a_deact";
        string eventFile = draw ? "event/event_bt_active.pap" : "event/event_bt_deactive.pap";
        string label = draw ? "Draw Weapon" : "Sheathe Weapon";

        int[] raceCandidates = raceCode is 101 or 201
            ? [raceCode, raceCode == 101 ? 201 : 101]
            : raceCode % 200 == 1
                ? [raceCode, 101, 201]
                : [raceCode, 201, 101];

        foreach (int rc in raceCandidates)
        {
            var baseSkel = _skeletons.GetBaseSkeleton(rc);
            if (baseSkel is null) continue;

            string subPap = $"chara/human/c{rc:D4}/animation/a0001/{btFolder}/resident/sub.pap";
            if (_data.FileExists(subPap))
            {
                var anim = DecodeClipFromPap(subPap, baseSkel, clipName, label, rc);
                if (anim is not null)
                    return anim;
            }

            string evPap = $"chara/human/c{rc:D4}/animation/a0001/{btFolder}/{eventFile}";
            if (_data.FileExists(evPap))
            {
                var anim = DecodePap(evPap, label);
                if (anim is not null)
                    return anim;
            }
        }

        return null;
    }

    /// <summary>
    /// Evaluates forward kinematics across every frame of a draw/sheathe animation to find the exact
    /// timestamp where the character's hand bone physically reaches the sheath bone (minimum 3D distance),
    /// eliminating weapon teleportation during draw/sheathe animations.
    /// </summary>
    public float EstimateWeaponHandOffTime(
        DecodedAnimation anim,
        XivSkeleton? skeleton,
        string handBoneName,
        string sheathBoneName)
    {
        if (anim.Duration <= 0.01f || anim.NumFrames < 3)
            return anim.Duration * 0.40f;

        var skel = skeleton ?? _skeletons.GetBaseSkeleton(anim.SourceRaceCode) ?? _skeletons.GetBaseSkeleton(101);
        if (skel is null)
            return anim.Duration * 0.40f;

        int handIdx = skel.FindBone(handBoneName);
        int sheathIdx = skel.FindBone(sheathBoneName);
        if (handIdx < 0 || sheathIdx < 0 || handIdx == sheathIdx)
            return anim.Duration * 0.40f;

        // Precompute parent chains for fast FK evaluation
        int[] handChain = BuildBoneChain(skel, handIdx);
        int[] sheathChain = BuildBoneChain(skel, sheathIdx);

        int startFrame = Math.Max(1, (int)(anim.NumFrames * 0.12f));
        int endFrame = Math.Min(anim.NumFrames - 1, (int)(anim.NumFrames * 0.78f));
        if (endFrame <= startFrame)
            return anim.Duration * 0.40f;

        float bestDistSq = float.MaxValue;
        int bestFrame = (startFrame + endFrame) / 2;

        for (int f = startFrame; f <= endFrame; f++)
        {
            Vector3 handPos = EvalBoneWorldPos(skel, anim, handChain, f);
            Vector3 sheathPos = EvalBoneWorldPos(skel, anim, sheathChain, f);
            float dSq = Vector3.DistanceSquared(handPos, sheathPos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestFrame = f;
            }
        }

        float norm = bestFrame / (float)Math.Max(1, anim.NumFrames - 1);
        return Math.Clamp(norm * anim.Duration, anim.Duration * 0.15f, anim.Duration * 0.78f);
    }

    private static int[] BuildBoneChain(XivSkeleton skel, int boneIdx)
    {
        var chain = new List<int>(12);
        int cur = boneIdx;
        int guard = 0;
        while (cur >= 0 && cur < skel.Bones.Count && guard++ < 64)
        {
            chain.Add(cur);
            cur = skel.Bones[cur].ParentIndex;
        }
        chain.Reverse();
        return chain.ToArray();
    }

    private static Vector3 EvalBoneWorldPos(XivSkeleton skel, DecodedAnimation anim, int[] chain, int frame)
    {
        Matrix4x4 m = Matrix4x4.Identity;
        foreach (int idx in chain)
        {
            var b = skel.Bones[idx];
            Vector3 pos = b.LocalPos;
            Quaternion rot = b.LocalRot;
            Vector3 scale = b.LocalScale;

            if (anim.Tracks.TryGetValue(b.Name, out var tr))
            {
                if (tr.HasRotation && tr.Rotations.Length > 0)
                {
                    var r = tr.Rotations[Math.Min(frame, tr.Rotations.Length - 1)];
                    rot = anim.IsAdditive ? Quaternion.Normalize(rot * r) : r;
                }
                if (tr.HasPosition && tr.Positions.Length > 0 && b.Name is "n_hara" or "n_root")
                    pos = tr.Positions[Math.Min(frame, tr.Positions.Length - 1)];
            }

            var local = Matrix4x4.CreateScale(scale)
                      * Matrix4x4.CreateFromQuaternion(rot)
                      * Matrix4x4.CreateTranslation(pos);
            m = local * m;
        }
        return m.Translation;
    }

    private DecodedAnimation? DecodeClipFromPap(
        string papPath,
        XivSkeleton targetSkel,
        string? clipNameFilter,
        string displayName,
        int sourceRace)
    {
        var raw = _data.GetFile<FileResource>(papPath);
        if (raw is null || raw.Data.Length < 26)
            return null;

        return DecodeClipFromBytes(raw.Data, targetSkel, clipNameFilter, displayName, sourceRace);
    }

    private DecodedAnimation? DecodeClipFromBytes(
        byte[] rawData,
        XivSkeleton targetSkel,
        string? clipNameFilter,
        string displayName,
        int sourceRace)
    {
        if (rawData.Length < 26)
            return null;

        short clipCount = BitConverter.ToInt16(rawData, 8);
        int infoOff = BitConverter.ToInt32(rawData, 14);
        int havokOff = BitConverter.ToInt32(rawData, 18);
        if (havokOff <= 0 || havokOff + 8 >= rawData.Length)
            return null;

        int targetHkIdx = 0;
        if (!string.IsNullOrEmpty(clipNameFilter))
        {
            targetHkIdx = -1;
            for (int i = 0; i < clipCount; i++)
            {
                int entry = infoOff + i * 40;
                if (entry + 40 > rawData.Length) break;
                string name = Encoding.ASCII.GetString(rawData, entry, 32).TrimEnd('\0');
                if (name.Equals(clipNameFilter, StringComparison.OrdinalIgnoreCase))
                {
                    targetHkIdx = BitConverter.ToInt16(rawData, entry + 34);
                    break;
                }
            }
            if (targetHkIdx < 0)
                return null;
        }

        var reader = new HavokTagfileReader(rawData, havokOff);
        var objects = reader.ParseAll();

        // Prefer hkaAnimationContainer.animations/bindings (exact hkIdx order — critical for multi-clip resident/face.pap!)
        HavokTagfileReader.HkObject? animObj = null;
        HavokTagfileReader.HkObject? binding = null;

        var container = objects.FirstOrDefault(o => o.Class.Name == "hkaAnimationContainer");
        var animIds = container?.Get<int[]>("animations");
        var bindIds = container?.Get<int[]>("bindings");

        if (animIds is not null && targetHkIdx >= 0 && targetHkIdx < animIds.Length)
        {
            int targetAnimId = animIds[targetHkIdx];
            animObj = reader.GetRememberedObject(targetAnimId);

            if (bindIds is not null)
            {
                // Match the binding whose 'animation' reference points to targetAnimId
                foreach (int bid in bindIds)
                {
                    var b = reader.GetRememberedObject(bid);
                    if (b is not null && b.Get<int>("animation") == targetAnimId)
                    {
                        binding = b;
                        break;
                    }
                }
                if (binding is null && targetHkIdx < bindIds.Length)
                    binding = reader.GetRememberedObject(bindIds[targetHkIdx]);
            }
        }

        if (animObj is null)
        {
            var bindings = objects.Where(o => o.Class.Name == "hkaAnimationBinding").ToList();
            var anims = objects.Where(o => o.Class.Name is "hkaSplineCompressedAnimation" or "hkaInterleavedUncompressedAnimation").ToList();
            if (targetHkIdx < 0 || targetHkIdx >= anims.Count)
                return null;
            animObj = anims[targetHkIdx];
            binding = targetHkIdx < bindings.Count ? bindings[targetHkIdx] : bindings.FirstOrDefault();
        }

        var trackToBone = binding?.Get<int[]>("transformTrackToBoneIndices");
        bool isAdditive = (binding?.Get<int>("blendHint") ?? 0) == 1;

        return animObj.Class.Name == "hkaSplineCompressedAnimation"
            ? DecodeSplineAnimation(animObj, trackToBone, targetSkel, displayName, sourceRace, isAdditive)
            : DecodeInterleavedAnimation(animObj, trackToBone, targetSkel, displayName, sourceRace, isAdditive);
    }

    private static void ExtractLinkedFacialClips(byte[] papData, List<string> output)
    {
        if (papData.Length < 26)
            return;

        int tmbOff = BitConverter.ToInt32(papData, 22);
        if (tmbOff <= 0 || tmbOff >= papData.Length)
            return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        for (int i = tmbOff; i <= papData.Length; i++)
        {
            byte b = i < papData.Length ? papData[i] : (byte)0;
            if (b >= 32 && b < 127)
            {
                sb.Append((char)b);
            }
            else
            {
                if (sb.Length >= 6)
                {
                    string s = sb.ToString();
                    if (s.StartsWith("cfxf_", StringComparison.OrdinalIgnoreCase) && seen.Add(s))
                        output.Add(s);
                }
                sb.Clear();
            }
        }
    }

    /// <summary>
    /// Extracts embedded .avfx VFX paths (e.g. Divine Tiara, Diamond Dust, Megaflare, Zantetsuken, Drink Tea steam)
    /// and C198 emote prop models (e.g. Devour Taco w9901b0041, Eat Pizza w9901b0033, Read w1961b0001, Tomestone w1960b0001)
    /// directly from the .pap file's embedded TMB timeline block.
    /// </summary>
    private static void ExtractEmbeddedTmbMetadata(
        byte[] papData,
        List<string> avfxOutput,
        List<EmotePropSpec> propsOutput,
        List<FacialCue> facialCuesOutput)
    {
        if (papData.Length < 26)
            return;

        int tmbOff = BitConverter.ToInt32(papData, 22);
        if (tmbOff <= 0 || tmbOff >= papData.Length)
            return;

        string ascii = Encoding.ASCII.GetString(papData, tmbOff, papData.Length - tmbOff);

        // 1. Extract real embedded .avfx paths (skipping camera shake & sync placeholder VFX)
        var seenAvfx = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Text.RegularExpressions.Match m in
            System.Text.RegularExpressions.Regex.Matches(ascii, @"vfx/[a-zA-Z0-9_/.-]+\.avfx"))
        {
            string p = m.Value;
            if (p.StartsWith("vfx/camera/", StringComparison.OrdinalIgnoreCase)) continue;
            if (p.Contains("syncactiontimelineclip", StringComparison.OrdinalIgnoreCase)) continue;
            if (p.EndsWith("cmws_shoot1c.avfx", StringComparison.OrdinalIgnoreCase)) continue;
            if (p.EndsWith("cmab_shoot1c.avfx", StringComparison.OrdinalIgnoreCase)) continue;
            if (seenAvfx.Add(p))
                avfxOutput.Add(p);
        }

        // 2. Extract C198 emote prop spawn records:
        //    [+4..7]=size (>=40), [+28..31]=handSlot (0=MainHand n_buki_r, 1=OffHand n_buki_l),
        //    [+32..33]=WeaponId, [+34..35]=BodyId, [+36..37]=VariantId
        var seenProps = new HashSet<(ushort, ushort, string)>();
        int idx = 0;
        while ((idx = ascii.IndexOf("C198", idx, StringComparison.Ordinal)) >= 0)
        {
            int abs = tmbOff + idx;
            if (abs + 40 <= papData.Length)
            {
                int sz = BitConverter.ToInt32(papData, abs + 4);
                if (sz >= 40 && sz <= 128 && abs + sz <= papData.Length)
                {
                    int handSlot = BitConverter.ToInt32(papData, abs + 28);
                    ushort wId = BitConverter.ToUInt16(papData, abs + 32);
                    ushort bId = BitConverter.ToUInt16(papData, abs + 34);
                    ushort vId = Math.Max((ushort)1, BitConverter.ToUInt16(papData, abs + 36));
                    if (wId > 0 && bId > 0)
                    {
                        string bone = handSlot == 1 ? "n_buki_l" : "n_buki_r";
                        if (seenProps.Add((wId, bId, bone)))
                            propsOutput.Add(new EmotePropSpec(wId, bId, vId, bone));
                    }
                }
            }
            idx += 4;
        }

        // 3. Extract timed C010 facial expression cues (exact 30fps startFrame, durationFrames, and cfxf_* clip name):
        //    [+4..7]=size (36..64), [+10..11]=startFrame (u16), [+12..15]=durationFrames (i32),
        //    [+28..31]=clipFrames (f32: 1.0=pose, >1.0=motion), [+32..35]=strOffset relative to (chunkStart + 8)
        idx = 0;
        while ((idx = ascii.IndexOf("C010", idx, StringComparison.Ordinal)) >= 0)
        {
            int abs = tmbOff + idx;
            if (abs + 36 <= papData.Length)
            {
                int sz = BitConverter.ToInt32(papData, abs + 4);
                if (sz >= 36 && sz <= 64 && abs + sz <= papData.Length)
                {
                    ushort startFrame = BitConverter.ToUInt16(papData, abs + 10);
                    int durFrames = BitConverter.ToInt32(papData, abs + 12);
                    float clipFrames = BitConverter.ToSingle(papData, abs + 28);
                    int strOffRel = BitConverter.ToInt32(papData, abs + 32);
                    int strAbs = abs + 8 + strOffRel;
                    if (strAbs > abs && strAbs < papData.Length && durFrames > 0 && durFrames < 10000)
                    {
                        int end = strAbs;
                        while (end < papData.Length && papData[end] >= 32 && papData[end] < 127 && end - strAbs < 64)
                            end++;
                        if (end > strAbs + 5)
                        {
                            string clipName = Encoding.ASCII.GetString(papData, strAbs, end - strAbs);
                            if (clipName.StartsWith("cfxf_", StringComparison.OrdinalIgnoreCase) ||
                                clipName.StartsWith("cfxl_", StringComparison.OrdinalIgnoreCase))
                            {
                                facialCuesOutput.Add(new FacialCue(
                                    StartTime: startFrame / 30.0f,
                                    Duration: MathF.Max(0.10f, durFrames / 30.0f),
                                    ClipName: clipName,
                                    IsMotionClip: clipFrames > 1.5f));
                            }
                        }
                    }
                }
            }
            idx += 4;
        }

        if (facialCuesOutput.Count > 1)
            facialCuesOutput.Sort((a, b) => a.StartTime.CompareTo(b.StartTime));
    }

    private static DecodedAnimation? DecodeInterleavedAnimation(
        HavokTagfileReader.HkObject anim,
        int[]? trackToBone,
        XivSkeleton sourceSkel,
        string animName,
        int sourceRace,
        bool isAdditive)
    {
        float duration = anim.Get<float>("duration");
        int numTracks = anim.Get<int>("numberOfTransformTracks");
        var transforms = anim.Get<float[][]>("transforms");
        if (transforms is null || numTracks <= 0)
            return null;

        int numFrames = transforms.Length / numTracks;
        if (numFrames <= 0)
            return null;

        var result = new DecodedAnimation
        {
            Name = animName,
            Duration = MathF.Max(0.033f, duration),
            NumFrames = numFrames,
            SourceRaceCode = sourceRace,
            IsAdditive = isAdditive
        };

        for (int t = 0; t < numTracks; t++)
        {
            int boneIdx = (trackToBone is not null && t < trackToBone.Length) ? trackToBone[t] : t;
            if (boneIdx < 0 || boneIdx >= sourceSkel.Bones.Count)
                continue;

            var bone = sourceSkel.Bones[boneIdx];
            var positions = new Vector3[numFrames];
            var rotations = new Quaternion[numFrames];
            var scales = new Vector3[numFrames];

            for (int f = 0; f < numFrames; f++)
            {
                var tr = transforms[f * numTracks + t];
                positions[f] = new Vector3(tr[0], tr[1], tr[2]);
                rotations[f] = Quaternion.Normalize(new Quaternion(tr[4], tr[5], tr[6], tr[7]));
                scales[f] = new Vector3(tr[8], tr[9], tr[10]);
            }

            result.Tracks[bone.Name] = new BoneAnimationTrack
            {
                BoneName = bone.Name,
                HasPosition = true,
                HasRotation = true,
                HasScale = true,
                Positions = positions,
                Rotations = rotations,
                Scales = scales
            };
        }

        return result;
    }

    private static DecodedAnimation? DecodeSplineAnimation(
        HavokTagfileReader.HkObject anim,
        int[]? trackToBone,
        XivSkeleton sourceSkel,
        string animName,
        int sourceRace,
        bool isAdditive)
    {
        float duration = anim.Get<float>("duration");
        int numFrames = anim.Get<int>("numFrames");
        int numBlocks = anim.Get<int>("numBlocks");
        int maxFramesPerBlock = anim.Get<int>("maxFramesPerBlock");
        int numTracks = anim.Get<int>("numberOfTransformTracks");
        var blockOffsets = anim.Get<int[]>("blockOffsets");
        var data = anim.Get<byte[]>("data");

        if (data is null || blockOffsets is null || numFrames <= 0 || numTracks <= 0 || numBlocks <= 0)
            return null;

        var result = new DecodedAnimation
        {
            Name = animName,
            Duration = MathF.Max(0.033f, duration),
            NumFrames = numFrames,
            SourceRaceCode = sourceRace,
            IsAdditive = isAdditive
        };

        // Pre-allocate output arrays per track
        var trackNames = new string?[numTracks];
        var trackHasPos = new bool[numTracks];
        var trackHasRot = new bool[numTracks];
        var trackHasScale = new bool[numTracks];
        var trackPositions = new Vector3[numTracks][];
        var trackRotations = new Quaternion[numTracks][];
        var trackScales = new Vector3[numTracks][];

        for (int t = 0; t < numTracks; t++)
        {
            int boneIdx = (trackToBone is not null && t < trackToBone.Length) ? trackToBone[t] : t;
            if (boneIdx >= 0 && boneIdx < sourceSkel.Bones.Count)
            {
                var bone = sourceSkel.Bones[boneIdx];
                trackNames[t] = bone.Name;
                trackPositions[t] = new Vector3[numFrames];
                trackRotations[t] = new Quaternion[numFrames];
                trackScales[t] = new Vector3[numFrames];
                Array.Fill(trackPositions[t], isAdditive ? Vector3.Zero : bone.LocalPos);
                Array.Fill(trackRotations[t], isAdditive ? Quaternion.Identity : bone.LocalRot);
                Array.Fill(trackScales[t], isAdditive ? Vector3.One : bone.LocalScale);
            }
        }

        int framesPerBlockStep = Math.Max(1, maxFramesPerBlock - 1);

        for (int b = 0; b < numBlocks && b < blockOffsets.Length; b++)
        {
            int startFrame = b * framesPerBlockStep;
            int framesInBlock = Math.Min(maxFramesPerBlock, numFrames - startFrame);
            if (framesInBlock <= 0)
                break;

            int pos = blockOffsets[b];
            if (pos + numTracks * 4 > data.Length)
                break;

            // In Havok hkaSplineCompressedAnimation, all track masks (4 bytes each) are stored contiguously at the start of the block
            var masks = new (byte Quant, byte PosMask, byte RotMask, byte ScaleMask)[numTracks];
            for (int t = 0; t < numTracks; t++)
                masks[t] = (data[pos++], data[pos++], data[pos++], data[pos++]);
            Align4(ref pos);

            for (int t = 0; t < numTracks; t++)
            {
                if (pos >= data.Length)
                    break;

                var (quant, posMask, rotMask, scaleMask) = masks[t];

                int posQuant = quant & 0x03;        // 0=8bit, 1=16bit
                int rotQuant = (quant >> 2) & 0x0F; // 0=32bit, 1=40bit, 2=48bit, 3=24bit, 4=16bit, 5=uncompressed
                int scaleQuant = (quant >> 6) & 0x03;

                // 1. Position
                bool hasPosSpline = (posMask & 0x70) != 0;
                bool hasPosStatic = (posMask & 0x07) != 0;
                if (hasPosSpline || hasPosStatic)
                {
                    var samples = DecodeVec3Track(data, ref pos, posMask, posQuant, framesInBlock, defaultVal: 0f);
                    if (trackNames[t] is not null)
                    {
                        trackHasPos[t] = true;
                        for (int f = 0; f < framesInBlock; f++)
                            trackPositions[t][startFrame + f] = samples[f];
                    }
                    Align4(ref pos);
                }

                // 2. Rotation
                bool hasRotSpline = (rotMask & 0xF0) != 0;
                bool hasRotStatic = (rotMask & 0x0F) != 0;
                if (hasRotSpline)
                {
                    var samples = DecodeQuatSpline(data, ref pos, rotQuant, framesInBlock);
                    if (trackNames[t] is not null)
                    {
                        trackHasRot[t] = true;
                        for (int f = 0; f < framesInBlock; f++)
                            trackRotations[t][startFrame + f] = samples[f];
                    }
                    Align4(ref pos);
                }
                else if (hasRotStatic)
                {
                    // Static quats are aligned to their natural width (2 bytes for 48-bit, 4 bytes for 32-bit/uncompressed, 1 byte for 40-bit)
                    var q = ReadQuantizedQuat(data, ref pos, rotQuant);
                    if (trackNames[t] is not null)
                    {
                        trackHasRot[t] = true;
                        for (int f = 0; f < framesInBlock; f++)
                            trackRotations[t][startFrame + f] = q;
                    }
                    Align4(ref pos);
                }

                // 3. Scale
                bool hasScaleSpline = (scaleMask & 0x70) != 0;
                bool hasScaleStatic = (scaleMask & 0x07) != 0;
                if (hasScaleSpline || hasScaleStatic)
                {
                    var samples = DecodeVec3Track(data, ref pos, scaleMask, scaleQuant, framesInBlock, defaultVal: 1f);
                    if (trackNames[t] is not null)
                    {
                        trackHasScale[t] = true;
                        for (int f = 0; f < framesInBlock; f++)
                            trackScales[t][startFrame + f] = samples[f];
                    }
                    Align4(ref pos);
                }
            }
        }

        for (int t = 0; t < numTracks; t++)
        {
            if (trackNames[t] is null)
                continue;

            result.Tracks[trackNames[t]!] = new BoneAnimationTrack
            {
                BoneName = trackNames[t]!,
                HasPosition = trackHasPos[t],
                HasRotation = trackHasRot[t],
                HasScale = trackHasScale[t],
                Positions = trackPositions[t],
                Rotations = trackRotations[t],
                Scales = trackScales[t]
            };
        }

        return result;
    }

    private static Vector3[] DecodeVec3Track(byte[] data, ref int pos, byte mask, int quantType, int framesInBlock, float defaultVal)
    {
        var output = new Vector3[framesInBlock];
        bool anySpline = (mask & 0x70) != 0;

        if (!anySpline)
        {
            float x = (mask & 0x01) != 0 ? ReadF32(data, ref pos) : defaultVal;
            float y = (mask & 0x02) != 0 ? ReadF32(data, ref pos) : defaultVal;
            float z = (mask & 0x04) != 0 ? ReadF32(data, ref pos) : defaultVal;
            Array.Fill(output, new Vector3(x, y, z));
            return output;
        }

        int numCtrlPts = ReadU16(data, ref pos) + 1;
        int degree = data[pos++];
        int numKnots = numCtrlPts + degree + 1;

        var knots = new float[numKnots];
        for (int i = 0; i < numKnots; i++)
            knots[i] = data[pos++];
        Align4(ref pos);

        var minV = new float[3];
        var maxV = new float[3];
        var staticV = new float[3];
        for (int c = 0; c < 3; c++)
        {
            if ((mask & (1 << (c + 4))) != 0)
            {
                minV[c] = ReadF32(data, ref pos);
                maxV[c] = ReadF32(data, ref pos);
            }
            else if ((mask & (1 << c)) != 0)
            {
                staticV[c] = ReadF32(data, ref pos);
            }
            else
            {
                staticV[c] = defaultVal;
            }
        }

        var ctrl = new Vector3[numCtrlPts];
        for (int p = 0; p < numCtrlPts; p++)
        {
            float cx = ReadVecComp(data, ref pos, mask, 0, quantType, minV[0], maxV[0], staticV[0]);
            float cy = ReadVecComp(data, ref pos, mask, 1, quantType, minV[1], maxV[1], staticV[1]);
            float cz = ReadVecComp(data, ref pos, mask, 2, quantType, minV[2], maxV[2], staticV[2]);
            ctrl[p] = new Vector3(cx, cy, cz);
        }

        for (int f = 0; f < framesInBlock; f++)
            output[f] = EvalBSplineVec3(f, degree, knots, ctrl);

        return output;
    }

    private static float ReadVecComp(byte[] data, ref int pos, byte mask, int axis, int quantType, float min, float max, float staticVal)
    {
        if ((mask & (1 << (axis + 4))) == 0)
            return staticVal;

        float norm = quantType == 0
            ? data[pos++] / 255f
            : ReadU16(data, ref pos) / 65535f;

        return min + (max - min) * norm;
    }

    private static Quaternion[] DecodeQuatSpline(byte[] data, ref int pos, int rotQuant, int framesInBlock)
    {
        var output = new Quaternion[framesInBlock];
        int numCtrlPts = ReadU16(data, ref pos) + 1;
        int degree = data[pos++];
        int numKnots = numCtrlPts + degree + 1;

        var knots = new float[numKnots];
        for (int i = 0; i < numKnots; i++)
            knots[i] = data[pos++];

        // 48-bit & uncompressed quats are 2/4-byte aligned; 40-bit & 32-bit are byte-aligned after knots
        if (rotQuant == 2) // 48-bit (3x u16) -> 2-byte align
            pos = (pos + 1) & ~1;
        else if (rotQuant == 5 || rotQuant == 0) // 32-bit or uncompressed -> 4-byte align
            Align4(ref pos);

        var ctrl = new Quaternion[numCtrlPts];
        for (int p = 0; p < numCtrlPts; p++)
            ctrl[p] = ReadQuantizedQuat(data, ref pos, rotQuant);

        // Ensure hemisphere consistency across adjacent control points for smooth spline interpolation
        for (int p = 1; p < numCtrlPts; p++)
        {
            if (Quaternion.Dot(ctrl[p - 1], ctrl[p]) < 0f)
                ctrl[p] = new Quaternion(-ctrl[p].X, -ctrl[p].Y, -ctrl[p].Z, -ctrl[p].W);
        }

        for (int f = 0; f < framesInBlock; f++)
            output[f] = EvalBSplineQuat(f, degree, knots, ctrl);

        return output;
    }

    private static Quaternion ReadQuantizedQuat(byte[] data, ref int pos, int rotQuant)
    {
        const float Frac = 0.7071067811865475f; // 1 / sqrt(2)

        switch (rotQuant)
        {
            case 0: // POLAR32 (Havok 32-bit spherical-octant quaternion: 4 sign bits + 10-bit R + 18-bit polar index)
            {
                uint c = BitConverter.ToUInt32(data, pos);
                pos += 4;

                const float RFrac = 1f / 1023f;
                const float HalfPi = MathF.PI * 0.5f;
                const float PhiFrac = HalfPi / 511f;

                float rv = ((c >> 18) & 0x3FF) * RFrac;
                float w = 1f - rv * rv;
                float r = MathF.Sqrt(MathF.Max(0f, 1f - w * w));

                uint idx = c & 0x3FFFF;
                int k = (int)MathF.Floor(MathF.Sqrt(idx));
                int rem = (int)idx - k * k;
                float phi = k * PhiFrac;
                float theta = k == 0 ? 0f : (rem / (float)(2 * k + 1)) * HalfPi;

                float sinP = MathF.Sin(phi);
                float x = r * sinP * MathF.Cos(theta);
                float y = r * sinP * MathF.Sin(theta);
                float z = r * MathF.Cos(phi);

                if (((c >> 28) & 1) != 0) x = -x;
                if (((c >> 29) & 1) != 0) y = -y;
                if (((c >> 30) & 1) != 0) z = -z;
                if (((c >> 31) & 1) != 0) w = -w;

                var q = new Quaternion(x, y, z, w);
                return q.LengthSquared() > 0.0001f ? Quaternion.Normalize(q) : Quaternion.Identity;
            }
            case 1: // 40-bit (12-12-12 + 2-bit shift + 1-bit sign, 5 bytes — FFXIV's primary format!)
            {
                ulong c = data[pos]
                        | ((ulong)data[pos + 1] << 8)
                        | ((ulong)data[pos + 2] << 16)
                        | ((ulong)data[pos + 3] << 24)
                        | ((ulong)data[pos + 4] << 32);
                pos += 5;

                const float Scale12 = Frac / 2047.5f;
                int xRaw = (int)(c & 0xFFF);
                int yRaw = (int)((c >> 12) & 0xFFF);
                int zRaw = (int)((c >> 24) & 0xFFF);
                int shift = (int)((c >> 36) & 0x3);
                bool neg = ((c >> 38) & 0x1) != 0;

                float a = (xRaw - 2047.5f) * Scale12;
                float b = (yRaw - 2047.5f) * Scale12;
                float d = (zRaw - 2047.5f) * Scale12;
                return ReconstructSmallestThree(a, b, d, shift, neg);
            }
            case 2: // 48-bit (3x 15-bit + 2-bit shift + 1-bit sign, 6 bytes)
            {
                ushort u0 = ReadU16(data, ref pos);
                ushort u1 = ReadU16(data, ref pos);
                ushort u2 = ReadU16(data, ref pos);
                int shift = ((u1 >> 14) & 2) | ((u0 >> 15) & 1);
                bool neg = (u2 & 0x8000) != 0;
                const float Scale15 = Frac / 16383.5f;
                float a = ((u0 & 0x7FFF) - 16383.5f) * Scale15;
                float b = ((u1 & 0x7FFF) - 16383.5f) * Scale15;
                float d = ((u2 & 0x7FFF) - 16383.5f) * Scale15;
                return ReconstructSmallestThree(a, b, d, shift, neg);
            }
            case 5: // Uncompressed 128-bit (4 floats)
            {
                float x = ReadF32(data, ref pos);
                float y = ReadF32(data, ref pos);
                float z = ReadF32(data, ref pos);
                float w = ReadF32(data, ref pos);
                return Quaternion.Normalize(new Quaternion(x, y, z, w));
            }
            default:
                return Quaternion.Identity;
        }
    }

    private static Quaternion ReconstructSmallestThree(float a, float b, float c, int droppedIdx, bool neg)
    {
        float missing = MathF.Sqrt(MathF.Max(0f, 1f - a * a - b * b - c * c));
        if (neg) missing = -missing;

        var q = droppedIdx switch
        {
            0 => new Quaternion(missing, a, b, c),
            1 => new Quaternion(a, missing, b, c),
            2 => new Quaternion(a, b, missing, c),
            _ => new Quaternion(a, b, c, missing)
        };
        return q.LengthSquared() > 0.0001f ? Quaternion.Normalize(q) : Quaternion.Identity;
    }

    private static int FindSpan(int numCtrl, int degree, float u, float[] knots)
    {
        if (u >= knots[numCtrl])
            return numCtrl - 1;
        if (u <= knots[degree])
            return degree;

        int low = degree;
        int high = numCtrl;
        int mid = (low + high) / 2;
        while (u < knots[mid] || u >= knots[mid + 1])
        {
            if (u < knots[mid]) high = mid;
            else low = mid;
            mid = (low + high) / 2;
        }
        return mid;
    }

    private static float[] ComputeBasis(int span, float u, int degree, float[] knots)
    {
        var N = new float[degree + 1];
        var left = new float[degree + 1];
        var right = new float[degree + 1];
        N[0] = 1f;
        for (int j = 1; j <= degree; j++)
        {
            left[j] = u - knots[span + 1 - j];
            right[j] = knots[span + j] - u;
            float saved = 0f;
            for (int r = 0; r < j; r++)
            {
                float denom = right[r + 1] + left[j - r];
                float temp = denom > 1e-6f ? N[r] / denom : 0f;
                N[r] = saved + right[r + 1] * temp;
                saved = left[j - r] * temp;
            }
            N[j] = saved;
        }
        return N;
    }

    private static Vector3 EvalBSplineVec3(float u, int degree, float[] knots, Vector3[] ctrl)
    {
        int span = FindSpan(ctrl.Length, degree, u, knots);
        var N = ComputeBasis(span, u, degree, knots);
        var res = Vector3.Zero;
        for (int i = 0; i <= degree; i++)
        {
            int idx = Math.Clamp(span - degree + i, 0, ctrl.Length - 1);
            res += ctrl[idx] * N[i];
        }
        return res;
    }

    private static Quaternion EvalBSplineQuat(float u, int degree, float[] knots, Quaternion[] ctrl)
    {
        int span = FindSpan(ctrl.Length, degree, u, knots);
        var N = ComputeBasis(span, u, degree, knots);
        float x = 0, y = 0, z = 0, w = 0;
        for (int i = 0; i <= degree; i++)
        {
            int idx = Math.Clamp(span - degree + i, 0, ctrl.Length - 1);
            var q = ctrl[idx];
            float weight = N[i];
            x += q.X * weight;
            y += q.Y * weight;
            z += q.Z * weight;
            w += q.W * weight;
        }
        var sum = new Quaternion(x, y, z, w);
        return sum.LengthSquared() > 0.0001f ? Quaternion.Normalize(sum) : Quaternion.Identity;
    }

    private static void Align4(ref int pos) => pos = (pos + 3) & ~3;

    private static ushort ReadU16(byte[] data, ref int pos)
    {
        ushort v = BitConverter.ToUInt16(data, pos);
        pos += 2;
        return v;
    }

    private static float ReadF32(byte[] data, ref int pos)
    {
        float v = BitConverter.ToSingle(data, pos);
        pos += 4;
        return v;
    }
}
