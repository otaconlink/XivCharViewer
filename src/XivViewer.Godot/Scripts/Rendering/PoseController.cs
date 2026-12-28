using System.Text.Json;
using Godot;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.Rendering;

/// <summary>
/// Drives real-time FFXIV Emote playback (hkaSplineCompressedAnimation), layered additive facial expressions,
/// natural eye blinking (cfxb_blink1), manual bone posing on Skeleton3D, cross-race root retargeting, and JSON pose I/O.
/// </summary>
public sealed partial class PoseController : Node
{
    public event Action<float, float>? PlaybackTimeUpdated;

    private Skeleton3D? _skel3D;
    private XivSkeleton? _targetSkel;
    private XivSkeleton? _sourceSkel;
    private SkeletonDecoder? _skeletonDecoder;

    private DecodedAnimation? _activeAnim;
    private DecodedAnimation? _emoteFacialAnim;
    private DecodedAnimation? _manualFacialAnim;
    private DecodedAnimation? _blinkAnim;
    private DecodedAnimation? _tailIdleAnim;
    private float _tailIdleTime;

    private readonly Dictionary<string, Vector3> _manualEulerDeg = new(StringComparer.Ordinal);
    private Vector3 _bustScale = Vector3.One;
    private float _tailOrEarScale = 1.0f;

    private static readonly string[] BustBones = ["j_mune_l", "j_mune_r"];
    // Child segment bones whose local position vector defines segment length (purely along +X in FFXIV .sklb).
    // Scaling their local translation changes ONLY length while preserving cross-section thickness and avoiding shear during emotes!
    private static readonly string[] TailEarLengthBones =
    [
        "n_sippo_b", "n_sippo_c", "n_sippo_d", "n_sippo_e",
        "j_zera_b_l", "j_zera_b_r",
        "j_zerb_b_l", "j_zerb_b_r",
        "j_zerc_b_l", "j_zerc_b_r",
        "j_zerd_b_l", "j_zerd_b_r"
    ];

    // Headgear /visor state & smooth hinge transition (j_ex_met_va/vb/vc local +Z rotation from GMP)
    private GmpEntry _visorEntry = GmpEntry.Disabled;
    private float _visorTarget;
    private float _visorProgress;
    private const float VisorTransitionDuration = 0.30f;

    private float _facialTime;
    private float _blinkTimer;
    private float _nextBlinkInterval = 3.2f;
    private bool _isBlinking;
    private float _blinkPlaybackTime;

    public bool IsPlaying { get; private set; }
    public bool Loop { get; set; } = true;
    public bool AutoBlink { get; set; } = true;
    public float PlaybackSpeed { get; set; } = 1.0f;
    public float CurrentTime { get; private set; }
    public float Duration => _activeAnim?.Duration ?? 0f;
    public string? ActiveEmoteName => _activeAnim?.Name;

    public void SetBodyProportions(Vector3 bustScale, float tailOrEarScale)
    {
        _bustScale = bustScale;
        _tailOrEarScale = Mathf.Clamp(tailOrEarScale, 0.5f, 1.8f);
        ApplyCurrentPose();
    }

    /// <summary>
    /// Toggles /visor state on the currently bound extra head skeleton (j_ex_met_va/vb/vc).
    /// Animates smoothly over ~0.30s when animate=true, or snaps immediately on character rebuild.
    /// </summary>
    public void SetVisorState(bool open, GmpEntry entry, bool animate = true)
    {
        _visorEntry = entry;
        _visorTarget = (open && entry.Enabled) ? 1f : 0f;
        if (!animate || !entry.HasMechanicalRotation)
            _visorProgress = _visorTarget;
        ApplyCurrentPose();
    }

    public void BindSkeleton(
        Skeleton3D? skel3D,
        XivSkeleton? targetSkel,
        SkeletonDecoder skeletonDecoder,
        DecodedAnimation? blinkAnim = null,
        DecodedAnimation? tailIdleAnim = null)
    {
        _skel3D = skel3D;
        _targetSkel = targetSkel;
        _skeletonDecoder = skeletonDecoder;
        _blinkAnim = blinkAnim;
        _tailIdleAnim = tailIdleAnim;
        ApplyCurrentPose();
    }

    public void PlayAnimation(DecodedAnimation anim, DecodedAnimation? linkedFacialAnim = null)
    {
        _activeAnim = anim;
        _emoteFacialAnim = linkedFacialAnim;
        _sourceSkel = _skeletonDecoder?.GetBaseSkeleton(anim.SourceRaceCode) ?? _targetSkel;
        CurrentTime = 0f;
        _facialTime = 0f;
        IsPlaying = true;
        ApplyCurrentPose();
        PlaybackTimeUpdated?.Invoke(CurrentTime, Duration);
    }

    /// <summary>
    /// Sets a manual facial expression override (null = follow active emote's automatic facial expression).
    /// </summary>
    public void SetManualFacialExpression(DecodedAnimation? expressionAnim)
    {
        _manualFacialAnim = expressionAnim;
        _facialTime = 0f;
        ApplyCurrentPose();
    }

    public void TogglePlayPause()
    {
        if (_activeAnim is null) return;
        IsPlaying = !IsPlaying;
    }

    public void StopAnimation()
    {
        _activeAnim = null;
        _emoteFacialAnim = null;
        IsPlaying = false;
        CurrentTime = 0f;
        _facialTime = 0f;
        ApplyCurrentPose();
        PlaybackTimeUpdated?.Invoke(0f, 0f);
    }

    public void Seek(float timeSeconds)
    {
        if (_activeAnim is null) return;
        CurrentTime = Mathf.Clamp(timeSeconds, 0f, _activeAnim.Duration);
        _facialTime = CurrentTime;
        ApplyCurrentPose();
        PlaybackTimeUpdated?.Invoke(CurrentTime, Duration);
    }

    public Vector3 GetManualBoneEuler(string boneName)
        => _manualEulerDeg.TryGetValue(boneName, out var v) ? v : Vector3.Zero;

    public void SetManualBoneEuler(string boneName, Vector3 eulerDeg)
    {
        if (eulerDeg.LengthSquared() < 0.0001f)
            _manualEulerDeg.Remove(boneName);
        else
            _manualEulerDeg[boneName] = eulerDeg;

        ApplyCurrentPose();
    }

    public void ResetManualPose()
    {
        _manualEulerDeg.Clear();
        ApplyCurrentPose();
    }

    public string SavePoseJson(string poseName)
    {
        string dir = Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData),
            "XivCharViewer",
            "Poses");
        Directory.CreateDirectory(dir);

        string safeName = string.Concat(poseName.Where(c => char.IsLetterOrDigit(c) || c is '_' or '-' or ' ')).Trim();
        if (string.IsNullOrEmpty(safeName))
            safeName = $"Pose_{DateTime.Now:yyyyMMdd_HHmmss}";

        string path = Path.Combine(dir, $"{safeName}.json");
        var dto = _manualEulerDeg.ToDictionary(kv => kv.Key, kv => new[] { kv.Value.X, kv.Value.Y, kv.Value.Z });
        File.WriteAllText(path, JsonSerializer.Serialize(dto, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }

    public void LoadPoseJson(string filePath)
    {
        if (!File.Exists(filePath)) return;
        var json = File.ReadAllText(filePath);
        var dto = JsonSerializer.Deserialize<Dictionary<string, float[]>>(json);
        if (dto is null) return;

        _manualEulerDeg.Clear();
        foreach (var (bone, arr) in dto)
        {
            if (arr is { Length: >= 3 })
                _manualEulerDeg[bone] = new Vector3(arr[0], arr[1], arr[2]);
        }

        ApplyCurrentPose();
    }

    public override void _Process(double delta)
    {
        if (_skel3D is null)
            return;

        float dt = (float)delta;
        bool needsApply = false;

        if (IsPlaying && _activeAnim is not null)
        {
            CurrentTime += dt * PlaybackSpeed;
            if (CurrentTime >= _activeAnim.Duration)
            {
                if (Loop && _activeAnim.Duration > 0.001f)
                    CurrentTime %= _activeAnim.Duration;
                else
                {
                    CurrentTime = _activeAnim.Duration;
                    IsPlaying = false;
                }
            }
            _facialTime = CurrentTime;
            needsApply = true;
            PlaybackTimeUpdated?.Invoke(CurrentTime, Duration);
        }
        else if (_manualFacialAnim is not null && _manualFacialAnim.NumFrames > 2)
        {
            _facialTime += dt * PlaybackSpeed;
            if (_facialTime > _manualFacialAnim.Duration)
                _facialTime = _manualFacialAnim.Duration;
            needsApply = true;
        }

        // Subtle periodic natural eye blink (cfxb_blink1) when no facial expression overrides eyelids
        if (AutoBlink && _blinkAnim is not null && (ActiveFacialAnim is null || ActiveFacialAnim.Tracks.Count == 0))
        {
            if (!_isBlinking)
            {
                _blinkTimer += dt;
                if (_blinkTimer >= _nextBlinkInterval)
                {
                    _blinkTimer = 0f;
                    _nextBlinkInterval = 3.0f + (float)(Random.Shared.NextDouble() * 2.5);
                    _isBlinking = true;
                    _blinkPlaybackTime = 0f;
                }
            }

            if (_isBlinking)
            {
                _blinkPlaybackTime += dt;
                if (_blinkPlaybackTime >= _blinkAnim.Duration)
                {
                    _isBlinking = false;
                    _blinkPlaybackTime = 0f;
                }
                needsApply = true;
            }
        }
        else if (_isBlinking)
        {
            _isBlinking = false;
            needsApply = true;
        }

        // Subtle natural idle tail sway (Miqo'te, Au Ra, Hrothgar) when active emote doesn't drive tail bones
        if (_tailIdleAnim is not null && _tailIdleAnim.Duration > 0.01f &&
            (_activeAnim is null || !_activeAnim.Tracks.ContainsKey("n_sippo_a")))
        {
            _tailIdleTime = (_tailIdleTime + dt * 0.85f) % _tailIdleAnim.Duration;
            needsApply = true;
        }

        // Smooth /visor hinge transition
        if (Mathf.Abs(_visorProgress - _visorTarget) > 0.0005f)
        {
            float step = dt / VisorTransitionDuration;
            _visorProgress = Mathf.MoveToward(_visorProgress, _visorTarget, step);
            needsApply = true;
        }

        if (needsApply)
            ApplyCurrentPose();
    }

    private DecodedAnimation? ActiveFacialAnim => _manualFacialAnim ?? _emoteFacialAnim;

    public void ApplyCurrentPose()
    {
        if (_skel3D is null || _targetSkel is null)
            return;

        _skel3D.ResetBonePoses();

        // 1. Apply active Body Emote keyframes (with smooth frame interpolation & root-height retargeting)
        if (_activeAnim is not null && _activeAnim.NumFrames > 0)
        {
            SampleFrames(_activeAnim, CurrentTime, loop: false, out int f0, out int f1, out float t);

            float srcHaraY = GetHaraHeight(_sourceSkel);
            float dstHaraY = GetHaraHeight(_targetSkel);
            float heightRatio = srcHaraY > 0.05f ? dstHaraY / srcHaraY : 1f;

            foreach (var (boneName, track) in _activeAnim.Tracks)
            {
                int boneIdx = _targetSkel.FindBone(boneName);
                if (boneIdx < 0)
                    continue;

                if (track.HasRotation)
                {
                    var rot = SampleRotation(track, f0, f1, t);
                    if (_activeAnim.IsAdditive)
                    {
                        var baseRot = _skel3D.GetBonePoseRotation(boneIdx);
                        _skel3D.SetBonePoseRotation(boneIdx, (baseRot * rot).Normalized());
                    }
                    else
                    {
                        _skel3D.SetBonePoseRotation(boneIdx, rot);
                    }
                }

                // Retarget root/waist translation (n_hara / n_root) relative to skeleton height
                // so characters of any height (Lalafell..Roegadyn) stay cleanly grounded!
                if (track.HasPosition && (boneName == "n_hara" || boneName == "n_root"))
                {
                    var p0 = track.Positions[f0];
                    var p1 = track.Positions[f1];
                    var animPos = System.Numerics.Vector3.Lerp(p0, p1, t);

                    var dstRest = _targetSkel.Bones[boneIdx].LocalPos;
                    int srcIdx = _sourceSkel?.FindBone(boneName) ?? -1;
                    var srcRest = srcIdx >= 0 ? _sourceSkel!.Bones[srcIdx].LocalPos : dstRest;

                    var delta = (animPos - srcRest) * heightRatio;
                    var finalPos = dstRest + delta;
                    _skel3D.SetBonePosePosition(boneIdx, new Vector3(finalPos.X, finalPos.Y, finalPos.Z));
                }
            }
        }

        // 1b. Natural racial hanging tail curve & gentle sway (from resident/idle.pap cbnm_id0)
        // Applied whenever no active emote drives n_sippo_* bones (prevents stiff straight-back bind-pose tail!)
        if (_tailIdleAnim is not null && _tailIdleAnim.NumFrames > 0)
        {
            SampleFrames(_tailIdleAnim, _tailIdleTime, loop: true, out int tf0, out int tf1, out float tt);
            foreach (var (boneName, track) in _tailIdleAnim.Tracks)
            {
                if (_activeAnim is not null && _activeAnim.Tracks.ContainsKey(boneName))
                    continue;
                int boneIdx = _targetSkel.FindBone(boneName);
                if (boneIdx < 0)
                    continue;
                if (track.HasRotation)
                    _skel3D.SetBonePoseRotation(boneIdx, SampleRotation(track, tf0, tf1, tt));
            }
        }

        // 2. Layer active Facial Expression (additive delta on j_f_* & j_ago bones!)
        var facial = ActiveFacialAnim;
        if (facial is not null && facial.NumFrames > 0)
        {
            // Short 2-frame pose clips (like smile/cheer) hold their final expression pose;
            // longer multi-frame facial clips animate in sync with _facialTime!
            float sampleTime = facial.NumFrames <= 2
                ? facial.Duration
                : MathF.Min(_facialTime, facial.Duration);
            ApplyFacialLayer(facial, sampleTime);
        }
        else if (_isBlinking && _blinkAnim is not null)
        {
            ApplyFacialLayer(_blinkAnim, _blinkPlaybackTime);
        }

        // 2b. Apply Headgear /visor hinge rotations on j_ex_met_va / vb / vc (local +Z axis per GMP degrees)
        if (_visorEntry.Enabled && _visorEntry.HasMechanicalRotation && _visorProgress > 0.0001f)
        {
            float eased = _visorProgress * _visorProgress * (3f - 2f * _visorProgress);
            ApplyVisorBoneRotation("j_ex_met_va", _visorEntry.RotationA * eased);
            ApplyVisorBoneRotation("j_ex_met_vb", _visorEntry.RotationB * eased);
            ApplyVisorBoneRotation("j_ex_met_vc", _visorEntry.RotationC * eased);
        }

        // 3. Overlay Manual Bone Euler Offsets (works on top of Rest Pose, Emotes, AND Facial Expressions!)
        foreach (var (boneName, eulerDeg) in _manualEulerDeg)
        {
            int boneIdx = _targetSkel.FindBone(boneName);
            if (boneIdx < 0)
                continue;

            var baseRot = _skel3D.GetBonePoseRotation(boneIdx);
            var offsetQuat = Quaternion.FromEuler(new Vector3(
                Mathf.DegToRad(eulerDeg.X),
                Mathf.DegToRad(eulerDeg.Y),
                Mathf.DegToRad(eulerDeg.Z)));

            _skel3D.SetBonePoseRotation(boneIdx, (baseRot * offsetQuat).Normalized());
        }

        // 4. Apply live Character Creator body proportions (Bust size & Tail/Viera Ear length)
        if ((_bustScale - Vector3.One).LengthSquared() > 0.0001f)
        {
            foreach (var bn in BustBones)
            {
                int idx = _targetSkel.FindBone(bn);
                if (idx < 0) continue;
                var cur = _skel3D.GetBonePoseScale(idx);
                _skel3D.SetBonePoseScale(idx, new Vector3(cur.X * _bustScale.X, cur.Y * _bustScale.Y, cur.Z * _bustScale.Z));
            }
        }
        if (Mathf.Abs(_tailOrEarScale - 1.0f) > 0.001f)
        {
            foreach (var bn in TailEarLengthBones)
            {
                int idx = _targetSkel.FindBone(bn);
                if (idx < 0) continue;
                var curPos = _skel3D.GetBonePosePosition(idx);
                _skel3D.SetBonePosePosition(idx, curPos * _tailOrEarScale);
            }
        }
    }

    private void ApplyFacialLayer(DecodedAnimation facial, float timeSec)
    {
        if (_skel3D is null || _targetSkel is null)
            return;

        SampleFrames(facial, timeSec, loop: false, out int f0, out int f1, out float t);

        foreach (var (boneName, track) in facial.Tracks)
        {
            // Never override j_kao from a facial clip; head orientation belongs to the body emote
            if (boneName == "j_kao")
                continue;

            int boneIdx = _targetSkel.FindBone(boneName);
            if (boneIdx < 0)
                continue;

            if (facial.IsAdditive)
            {
                // Havok ADDITIVE_DEPRECATED (blendHint == 1): T_pose = T_add * T_ref (hkQsTransform::setMul)
                //   posePos   = addPos + (addRot * basePos)
                //   poseRot   = addRot * baseRot
                //   poseScale = baseScale * addScale
                var basePos = _skel3D.GetBonePosePosition(boneIdx);
                var baseRot = _skel3D.GetBonePoseRotation(boneIdx);
                var baseScale = _skel3D.GetBonePoseScale(boneIdx);

                var addPos = track.HasPosition
                    ? ToGodotVec3(System.Numerics.Vector3.Lerp(track.Positions[f0], track.Positions[f1], t))
                    : Vector3.Zero;
                var addRot = track.HasRotation
                    ? SampleRotation(track, f0, f1, t)
                    : Quaternion.Identity;
                var addScale = track.HasScale
                    ? ToGodotVec3(System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t))
                    : Vector3.One;

                if (track.HasPosition || track.HasRotation)
                    _skel3D.SetBonePosePosition(boneIdx, addPos + (addRot * basePos));
                if (track.HasRotation)
                    _skel3D.SetBonePoseRotation(boneIdx, (addRot * baseRot).Normalized());
                if (track.HasScale)
                    _skel3D.SetBonePoseScale(boneIdx, new Vector3(baseScale.X * addScale.X, baseScale.Y * addScale.Y, baseScale.Z * addScale.Z));
            }
            else
            {
                if (track.HasPosition)
                    _skel3D.SetBonePosePosition(boneIdx, ToGodotVec3(System.Numerics.Vector3.Lerp(track.Positions[f0], track.Positions[f1], t)));
                if (track.HasRotation)
                    _skel3D.SetBonePoseRotation(boneIdx, SampleRotation(track, f0, f1, t));
                if (track.HasScale)
                    _skel3D.SetBonePoseScale(boneIdx, ToGodotVec3(System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t)));
            }
        }
    }

    private void ApplyVisorBoneRotation(string boneName, float degrees)
    {
        if (_skel3D is null || _targetSkel is null || Mathf.Abs(degrees) < 0.01f)
            return;

        int boneIdx = _targetSkel.FindBone(boneName);
        if (boneIdx < 0)
            return;

        var baseRot = _skel3D.GetBonePoseRotation(boneIdx);
        var hingeRot = new Quaternion(Vector3.Back, Mathf.DegToRad(degrees));
        _skel3D.SetBonePoseRotation(boneIdx, (baseRot * hingeRot).Normalized());
    }

    private static Vector3 ToGodotVec3(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    private static void SampleFrames(DecodedAnimation anim, float timeSec, bool loop, out int f0, out int f1, out float t)
    {
        float clamped = loop && anim.Duration > 0.0001f
            ? timeSec % anim.Duration
            : Math.Clamp(timeSec, 0f, anim.Duration);

        float exactFrame = anim.Duration > 0.0001f
            ? (clamped / anim.Duration) * (anim.NumFrames - 1)
            : 0f;

        f0 = Math.Clamp((int)MathF.Floor(exactFrame), 0, anim.NumFrames - 1);
        f1 = Math.Clamp(f0 + 1, 0, anim.NumFrames - 1);
        t = Math.Clamp(exactFrame - f0, 0f, 1f);
    }

    private static Quaternion SampleRotation(BoneAnimationTrack track, int f0, int f1, float t)
    {
        var q0 = track.Rotations[f0];
        var q1 = track.Rotations[f1];
        var gq0 = new Quaternion(q0.X, q0.Y, q0.Z, q0.W);
        var gq1 = new Quaternion(q1.X, q1.Y, q1.Z, q1.W);
        if (gq0.Dot(gq1) < 0f) gq1 = -gq1;
        return gq0.Slerp(gq1, t).Normalized();
    }

    private static float GetHaraHeight(XivSkeleton? skel)
    {
        if (skel is null) return 1f;
        int idx = skel.FindBone("n_hara");
        return idx >= 0 ? MathF.Max(0.2f, skel.Bones[idx].LocalPos.Y) : 1f;
    }
}
