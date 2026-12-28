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

    // Topological bone order (parents before children) & transitive descendant lists for Model-Space posing
    private int[] _topoOrder = Array.Empty<int>();
    private int[][] _descendants = Array.Empty<int[]>();

    // Brio (.pose / .cmp) Model-Space pose layer
    private BrioPoseData? _activeBrioPose;
    private BrioImportOptions _brioOptions = new();

    // Customize+ Model-Space bone customization layer (with parent-to-child propagation)
    private bool _customizePlusEnabled;
    private readonly Dictionary<string, CustomizeBoneTransform> _customizeBones = new(StringComparer.Ordinal);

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
    public string? ActiveBrioPoseName => _activeBrioPose?.Name;
    public bool CustomizePlusEnabled => _customizePlusEnabled;
    public int CustomizePlusEditedCount => _customizeBones.Values.Count(b => b.IsEdited());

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
        BuildSkeletonHierarchyCache();
        ApplyCurrentPose();
    }

    /// <summary>
    /// Applies a Brio/Anamnesis (.pose) or CMTool (.cmp) pose in Model Space.
    /// When importing Full or BodyOnly poses, pauses any playing emote so the static pose holds cleanly.
    /// </summary>
    public void ApplyBrioPose(BrioPoseData pose, BrioImportOptions options)
    {
        _activeBrioPose = pose;
        _brioOptions = options.Clone();

        if (_brioOptions.Scope != BrioPoseScope.ExpressionOnly)
        {
            IsPlaying = false;
            _activeAnim = null;
            _emoteFacialAnim = null;
            CurrentTime = 0f;
            PlaybackTimeUpdated?.Invoke(0f, 0f);
        }

        ApplyCurrentPose();
    }

    public void ClearBrioPose()
    {
        if (_activeBrioPose is null) return;
        _activeBrioPose = null;
        ApplyCurrentPose();
    }

    /// <summary>
    /// Captures the character's current Model-Space skeleton transforms for exporting a Brio v3 .pose file.
    /// </summary>
    public Dictionary<string, BrioBoneTransform> CaptureCurrentPoseForBrio()
    {
        var result = new Dictionary<string, BrioBoneTransform>(StringComparer.Ordinal);
        if (_skel3D is null || _targetSkel is null)
            return result;

        for (int i = 0; i < _targetSkel.Bones.Count; i++)
        {
            string name = _targetSkel.Bones[i].Name;
            if (string.IsNullOrEmpty(name)) continue;

            var g = _skel3D.GetBoneGlobalPose(i);
            var scale = g.Basis.Scale;
            var rot = g.Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            result[name] = new BrioBoneTransform
            {
                Position = new System.Numerics.Vector3(g.Origin.X, g.Origin.Y, g.Origin.Z),
                Rotation = new System.Numerics.Quaternion(rot.X, rot.Y, rot.Z, rot.W),
                Scale = new System.Numerics.Vector3(scale.X, scale.Y, scale.Z),
                HasPosition = true,
                HasRotation = true,
                HasScale = true
            };
        }

        return result;
    }

    public void SetCustomizePlusEnabled(bool enabled)
    {
        _customizePlusEnabled = enabled;
        ApplyCurrentPose();
    }

    public void SetCustomizePlusBones(IReadOnlyDictionary<string, CustomizeBoneTransform>? bones, bool enable = true)
    {
        _customizeBones.Clear();
        if (bones is not null)
        {
            foreach (var (k, v) in bones)
            {
                if (v.IsEdited(includePropagationFlags: true))
                    _customizeBones[k] = v.Clone();
            }
        }
        _customizePlusEnabled = enable;
        ApplyCurrentPose();
    }

    public CustomizeBoneTransform GetCustomizePlusBone(string boneName)
        => _customizeBones.TryGetValue(boneName, out var tf) ? tf.Clone() : new CustomizeBoneTransform();

    public void SetCustomizePlusBone(string boneName, CustomizeBoneTransform? transform)
    {
        if (transform is null || !transform.IsEdited(includePropagationFlags: true))
            _customizeBones.Remove(boneName);
        else
            _customizeBones[boneName] = transform.Clone();

        ApplyCurrentPose();
    }

    public void ResetCustomizePlus()
    {
        _customizeBones.Clear();
        ApplyCurrentPose();
    }

    public Dictionary<string, CustomizeBoneTransform> GetActiveCustomizePlusBones()
    {
        var copy = new Dictionary<string, CustomizeBoneTransform>(StringComparer.Ordinal);
        foreach (var (k, v) in _customizeBones)
        {
            if (v.IsEdited(includePropagationFlags: true))
                copy[k] = v.Clone();
        }
        return copy;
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

        // 2c. Apply active Brio (.pose / .cmp) Model-Space pose layer
        if (_activeBrioPose is not null && _activeBrioPose.Bones.Count > 0)
            ApplyBrioPoseLayer(_activeBrioPose, _brioOptions);

        // 3. Overlay Manual Bone Euler Offsets (works on top of Rest Pose, Emotes, Brio Poses, AND Facial Expressions!)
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

        // 5. Apply Customize+ Model-Space bone customizations (Scale / Position / Rotation + Propagation)
        if (_customizePlusEnabled && _customizeBones.Count > 0)
            ApplyCustomizePlusLayer();
    }

    private void BuildSkeletonHierarchyCache()
    {
        if (_targetSkel is null || _targetSkel.Bones.Count == 0)
        {
            _topoOrder = Array.Empty<int>();
            _descendants = Array.Empty<int[]>();
            return;
        }

        int n = _targetSkel.Bones.Count;
        var children = new List<int>[n];
        for (int i = 0; i < n; i++) children[i] = new List<int>();

        var roots = new List<int>();
        for (int i = 0; i < n; i++)
        {
            int p = _targetSkel.Bones[i].ParentIndex;
            if (p >= 0 && p < n && p != i)
                children[p].Add(i);
            else
                roots.Add(i);
        }

        // BFS topological order (guarantees every parent appears before all descendants)
        var order = new List<int>(n);
        var visited = new bool[n];
        var q = new Queue<int>();
        foreach (int r in roots)
        {
            visited[r] = true;
            q.Enqueue(r);
        }
        while (q.Count > 0)
        {
            int cur = q.Dequeue();
            order.Add(cur);
            foreach (int c in children[cur])
            {
                if (!visited[c])
                {
                    visited[c] = true;
                    q.Enqueue(c);
                }
            }
        }
        for (int i = 0; i < n; i++)
        {
            if (!visited[i]) order.Add(i);
        }
        _topoOrder = order.ToArray();

        // Precompute transitive descendants for each bone (for Customize+ PropagateChildren)
        _descendants = new int[n][];
        for (int i = 0; i < n; i++)
        {
            if (children[i].Count == 0)
            {
                _descendants[i] = Array.Empty<int>();
                continue;
            }

            var desc = new List<int>();
            var dq = new Queue<int>(children[i]);
            while (dq.Count > 0)
            {
                int c = dq.Dequeue();
                desc.Add(c);
                foreach (int gc in children[c])
                    dq.Enqueue(gc);
            }
            _descendants[i] = desc.ToArray();
        }
    }

    private void ComputeModelSpaceFromLocal(out Vector3[] mPos, out Quaternion[] mRot, out Vector3[] mScale)
    {
        int n = _targetSkel!.Bones.Count;
        mPos = new Vector3[n];
        mRot = new Quaternion[n];
        mScale = new Vector3[n];

        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            var lPos = _skel3D!.GetBonePosePosition(i);
            var lRot = _skel3D.GetBonePoseRotation(i);
            var lScale = _skel3D.GetBonePoseScale(i);

            int p = _targetSkel.Bones[i].ParentIndex;
            if (p < 0 || p >= n || p == i)
            {
                mPos[i] = lPos;
                mRot[i] = lRot.Normalized();
                mScale[i] = lScale;
            }
            else
            {
                mPos[i] = mPos[p] + (mRot[p] * MulComp(mScale[p], lPos));
                mRot[i] = (mRot[p] * lRot).Normalized();
                mScale[i] = MulComp(mScale[p], lScale);
            }
        }
    }

    private void ApplyBrioPoseLayer(BrioPoseData pose, BrioImportOptions opts)
    {
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0)
            return;

        int n = _targetSkel.Bones.Count;
        var mPos = new Vector3[n];
        var mRot = new Quaternion[n];
        var mScale = new Vector3[n];

        bool applyPos = opts.ApplyPosition || opts.Scope == BrioPoseScope.ExpressionOnly;

        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            var bone = _targetSkel.Bones[i];
            var lPos = _skel3D.GetBonePosePosition(i);
            var lRot = _skel3D.GetBonePoseRotation(i);
            var lScale = _skel3D.GetBonePoseScale(i);

            int p = bone.ParentIndex;
            Vector3 curPos;
            Quaternion curRot;
            Vector3 curScale;

            if (p < 0 || p >= n || p == i)
            {
                curPos = lPos;
                curRot = lRot.Normalized();
                curScale = lScale;
            }
            else
            {
                curPos = mPos[p] + (mRot[p] * MulComp(mScale[p], lPos));
                curRot = (mRot[p] * lRot).Normalized();
                curScale = MulComp(mScale[p], lScale);
            }

            if (BrioPoseService.ShouldApplyBoneForScope(bone.Name, opts.Scope) &&
                pose.Bones.TryGetValue(bone.Name, out var brioBone))
            {
                if (opts.ApplyRotation && brioBone.HasRotation)
                    curRot = ToGodotQuat(brioBone.Rotation).Normalized();

                if (applyPos && brioBone.HasPosition)
                    curPos = ToGodotVec3(brioBone.Position);

                if (opts.ApplyScale && brioBone.HasScale)
                    curScale = ToGodotVec3(brioBone.Scale);
            }

            mPos[i] = curPos;
            mRot[i] = curRot;
            mScale[i] = curScale;
        }

        // Convert Model-Space back to Godot local bone poses so downstream manual edits & Creator sliders layer naturally
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            int p = _targetSkel.Bones[i].ParentIndex;
            if (p < 0 || p >= n || p == i)
            {
                _skel3D.SetBonePosePosition(i, mPos[i]);
                _skel3D.SetBonePoseRotation(i, mRot[i]);
                _skel3D.SetBonePoseScale(i, mScale[i]);
            }
            else
            {
                var invPRot = mRot[p].Inverse();
                var lRot = (invPRot * mRot[i]).Normalized();
                var lPos = SafeDiv(invPRot * (mPos[i] - mPos[p]), mScale[p]);
                var lScale = SafeDiv(mScale[i], mScale[p]);
                _skel3D.SetBonePosePosition(i, lPos);
                _skel3D.SetBonePoseRotation(i, lRot);
                _skel3D.SetBonePoseScale(i, lScale);
            }
        }
    }

    private void ApplyCustomizePlusLayer()
    {
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0)
            return;

        ComputeModelSpaceFromLocal(out var mPos, out var mRot, out var mScale);
        int n = _targetSkel.Bones.Count;

        // 1. Handle n_root specially (matches CustomizePlus ArmatureManager: scales/translates whole character around origin)
        if (_customizeBones.TryGetValue("n_root", out var rootTf) && rootTf.IsEdited())
        {
            var rScale = ToGodotVec3(rootTf.Scaling);
            var rRot = ToGodotQuat(rootTf.GetRotationQuaternion());
            var rTrans = ToGodotVec3(rootTf.Translation);
            bool hasRScale = (rScale - Vector3.One).LengthSquared() > 1e-6f && rScale.X != 0f && rScale.Y != 0f && rScale.Z != 0f;
            bool hasRRot = rootTf.Rotation.LengthSquared() > 1e-4f;
            bool hasRTrans = rTrans.LengthSquared() > 1e-8f;

            for (int i = 0; i < n; i++)
            {
                if (hasRScale)
                {
                    mPos[i] = MulComp(mPos[i], rScale);
                    mScale[i] = MulComp(mScale[i], rScale);
                }
                if (hasRRot)
                {
                    mPos[i] = rRot * mPos[i];
                    mRot[i] = (rRot * mRot[i]).Normalized();
                }
                if (hasRTrans)
                    mPos[i] += rTrans;
            }
        }

        // 2. Apply per-bone Model-Space transforms & exact Customize+ PropagateChildren in topological order
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int idx = _topoOrder[k];
            string boneName = _targetSkel.Bones[idx].Name;
            if (boneName == "n_root")
                continue;

            if (!_customizeBones.TryGetValue(boneName, out var ctf) || !ctf.IsEdited())
                continue;

            var initialPos = mPos[idx];
            var initialRot = mRot[idx];
            var initialScale = mScale[idx];

            var cScale = ToGodotVec3(ctf.Scaling);
            var newScale = MulComp(initialScale, cScale);
            var rotDelta = ToGodotQuat(ctf.GetRotationQuaternion());
            var newRot = (initialRot * rotDelta).Normalized();
            var newPos = initialPos + (newRot * ToGodotVec3(ctf.Translation));

            mPos[idx] = newPos;
            mRot[idx] = newRot;
            mScale[idx] = newScale;

            bool propT = ctf.PropagateTranslation && ctf.Translation.LengthSquared() > 1e-8f;
            bool propR = ctf.PropagateRotation && ctf.Rotation.LengthSquared() > 1e-4f;
            bool propS = ctf.PropagateScale &&
                         ((cScale - Vector3.One).LengthSquared() > 1e-6f ||
                          (ctf.ChildScalingIndependent && (ToGodotVec3(ctf.ChildScaling) - Vector3.One).LengthSquared() > 1e-6f));

            if (propT || propR || propS)
            {
                var deltaRot = (newRot * initialRot.Inverse()).Normalized();
                var childScaleTarget = ctf.ChildScalingIndependent
                    ? MulComp(initialScale, ToGodotVec3(ctf.ChildScaling))
                    : newScale;
                var deltaScale = SafeDiv(childScaleTarget, initialScale);
                var anchorPos = propT ? newPos : initialPos;

                foreach (int d in _descendants[idx])
                {
                    var offset = mPos[d] - initialPos;
                    if (propS)
                    {
                        offset = MulComp(offset, deltaScale);
                        mScale[d] = MulComp(mScale[d], deltaScale);
                    }
                    if (propR)
                    {
                        offset = deltaRot * offset;
                        mRot[d] = (deltaRot * mRot[d]).Normalized();
                    }
                    mPos[d] = anchorPos + offset;
                }
            }
        }

        // 3. Push exact Model-Space transforms to Skeleton3D global pose buffer so non-propagating scales never shear/distort children!
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            var basis = new Basis(mRot[i]) * Basis.FromScale(mScale[i]);
            _skel3D.SetBoneGlobalPose(i, new Transform3D(basis, mPos[i]));
        }
    }

    private static Quaternion ToGodotQuat(System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    private static Vector3 MulComp(Vector3 a, Vector3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
    private static Vector3 SafeDiv(Vector3 a, Vector3 b) => new(
        Mathf.Abs(b.X) > 1e-5f ? a.X / b.X : a.X,
        Mathf.Abs(b.Y) > 1e-5f ? a.Y / b.Y : a.Y,
        Mathf.Abs(b.Z) > 1e-5f ? a.Z / b.Z : a.Z);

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
