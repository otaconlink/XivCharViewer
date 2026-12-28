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
            ExtractLinkedFacialClips(raw.Data, result.LinkedFacialClips);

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

            // 2. Try resident/face.pap (contains cfxb_blink1, cfxf_angry, cfxf_bow, cfxf_clench, cfxf_salute, etc.)
            string resPath = $"chara/human/c{rc:D4}/animation/f{fId:D4}/resident/face.pap";
            if (_data.FileExists(resPath))
            {
                var anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: normalized, displayName ?? shortName, rc);
                if (anim is not null)
                    return anim;

                if (!normalized.StartsWith("cfxf_", StringComparison.Ordinal) && !normalized.StartsWith("cfxb_", StringComparison.Ordinal))
                {
                    anim = DecodeClipFromPap(resPath, faceSkel, clipNameFilter: "cfxf_" + shortName, displayName ?? shortName, rc);
                    if (anim is not null)
                        return anim;
                }
            }
        }

        return null;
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

        short clipCount = BitConverter.ToInt16(raw.Data, 8);
        int infoOff = BitConverter.ToInt32(raw.Data, 14);
        int havokOff = BitConverter.ToInt32(raw.Data, 18);
        if (havokOff <= 0 || havokOff + 8 >= raw.Data.Length)
            return null;

        int targetHkIdx = 0;
        if (!string.IsNullOrEmpty(clipNameFilter))
        {
            targetHkIdx = -1;
            for (int i = 0; i < clipCount; i++)
            {
                int entry = infoOff + i * 40;
                if (entry + 40 > raw.Data.Length) break;
                string name = Encoding.ASCII.GetString(raw.Data, entry, 32).TrimEnd('\0');
                if (name.Equals(clipNameFilter, StringComparison.OrdinalIgnoreCase))
                {
                    targetHkIdx = BitConverter.ToInt16(raw.Data, entry + 34);
                    break;
                }
            }
            if (targetHkIdx < 0)
                return null;
        }

        var reader = new HavokTagfileReader(raw.Data, havokOff);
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
