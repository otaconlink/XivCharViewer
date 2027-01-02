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
    public event Action<bool>? WeaponsVisibilityChanged;
    public event Action<SkillVfxInfo, float>? SkillVfxTriggered;
    public event Action<float>? SkillVfxProgressed;
    public event Action? SkillVfxCleared;
    public event Action? AnimationStopped;
    public event Action? ManualPoseHistoryChanged;

    private sealed class WeaponAnimState
    {
        public required WeaponRigHandle Rig { get; init; }
        public DecodedAnimation? IdleAnim { get; set; }
        public DecodedAnimation? ActionAnim { get; set; }
        public float Time { get; set; }
        public bool LoopAction { get; set; }
    }

    private Skeleton3D? _skel3D;
    private XivSkeleton? _targetSkel;
    private XivSkeleton? _sourceSkel;
    private SkeletonDecoder? _skeletonDecoder;
    private HavokSplineDecoder? _splineDecoder;
    private readonly List<WeaponAnimState> _weaponAnimStates = new();
    private SkillVfxInfo? _activeSkillVfx;
    private bool _isOneShot;
    private float _pendingWeaponSwitchTime = -1f;
    private Action? _pendingWeaponSwitchCallback;

    private DecodedAnimation? _activeAnim;
    private DecodedAnimation? _defaultIdleAnim;
    private DecodedAnimation? _defaultIdleIntroAnim;
    private DecodedAnimation? _defaultIdleFallbackFacial;
    private Dictionary<string, DecodedAnimation>? _defaultIdleTimedFacial;
    private DecodedAnimation? _defaultIdleIntroFallbackFacial;
    private Dictionary<string, DecodedAnimation>? _defaultIdleIntroTimedFacial;
    private XivSkeleton? _defaultIdleSourceSkel;
    private float _defaultIdleTime;
    private bool _playingDefaultIdleIntro;

    // Smooth bone-pose crossfade buffer (used when cycling /cpose e.g. Pose 2 -> Pose 3 directly without snapping back to Pose 1!)
    private Vector3[]? _blendFromPos;
    private Quaternion[]? _blendFromRot;
    private Vector3[]? _blendFromScale;
    private float _blendElapsed;
    private float _blendDuration;

    private DecodedAnimation? _emoteFacialAnim;
    private Dictionary<string, DecodedAnimation>? _timedFacialClips;
    private DecodedAnimation? _nextLoopAnim;
    private DecodedAnimation? _nextLoopFallbackFacial;
    private Dictionary<string, DecodedAnimation>? _nextLoopTimedFacial;
    private SkillVfxInfo? _nextLoopSkillVfx;
    private Action? _onTransitionToLoop;
    private DecodedAnimation? _manualFacialAnim;
    private DecodedAnimation? _blinkAnim;
    private DecodedAnimation? _tailIdleAnim;
    private float _tailIdleTime;

    private static readonly HashSet<string> AnimatedPositionBones = new(StringComparer.Ordinal)
    {
        "n_hara", "n_root",
        "n_buki_r", "n_buki_l", "n_buki_tate_r", "n_buki_tate_l",
        "j_buki_kosi_l", "j_buki_kosi_r", "j_buki_sebo_l", "j_buki_sebo_r",
        "n_throw"
    };

    private readonly Dictionary<string, Vector3> _manualEulerDeg = new(StringComparer.Ordinal);
    private readonly PoseUndoHistory _poseUndoHistory = new(maxDepth: 50);
    private Dictionary<string, System.Numerics.Vector3>? _pendingDragSnapshot;
    private Vector3[]? _settledFurnitureBonePosCache;
    private Vector3 _bustScale = Vector3.One;
    private float _tailOrEarScale = 1.0f;

    // Topological bone order (parents before children), transitive descendants & global rest rotations
    private int[] _topoOrder = Array.Empty<int>();
    private int[][] _descendants = Array.Empty<int[]>();
    private Quaternion[] _restGlobalRot = Array.Empty<Quaternion>();

    // GPose-style Camera / Mouse Look-At state (smoothly tracks rendered camera lens or mouse cursor with eyes + head/neck!)
    private Camera3D? _lookAtCamera;
    private Viewport? _lookAtViewport;
    private Control? _lookAtScreenControl;
    private LookAtMode _lookAtMode = LookAtMode.Off;
    private LookAtTarget _lookAtTarget = LookAtTarget.Camera;
    private bool _lookAtFrozen;
    private Vector3 _frozenLookAtWorldPos;
    private Quaternion _preLookAtHeadDelta = Quaternion.Identity;
    private Vector3 _preLookAtEyeOriginLocal = new(0f, 1.48f, 0.05f);
    private bool _hasPreLookAtFrame;
    private float _curNeckYaw;
    private float _curNeckPitch;
    private float _curHeadYaw;
    private float _curHeadPitch;
    private float _curEyeYaw;
    private float _curEyePitch;
    private bool _hasActiveLookAt;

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
    public bool IsPlayingCustomEmote => _activeAnim is not null;
    public bool AreWeaponsHiddenByEmote { get; private set; }
    public string? ActiveBrioPoseName => _activeBrioPose?.Name;
    public bool CustomizePlusEnabled => _customizePlusEnabled;
    public int CustomizePlusEditedCount => _customizeBones.Values.Count(b => b.IsEdited());
    public LookAtMode LookAtMode => _lookAtMode;
    public LookAtTarget LookAtTarget => _lookAtTarget;
    public bool LookAtFrozen => _lookAtFrozen;

    private bool _externalTimeStepMode;

    /// <summary>
    /// Enables deterministic frame-by-frame stepping for offline Turntable / Emote GIF &amp; Video recording.
    /// </summary>
    public void SetExternalTimeStepMode(bool enabled) => _externalTimeStepMode = enabled;

    public float GetRecordableClipDuration()
    {
        if (_activeAnim is { Duration: > 0.1f })
            return Math.Clamp(_activeAnim.Duration / Math.Max(0.1f, PlaybackSpeed), 0.5f, 12.0f);

        var idle = _playingDefaultIdleIntro ? _defaultIdleIntroAnim : _defaultIdleAnim;
        if (idle is { Duration: > 0.1f })
            return Math.Clamp(idle.Duration, 1.5f, 8.0f);

        return 3.0f;
    }

    public void ResetClipToStartForRecording()
    {
        if (_activeAnim is not null)
        {
            CurrentTime = 0f;
            _facialTime = 0f;
            IsPlaying = true;
            if (_activeSkillVfx is not null)
                SkillVfxTriggered?.Invoke(_activeSkillVfx, _activeAnim.Duration);
        }
        else if (_defaultIdleAnim is not null)
        {
            _defaultIdleTime = 0f;
        }
        ApplyCurrentPose();
        ApplyWeaponPoses();
    }

    public void StepDeterministic(float dtSeconds)
    {
        AdvanceFrame(dtSeconds);
    }

    public void BindCamera(Camera3D? camera, Viewport? viewport = null, Control? screenControl = null)
    {
        _lookAtCamera = camera;
        _lookAtViewport = viewport ?? camera?.GetViewport();
        _lookAtScreenControl = screenControl;
    }

    public void SetLookAtMode(LookAtMode mode)
    {
        if (_lookAtMode == mode)
            return;
        _lookAtMode = mode;
        if (mode == LookAtMode.Off)
            _lookAtFrozen = false;
        else if (_lookAtFrozen && TryResolveLiveLookAtWorldTarget(out var liveTarget))
            _frozenLookAtWorldPos = liveTarget;
    }

    public void SetLookAtTarget(LookAtTarget target)
    {
        if (_lookAtTarget == target)
            return;
        _lookAtTarget = target;
        if (_lookAtFrozen && TryResolveLiveLookAtWorldTarget(out var liveTarget))
            _frozenLookAtWorldPos = liveTarget;
    }

    public void SetLookAtFrozen(bool frozen)
    {
        _lookAtFrozen = frozen && _lookAtMode != LookAtMode.Off;
        if (_lookAtFrozen && TryResolveLiveLookAtWorldTarget(out var liveTarget))
            _frozenLookAtWorldPos = liveTarget;
    }

    private void InvalidateSettledFurnitureCache() => _settledFurnitureBonePosCache = null;

    public void SetBodyProportions(Vector3 bustScale, float tailOrEarScale)
    {
        _bustScale = bustScale;
        _tailOrEarScale = Mathf.Clamp(tailOrEarScale, 0.5f, 1.8f);
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
    }

    /// <summary>
    /// Sets the background default idle posture (null = Creator Rest A-Pose; non-null = official FFXIV
    /// in-game standing / battle / sit / lie idle + /cpose loop with optional smooth intro transition,
    /// synchronized facial expressions, and live skeleton crossfading from the previous pose).
    /// Plays automatically whenever no emote or Brio static pose is active.
    /// </summary>
    public void SetDefaultIdleAnimation(
        DecodedAnimation? loopAnim,
        DecodedAnimation? introAnim = null,
        DecodedAnimation? fallbackFacial = null,
        Dictionary<string, DecodedAnimation>? timedFacial = null,
        DecodedAnimation? introFallbackFacial = null,
        Dictionary<string, DecodedAnimation>? introTimedFacial = null,
        float crossfadeSeconds = 0.0f)
    {
        if (crossfadeSeconds > 0.01f && _skel3D is not null && _targetSkel is not null && _targetSkel.Bones.Count > 0)
            SnapshotCurrentSkeletonForBlend(crossfadeSeconds);
        else
            ClearBlendSnapshot();

        _defaultIdleAnim = loopAnim;
        _defaultIdleIntroAnim = introAnim;
        _defaultIdleFallbackFacial = fallbackFacial;
        _defaultIdleTimedFacial = timedFacial;
        _defaultIdleIntroFallbackFacial = introFallbackFacial;
        _defaultIdleIntroTimedFacial = introTimedFacial;
        _playingDefaultIdleIntro = introAnim is not null;
        _defaultIdleTime = 0f;
        var first = introAnim ?? loopAnim;
        _defaultIdleSourceSkel = first is not null
            ? (_skeletonDecoder?.GetBaseSkeleton(first.SourceRaceCode) ?? _targetSkel)
            : null;
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
    }

    private void SnapshotCurrentSkeletonForBlend(float durationSeconds)
    {
        if (_skel3D is null || _targetSkel is null || _targetSkel.Bones.Count == 0)
            return;

        int n = _targetSkel.Bones.Count;
        _blendFromPos = new Vector3[n];
        _blendFromRot = new Quaternion[n];
        _blendFromScale = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            _blendFromPos[i] = _skel3D.GetBonePosePosition(i);
            _blendFromRot[i] = _skel3D.GetBonePoseRotation(i).Normalized();
            _blendFromScale[i] = _skel3D.GetBonePoseScale(i);
        }
        _blendElapsed = 0f;
        _blendDuration = MathF.Max(0.05f, durationSeconds);
    }

    private void ClearBlendSnapshot()
    {
        _blendFromPos = null;
        _blendFromRot = null;
        _blendFromScale = null;
        _blendElapsed = 0f;
        _blendDuration = 0f;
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
        ClearBlendSnapshot();
        InvalidateSettledFurnitureCache();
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
            _timedFacialClips = null;
            ClearQueuedLoop();
            CurrentTime = 0f;
            PlaybackTimeUpdated?.Invoke(0f, 0f);
        }

        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
    }

    public void ClearBrioPose()
    {
        if (_activeBrioPose is null) return;
        _activeBrioPose = null;
        InvalidateSettledFurnitureCache();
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
        InvalidateSettledFurnitureCache();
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
        InvalidateSettledFurnitureCache();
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

        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
    }

    public void ResetCustomizePlus()
    {
        _customizeBones.Clear();
        InvalidateSettledFurnitureCache();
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

    /// <summary>
    /// Binds animated weapon skeletons (e.g. Arcanist/SMN/SCH Grimoires, Bows, AST Globes, Reaper Scythes,
    /// Gunblades, Pictomancer Brushes, Sage Nouliths) and initializes their drawn/sheathed idle or draw/sheathe transition clips.
    /// </summary>
    public void BindWeaponRigs(
        IReadOnlyList<WeaponRigHandle> rigs,
        HavokSplineDecoder? splineDecoder,
        bool playTransition = false)
    {
        _splineDecoder = splineDecoder;
        _weaponAnimStates.Clear();

        foreach (var rig in rigs)
        {
            if (!GodotObject.IsInstanceValid(rig.Skeleton3D))
                continue;

            var st = new WeaponAnimState { Rig = rig };
            if (splineDecoder is not null)
            {
                string idleClip = rig.IsSheathed ? "cbnw_id0" : "cbbw_id0";
                st.IdleAnim = splineDecoder.DecodeWeaponClip(
                    rig.WeaponModelId, rig.WeaponBodyId, idleClip, rig.FallbackWeaponModelId);

                if (playTransition)
                {
                    string transClip = rig.IsSheathed ? "cbbw_deact" : "cbbw_activ";
                    st.ActionAnim = splineDecoder.DecodeWeaponClip(
                        rig.WeaponModelId, rig.WeaponBodyId, transClip, rig.FallbackWeaponModelId);
                    st.LoopAction = false;
                }
            }
            _weaponAnimStates.Add(st);
        }

        ApplyWeaponPoses();
    }

    /// <summary>
    /// Updates each animated weapon rig's idle clip (cbbw_id0 drawn vs cbnw_id0 sheathed) and optionally
    /// triggers a one-shot weapon transition clip (cbbw_activ / cbbw_deact) right at the hand-off moment.
    /// </summary>
    public void UpdateWeaponRigSheathedState(bool sheathed, string? transitionClip = null)
    {
        if (_splineDecoder is null)
            return;

        foreach (var wst in _weaponAnimStates)
        {
            string idleClip = sheathed ? "cbnw_id0" : "cbbw_id0";
            wst.IdleAnim = _splineDecoder.DecodeWeaponClip(
                wst.Rig.WeaponModelId, wst.Rig.WeaponBodyId, idleClip, wst.Rig.FallbackWeaponModelId);

            if (!string.IsNullOrWhiteSpace(transitionClip))
            {
                wst.ActionAnim = _splineDecoder.DecodeWeaponClip(
                    wst.Rig.WeaponModelId, wst.Rig.WeaponBodyId, transitionClip, wst.Rig.FallbackWeaponModelId);
                wst.LoopAction = false;
                wst.Time = 0f;
            }
        }

        ApplyWeaponPoses();
    }

    public void PlayAnimation(
        DecodedAnimation anim,
        DecodedAnimation? linkedFacialAnim = null,
        bool keepWeaponsVisible = false,
        string? weaponClipName = null,
        SkillVfxInfo? skillVfx = null,
        bool oneShot = false,
        float weaponSwitchTime = -1f,
        Action? onWeaponSwitch = null,
        Dictionary<string, DecodedAnimation>? timedFacialClips = null,
        DecodedAnimation? nextLoopAnim = null,
        DecodedAnimation? nextLoopFallbackFacial = null,
        Dictionary<string, DecodedAnimation>? nextLoopTimedFacial = null,
        SkillVfxInfo? nextLoopSkillVfx = null,
        Action? onTransitionToLoop = null)
    {
        FlushPendingWeaponSwitch();
        ClearQueuedLoop();
        ClearBlendSnapshot();

        _activeAnim = anim;
        _emoteFacialAnim = linkedFacialAnim;
        _timedFacialClips = timedFacialClips;
        _nextLoopAnim = nextLoopAnim;
        _nextLoopFallbackFacial = nextLoopFallbackFacial;
        _nextLoopTimedFacial = nextLoopTimedFacial;
        _nextLoopSkillVfx = nextLoopSkillVfx;
        _onTransitionToLoop = onTransitionToLoop;
        _sourceSkel = _skeletonDecoder?.GetBaseSkeleton(anim.SourceRaceCode) ?? _targetSkel;
        _activeSkillVfx = skillVfx;
        _isOneShot = oneShot;
        _pendingWeaponSwitchTime = weaponSwitchTime;
        _pendingWeaponSwitchCallback = onWeaponSwitch;
        CurrentTime = 0f;
        _facialTime = 0f;
        IsPlaying = true;
        AreWeaponsHiddenByEmote = !keepWeaponsVisible;
        WeaponsVisibilityChanged?.Invoke(keepWeaponsVisible);

        // Sync weapon animations (only override right away when there isn't a delayed mid-clip hand-off!)
        if (onWeaponSwitch is null)
        {
            foreach (var wst in _weaponAnimStates)
            {
                wst.Time = 0f;
                wst.ActionAnim = null;
                wst.LoopAction = !oneShot && Loop;

                if (keepWeaponsVisible && _splineDecoder is not null)
                {
                    DecodedAnimation? wepAnim = null;
                    if (!string.IsNullOrWhiteSpace(weaponClipName))
                    {
                        wepAnim = _splineDecoder.DecodeWeaponClip(
                            wst.Rig.WeaponModelId, wst.Rig.WeaponBodyId, weaponClipName, wst.Rig.FallbackWeaponModelId);
                    }
                    if (wepAnim is null && !wst.Rig.IsSheathed)
                    {
                        wepAnim = _splineDecoder.DecodeWeaponClip(
                            wst.Rig.WeaponModelId, wst.Rig.WeaponBodyId, "cbbw_id0", wst.Rig.FallbackWeaponModelId);
                    }
                    wst.ActionAnim = wepAnim;
                }
            }
        }

        if (skillVfx is not null)
            SkillVfxTriggered?.Invoke(skillVfx, anim.Duration);
        else
            SkillVfxCleared?.Invoke();

        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ApplyWeaponPoses();
        PlaybackTimeUpdated?.Invoke(CurrentTime, Duration);
    }

    private void FlushPendingWeaponSwitch()
    {
        if (_pendingWeaponSwitchCallback is { } cb)
        {
            _pendingWeaponSwitchCallback = null;
            _pendingWeaponSwitchTime = -1f;
            cb.Invoke();
        }
    }

    private void ClearQueuedLoop()
    {
        _nextLoopAnim = null;
        _nextLoopFallbackFacial = null;
        _nextLoopTimedFacial = null;
        _nextLoopSkillVfx = null;
        _onTransitionToLoop = null;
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
        FlushPendingWeaponSwitch();
        ClearQueuedLoop();
        ClearBlendSnapshot();
        _activeAnim = null;
        _emoteFacialAnim = null;
        _timedFacialClips = null;
        _activeSkillVfx = null;
        _isOneShot = false;
        IsPlaying = false;
        CurrentTime = 0f;
        _facialTime = 0f;
        AreWeaponsHiddenByEmote = false;
        WeaponsVisibilityChanged?.Invoke(true);
        SkillVfxCleared?.Invoke();
        AnimationStopped?.Invoke();

        foreach (var wst in _weaponAnimStates)
        {
            wst.ActionAnim = null;
            wst.Time = 0f;
        }

        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ApplyWeaponPoses();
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

    public bool CanUndoManualPose => _poseUndoHistory.CanUndo;
    public bool CanRedoManualPose => _poseUndoHistory.CanRedo;
    public int ManualPoseUndoCount => _poseUndoHistory.UndoCount;
    public int ManualPoseRedoCount => _poseUndoHistory.RedoCount;

    public Vector3 GetManualBoneEuler(string boneName)
        => _manualEulerDeg.TryGetValue(boneName, out var v) ? v : Vector3.Zero;

    public void BeginManualPoseDrag()
    {
        _pendingDragSnapshot = SnapshotManualPoseForHistory();
    }

    public void CommitManualPoseDrag()
    {
        if (_pendingDragSnapshot is null)
            return;
        var before = _pendingDragSnapshot;
        _pendingDragSnapshot = null;
        var after = SnapshotManualPoseForHistory();
        if (!ManualMapsEqual(before, after))
        {
            _poseUndoHistory.RecordBeforeChange(before);
            ManualPoseHistoryChanged?.Invoke();
        }
    }

    public void SetManualBoneEuler(string boneName, Vector3 eulerDeg, bool recordUndo = false)
    {
        if (recordUndo && _pendingDragSnapshot is null)
            _poseUndoHistory.RecordBeforeChange(SnapshotManualPoseForHistory());

        if (eulerDeg.LengthSquared() < 0.0001f)
            _manualEulerDeg.Remove(boneName);
        else
            _manualEulerDeg[boneName] = eulerDeg;

        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        if (recordUndo && _pendingDragSnapshot is null)
            ManualPoseHistoryChanged?.Invoke();
    }

    public void ResetManualPose(bool recordUndo = true)
    {
        if (_manualEulerDeg.Count == 0)
            return;
        if (recordUndo)
            _poseUndoHistory.RecordBeforeChange(SnapshotManualPoseForHistory());
        _manualEulerDeg.Clear();
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        if (recordUndo)
            ManualPoseHistoryChanged?.Invoke();
    }

    public bool UndoManualPose()
    {
        var prev = _poseUndoHistory.Undo(SnapshotManualPoseForHistory());
        if (prev is null) return false;
        RestoreManualPoseFromHistory(prev);
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ManualPoseHistoryChanged?.Invoke();
        return true;
    }

    public bool RedoManualPose()
    {
        var next = _poseUndoHistory.Redo(SnapshotManualPoseForHistory());
        if (next is null) return false;
        RestoreManualPoseFromHistory(next);
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ManualPoseHistoryChanged?.Invoke();
        return true;
    }

    public string? MirrorManualBone(string sourceBone)
    {
        var map = SnapshotManualPoseForHistory();
        string? twin = PoseUndoHistory.GetTwinBoneName(sourceBone);
        if (twin is null) return null;

        _poseUndoHistory.RecordBeforeChange(map);
        PoseUndoHistory.MirrorSingleBone(map, sourceBone);
        RestoreManualPoseFromHistory(map);
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ManualPoseHistoryChanged?.Invoke();
        return twin;
    }

    public void MirrorEntireManualPose()
    {
        if (_manualEulerDeg.Count == 0)
            return;
        var before = SnapshotManualPoseForHistory();
        _poseUndoHistory.RecordBeforeChange(before);
        var mirrored = PoseUndoHistory.MirrorEntirePose(before);
        RestoreManualPoseFromHistory(mirrored);
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        ManualPoseHistoryChanged?.Invoke();
    }

    public Dictionary<string, float[]> ExportManualPoseDto()
        => _manualEulerDeg.ToDictionary(kv => kv.Key, kv => new[] { kv.Value.X, kv.Value.Y, kv.Value.Z });

    public void ImportManualPoseDto(IReadOnlyDictionary<string, float[]>? dto, bool recordUndo = true)
    {
        if (recordUndo)
            _poseUndoHistory.RecordBeforeChange(SnapshotManualPoseForHistory());

        _manualEulerDeg.Clear();
        if (dto is not null)
        {
            foreach (var (bone, arr) in dto)
            {
                if (arr is { Length: >= 3 })
                    _manualEulerDeg[bone] = new Vector3(arr[0], arr[1], arr[2]);
            }
        }
        InvalidateSettledFurnitureCache();
        ApplyCurrentPose();
        if (recordUndo)
            ManualPoseHistoryChanged?.Invoke();
    }

    private Dictionary<string, System.Numerics.Vector3> SnapshotManualPoseForHistory()
    {
        var map = new Dictionary<string, System.Numerics.Vector3>(_manualEulerDeg.Count, StringComparer.Ordinal);
        foreach (var (k, v) in _manualEulerDeg)
        {
            if (v.LengthSquared() >= 0.0001f)
                map[k] = new System.Numerics.Vector3(v.X, v.Y, v.Z);
        }
        return map;
    }

    private void RestoreManualPoseFromHistory(IReadOnlyDictionary<string, System.Numerics.Vector3> map)
    {
        _manualEulerDeg.Clear();
        foreach (var (k, v) in map)
        {
            if (v.LengthSquared() >= 0.0001f)
                _manualEulerDeg[k] = new Vector3(v.X, v.Y, v.Z);
        }
    }

    private static bool ManualMapsEqual(
        IReadOnlyDictionary<string, System.Numerics.Vector3> a,
        IReadOnlyDictionary<string, System.Numerics.Vector3> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var (k, va) in a)
        {
            if (!b.TryGetValue(k, out var vb) || System.Numerics.Vector3.DistanceSquared(va, vb) > 1e-4f)
                return false;
        }
        return true;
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
        ImportManualPoseDto(dto, recordUndo: true);
    }

    public override void _Process(double delta)
    {
        if (_externalTimeStepMode)
            return;
        AdvanceFrame((float)delta);
    }

    private void AdvanceFrame(float dt)
    {
        if (_skel3D is null)
            return;

        bool needsApply = false;

        if (IsPlaying && _activeAnim is not null)
        {
            CurrentTime += dt * PlaybackSpeed;

            // Fire scheduled draw/sheathe weapon hand-off at the exact frame the arm reaches the sheath/hilt!
            if (_pendingWeaponSwitchCallback is not null && CurrentTime >= _pendingWeaponSwitchTime)
                FlushPendingWeaponSwitch();

            if (CurrentTime >= _activeAnim.Duration)
            {
                FlushPendingWeaponSwitch();
                if (_nextLoopAnim is not null)
                {
                    // Seamless transition from *_start intro (e.g. /bouquet kneeling, /devourtaco start) into *_loop!
                    var loopAnim = _nextLoopAnim;
                    var loopFallbackFace = _nextLoopFallbackFacial;
                    var loopTimedFace = _nextLoopTimedFacial;
                    var loopVfx = _nextLoopSkillVfx;
                    var loopCb = _onTransitionToLoop;
                    ClearQueuedLoop();

                    _activeAnim = loopAnim;
                    _emoteFacialAnim = loopFallbackFace;
                    _timedFacialClips = loopTimedFace;
                    _sourceSkel = _skeletonDecoder?.GetBaseSkeleton(loopAnim.SourceRaceCode) ?? _targetSkel;
                    CurrentTime = 0f;
                    _facialTime = 0f;
                    InvalidateSettledFurnitureCache();
                    loopCb?.Invoke();

                    if (loopVfx is not null)
                    {
                        _activeSkillVfx = loopVfx;
                        SkillVfxTriggered?.Invoke(loopVfx, loopAnim.Duration);
                    }
                    else if (_activeSkillVfx is not null)
                    {
                        _activeSkillVfx = null;
                        SkillVfxCleared?.Invoke();
                    }
                }
                else if (!_isOneShot && Loop && _activeAnim.Duration > 0.001f)
                {
                    CurrentTime %= _activeAnim.Duration;
                    if (_activeSkillVfx is not null)
                        SkillVfxTriggered?.Invoke(_activeSkillVfx, _activeAnim.Duration);
                }
                else
                {
                    CurrentTime = _activeAnim.Duration;
                    IsPlaying = false;
                    if (_isOneShot)
                    {
                        _activeAnim = null;
                        _isOneShot = false;
                        CurrentTime = 0f;
                        InvalidateSettledFurnitureCache();
                    }
                }
            }
            _facialTime = CurrentTime;
            needsApply = true;
            PlaybackTimeUpdated?.Invoke(CurrentTime, Duration);

            if (_activeSkillVfx is not null && _activeAnim is { Duration: > 0.001f })
                SkillVfxProgressed?.Invoke(CurrentTime / _activeAnim.Duration);
        }
        else if (_activeAnim is null && _activeBrioPose is null &&
                 (_defaultIdleIntroAnim is not null || _defaultIdleAnim is not null))
        {
            var idleClip = _playingDefaultIdleIntro ? _defaultIdleIntroAnim : _defaultIdleAnim;
            if (idleClip is not null && idleClip.Duration > 0.001f)
            {
                _defaultIdleTime += dt;
                if (_defaultIdleTime >= idleClip.Duration)
                {
                    if (_playingDefaultIdleIntro && _defaultIdleAnim is not null)
                    {
                        _playingDefaultIdleIntro = false;
                        _defaultIdleTime = 0f;
                        _defaultIdleSourceSkel = _skeletonDecoder?.GetBaseSkeleton(_defaultIdleAnim.SourceRaceCode) ?? _targetSkel;
                    }
                    else
                    {
                        _defaultIdleTime %= idleClip.Duration;
                    }
                }
                needsApply = true;
            }
        }
        else if (_manualFacialAnim is not null && _manualFacialAnim.NumFrames > 2)
        {
            _facialTime += dt * PlaybackSpeed;
            if (_facialTime > _manualFacialAnim.Duration)
                _facialTime = _manualFacialAnim.Duration;
            needsApply = true;
        }

        if (_blendDuration > 0f)
        {
            _blendElapsed += dt;
            if (_blendElapsed >= _blendDuration)
                ClearBlendSnapshot();
            needsApply = true;
        }

        // Subtle periodic natural eye blink (cfxb_blink1) when no facial expression overrides eyelids
        if (AutoBlink && _blinkAnim is not null && !HasActiveFacialOverride())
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

        // Subtle natural idle tail sway (Miqo'te, Au Ra, Hrothgar) when active emote/idle doesn't drive tail bones
        var activeBodyForTail = _activeAnim ?? (_activeBrioPose is null ? (_playingDefaultIdleIntro ? _defaultIdleIntroAnim : _defaultIdleAnim) : null);
        if (_tailIdleAnim is not null && _tailIdleAnim.Duration > 0.01f &&
            (activeBodyForTail is null || !activeBodyForTail.Tracks.ContainsKey("n_sippo_a")))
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

        // Smooth GPose Camera Look-At damping (runs continuously while Look-At is active or relaxing back to 0)
        if (_lookAtMode != LookAtMode.Off || _hasActiveLookAt)
        {
            if (UpdateLookAtSmoothing(dt))
                needsApply = true;
        }

        if (needsApply)
            ApplyCurrentPose();

        // Advance animated weapon skeletons (Grimoire pages opening/closing, Bow flex, AST rings, Sage Nouliths, etc.)
        if (_weaponAnimStates.Count > 0)
        {
            bool anyWeaponAdvanced = false;
            foreach (var wst in _weaponAnimStates)
            {
                var clip = wst.ActionAnim ?? wst.IdleAnim;
                if (clip is null || clip.Duration <= 0.001f)
                    continue;

                wst.Time += dt * PlaybackSpeed;
                if (wst.ActionAnim is not null && wst.Time >= clip.Duration)
                {
                    if (wst.LoopAction && Loop && IsPlaying)
                        wst.Time %= clip.Duration;
                    else
                    {
                        // Transition smoothly from one-shot draw/sheathe/skill clip back into weapon idle clip!
                        wst.ActionAnim = null;
                        wst.Time = 0f;
                    }
                }
                else if (wst.ActionAnim is null && clip.Duration > 0.001f)
                {
                    wst.Time %= clip.Duration;
                }
                anyWeaponAdvanced = true;
            }

            if (anyWeaponAdvanced)
                ApplyWeaponPoses();
        }
    }

    private void ApplyWeaponPoses()
    {
        foreach (var wst in _weaponAnimStates)
        {
            var skel3D = wst.Rig.Skeleton3D;
            var xivSkel = wst.Rig.XivSkeleton;
            if (!GodotObject.IsInstanceValid(skel3D))
                continue;

            skel3D.ResetBonePoses();
            var clip = wst.ActionAnim ?? wst.IdleAnim;
            if (clip is null || clip.NumFrames <= 0)
                continue;

            SampleFrames(clip, wst.Time, loop: wst.ActionAnim is null, out int f0, out int f1, out float t);

            foreach (var (boneName, track) in clip.Tracks)
            {
                int boneIdx = xivSkel.FindBone(boneName);
                if (boneIdx < 0)
                    continue;

                if (track.HasRotation)
                {
                    var rot = SampleRotation(track, f0, f1, t);
                    if (clip.IsAdditive)
                        skel3D.SetBonePoseRotation(boneIdx, (skel3D.GetBonePoseRotation(boneIdx) * rot).Normalized());
                    else
                        skel3D.SetBonePoseRotation(boneIdx, rot);
                }

                if (track.HasPosition)
                {
                    var p = System.Numerics.Vector3.Lerp(track.Positions[f0], track.Positions[f1], t);
                    skel3D.SetBonePosePosition(boneIdx, new Vector3(p.X, p.Y, p.Z));
                }

                if (track.HasScale)
                {
                    var s = System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t);
                    skel3D.SetBonePoseScale(boneIdx, new Vector3(s.X, s.Y, s.Z));
                }
            }
        }
    }

    private DecodedAnimation? ActiveFacialAnim => _manualFacialAnim ?? _emoteFacialAnim;

    private bool HasActiveFacialOverride()
    {
        if (_manualFacialAnim is not null)
            return _manualFacialAnim.Tracks.Count > 0;

        var (bodyAnim, bodyTime, timedClips, fallbackClip) = GetActiveAutoFacialContext();
        if (bodyAnim is { FacialCues.Count: > 0 } && timedClips is { Count: > 0 })
        {
            foreach (var cue in bodyAnim.FacialCues)
            {
                if (bodyTime >= cue.StartTime && bodyTime <= cue.StartTime + cue.Duration &&
                    timedClips.ContainsKey(cue.ClipName))
                    return true;
            }
            return false;
        }

        return fallbackClip is { Tracks.Count: > 0 };
    }

    private (DecodedAnimation? BodyAnim, float BodyTime, Dictionary<string, DecodedAnimation>? TimedClips, DecodedAnimation? FallbackClip) GetActiveAutoFacialContext()
    {
        if (_activeAnim is not null)
            return (_activeAnim, CurrentTime, _timedFacialClips, _emoteFacialAnim);

        if (_activeBrioPose is null)
        {
            if (_playingDefaultIdleIntro && _defaultIdleIntroAnim is not null)
                return (_defaultIdleIntroAnim, _defaultIdleTime, _defaultIdleIntroTimedFacial, _defaultIdleIntroFallbackFacial);
            if (_defaultIdleAnim is not null)
                return (_defaultIdleAnim, _defaultIdleTime, _defaultIdleTimedFacial, _defaultIdleFallbackFacial);
        }

        return (null, 0f, null, null);
    }

    public void ApplyCurrentPose()
    {
        if (_skel3D is null || _targetSkel is null)
            return;

        _skel3D.ResetBonePoses();

        // 1. Apply active Body Emote (or background In-Game Default Idle / /cpose when no emote is playing!)
        DecodedAnimation? bodyAnim = _activeAnim;
        float bodyTime = CurrentTime;
        XivSkeleton? bodySrcSkel = _sourceSkel;
        if (bodyAnim is null && _activeBrioPose is null)
        {
            bodyAnim = _playingDefaultIdleIntro ? _defaultIdleIntroAnim : _defaultIdleAnim;
            bodyTime = _defaultIdleTime;
            bodySrcSkel = _defaultIdleSourceSkel ?? _targetSkel;
        }

        if (bodyAnim is not null && bodyAnim.NumFrames > 0)
        {
            SampleFrames(bodyAnim, bodyTime, loop: false, out int f0, out int f1, out float t);

            float srcHaraY = GetHaraHeight(bodySrcSkel);
            float dstHaraY = GetHaraHeight(_targetSkel);
            float heightRatio = srcHaraY > 0.05f ? dstHaraY / srcHaraY : 1f;

            foreach (var (boneName, track) in bodyAnim.Tracks)
            {
                int boneIdx = _targetSkel.FindBone(boneName);
                if (boneIdx < 0)
                    continue;

                if (track.HasRotation)
                {
                    var rot = SampleRotation(track, f0, f1, t);
                    if (bodyAnim.IsAdditive)
                    {
                        var baseRot = _skel3D.GetBonePoseRotation(boneIdx);
                        _skel3D.SetBonePoseRotation(boneIdx, (baseRot * rot).Normalized());
                    }
                    else
                    {
                        _skel3D.SetBonePoseRotation(boneIdx, rot);
                    }
                }

                // Retarget root/waist (n_hara / n_root) AND weapon/prop attachment bones (n_buki_r, n_buki_l, n_throw, j_buki_*)
                // relative to skeleton height so characters of any height stay grounded AND emote props (Bouquet, Taco, Mug, Pizza)
                // sit in their exact animated position between the character's hands!
                if (track.HasPosition && AnimatedPositionBones.Contains(boneName))
                {
                    var p0 = track.Positions[f0];
                    var p1 = track.Positions[f1];
                    var animPos = System.Numerics.Vector3.Lerp(p0, p1, t);

                    var dstRest = _targetSkel.Bones[boneIdx].LocalPos;
                    int srcIdx = bodySrcSkel?.FindBone(boneName) ?? -1;
                    var srcRest = srcIdx >= 0 ? bodySrcSkel!.Bones[srcIdx].LocalPos : dstRest;

                    var delta = (animPos - srcRest) * heightRatio;
                    var finalPos = dstRest + delta;
                    _skel3D.SetBonePosePosition(boneIdx, new Vector3(finalPos.X, finalPos.Y, finalPos.Z));
                }

                if (track.HasScale && boneName != "n_hara" && boneName != "n_root" && AnimatedPositionBones.Contains(boneName))
                {
                    var s = System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t);
                    if (float.IsFinite(s.X) && float.IsFinite(s.Y) && float.IsFinite(s.Z))
                    {
                        _skel3D.SetBonePoseScale(boneIdx, new Vector3(
                            MathF.Max(0.001f, s.X),
                            MathF.Max(0.001f, s.Y),
                            MathF.Max(0.001f, s.Z)));
                    }
                }
            }
        }

        // 1b. Natural racial hanging tail curve & gentle sway (from resident/idle.pap cbnm_id0)
        // Applied whenever no active emote/idle drives n_sippo_* bones (prevents stiff straight-back bind-pose tail!)
        if (_tailIdleAnim is not null && _tailIdleAnim.NumFrames > 0)
        {
            SampleFrames(_tailIdleAnim, _tailIdleTime, loop: true, out int tf0, out int tf1, out float tt);
            foreach (var (boneName, track) in _tailIdleAnim.Tracks)
            {
                if (bodyAnim is not null && bodyAnim.Tracks.ContainsKey(boneName))
                    continue;
                int boneIdx = _targetSkel.FindBone(boneName);
                if (boneIdx < 0)
                    continue;
                if (track.HasRotation)
                    _skel3D.SetBonePoseRotation(boneIdx, SampleRotation(track, tf0, tf1, tt));
            }
        }

        // 2. Layer active Facial Expression (manual override, timed C010 cues, or single linked clip — for BOTH Emotes AND In-Game Idle / /cpose!)
        if (_manualFacialAnim is not null)
        {
            if (_manualFacialAnim.NumFrames > 0)
            {
                float sampleTime = _manualFacialAnim.NumFrames <= 2
                    ? _manualFacialAnim.Duration
                    : MathF.Min(_facialTime, _manualFacialAnim.Duration);
                ApplyFacialLayer(_manualFacialAnim, sampleTime, weight: 1.0f);
            }
        }
        else
        {
            var (faceBodyAnim, faceBodyTime, faceTimedClips, faceFallbackClip) = GetActiveAutoFacialContext();
            if (faceBodyAnim is { FacialCues.Count: > 0 } && faceTimedClips is { Count: > 0 })
            {
                bool isLoopingBody = (_activeAnim is not null && Loop && !_isOneShot && _nextLoopAnim is null)
                                  || (_activeAnim is null && !_playingDefaultIdleIntro);
                bool anyCueApplied = ApplyTimedFacialCues(
                    faceBodyAnim.FacialCues,
                    faceTimedClips,
                    faceBodyTime,
                    faceBodyAnim.Duration,
                    isLoopingBody);
                if (!anyCueApplied && _isBlinking && _blinkAnim is not null)
                    ApplyFacialLayer(_blinkAnim, _blinkPlaybackTime, weight: 1.0f);
            }
            else if (faceFallbackClip is not null && faceFallbackClip.NumFrames > 0)
            {
                float sampleTime = faceFallbackClip.NumFrames <= 2
                    ? faceFallbackClip.Duration
                    : (faceFallbackClip.Duration > 0.001f ? faceBodyTime % faceFallbackClip.Duration : 0f);
                ApplyFacialLayer(faceFallbackClip, sampleTime, weight: 1.0f);
            }
            else if (_isBlinking && _blinkAnim is not null)
            {
                ApplyFacialLayer(_blinkAnim, _blinkPlaybackTime, weight: 1.0f);
            }
        }

        // 2a. Smooth pose-to-pose crossfade (e.g. /cpose 2 -> 3 transitions directly between poses without snapping back to Pose 1!)
        if (_blendDuration > 0f && _blendFromPos is not null && _blendFromRot is not null && _blendFromScale is not null &&
            _blendFromRot.Length == _targetSkel.Bones.Count)
        {
            float alpha = Mathf.Clamp(_blendElapsed / _blendDuration, 0f, 1f);
            float eased = alpha * alpha * (3f - 2f * alpha);
            for (int i = 0; i < _targetSkel.Bones.Count; i++)
            {
                var toPos = _skel3D.GetBonePosePosition(i);
                var toRot = _skel3D.GetBonePoseRotation(i).Normalized();
                var toScale = _skel3D.GetBonePoseScale(i);
                var fromRot = _blendFromRot[i];
                if (fromRot.Dot(toRot) < 0f) toRot = -toRot;

                _skel3D.SetBonePosePosition(i, _blendFromPos[i].Lerp(toPos, eased));
                _skel3D.SetBonePoseRotation(i, fromRot.Slerp(toRot, eased).Normalized());
                _skel3D.SetBonePoseScale(i, _blendFromScale[i].Lerp(toScale, eased));
            }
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

        // Snapshot exact pre-Look-At head reference frame & real eye midpoint so Look-At never suffers feedback drift!
        CapturePreLookAtFrame();

        // 2d. Apply GPose Camera / Mouse Look-At (smooth eyes + optional head/neck tracking in Model Space!)
        if (_hasActiveLookAt)
            ApplyLookAtLayer();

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
            _restGlobalRot = Array.Empty<Quaternion>();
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

        // Precompute rest global rotations for every bone (used to derive exact animated head facing frame for Look-At)
        _restGlobalRot = new Quaternion[n];
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            var lRot = ToGodotQuat(_targetSkel.Bones[i].LocalRot).Normalized();
            int p = _targetSkel.Bones[i].ParentIndex;
            _restGlobalRot[i] = (p >= 0 && p < n && p != i)
                ? (_restGlobalRot[p] * lRot).Normalized()
                : lRot;
        }
    }

    private void CapturePreLookAtFrame()
    {
        _hasPreLookAtFrame = false;
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0 ||
            _restGlobalRot.Length != _targetSkel.Bones.Count)
            return;

        int headIdx = _targetSkel.FindBone("j_kao");
        if (headIdx < 0)
            return;

        ComputeModelSpaceFromLocal(out var mPos, out var mRot, out _);
        _preLookAtHeadDelta = (mRot[headIdx] * _restGlobalRot[headIdx].Inverse()).Normalized();

        int eyeL = _targetSkel.FindBone("j_f_eye_l");
        int eyeR = _targetSkel.FindBone("j_f_eye_r");
        if (eyeL >= 0 && eyeR >= 0)
        {
            _preLookAtEyeOriginLocal = (mPos[eyeL] + mPos[eyeR]) * 0.5f;
        }
        else
        {
            Vector3 headUp = (_preLookAtHeadDelta * Vector3.Up).Normalized();
            Vector3 headFwd = (_preLookAtHeadDelta * Vector3.Back).Normalized();
            _preLookAtEyeOriginLocal = mPos[headIdx] + headUp * 0.06f + headFwd * 0.05f;
        }
        _hasPreLookAtFrame = true;
    }

    private bool TryResolveLiveLookAtWorldTarget(out Vector3 worldTarget)
    {
        worldTarget = Vector3.Zero;
        if (_lookAtCamera is null || !GodotObject.IsInstanceValid(_lookAtCamera) || _skel3D is null)
            return false;

        // Godot 4 Camera3D.GetCameraTransform() includes HOffset / VOffset (unlike GlobalPosition!),
        // so camOrigin is the EXACT rendered 3D lens position matching the center of the screen.
        var camTf = _lookAtCamera.GetCameraTransform();
        Vector3 camOrigin = camTf.Origin;

        if (_lookAtTarget == LookAtTarget.Camera || _lookAtViewport is null || !GodotObject.IsInstanceValid(_lookAtViewport))
        {
            worldTarget = camOrigin;
            return true;
        }

        // Mouse Cursor tracking: cast the camera ray through the live pointer position and place the
        // 3D gaze target on a virtual screen plane comfortably in front of the character's eyes.
        var vpRect = _lookAtViewport.GetVisibleRect();
        if (vpRect.Size.X < 4f || vpRect.Size.Y < 4f)
        {
            worldTarget = camOrigin;
            return true;
        }

        Vector2 mousePos;
        if (_lookAtScreenControl is not null && GodotObject.IsInstanceValid(_lookAtScreenControl))
        {
            Vector2 ctrlSize = _lookAtScreenControl.Size;
            Vector2 localMouse = _lookAtScreenControl.GetLocalMousePosition();
            mousePos = (ctrlSize.X > 1f && ctrlSize.Y > 1f)
                ? new Vector2(localMouse.X * (vpRect.Size.X / ctrlSize.X), localMouse.Y * (vpRect.Size.Y / ctrlSize.Y))
                : localMouse;
        }
        else
        {
            mousePos = _lookAtViewport.GetMousePosition();
        }
        float padX = vpRect.Size.X * 0.15f;
        float padY = vpRect.Size.Y * 0.15f;
        mousePos.X = Mathf.Clamp(mousePos.X, -padX, vpRect.Size.X + padX);
        mousePos.Y = Mathf.Clamp(mousePos.Y, -padY, vpRect.Size.Y + padY);

        Vector3 eyeWorld = _skel3D.ToGlobal(_preLookAtEyeOriginLocal);
        Vector3 camForward = -camTf.Basis.Z;
        float eyeDepth = Mathf.Max(0.45f, (eyeWorld - camOrigin).Dot(camForward));

        Vector3 rayOrigin = _lookAtCamera.ProjectRayOrigin(mousePos);
        Vector3 rayDir = _lookAtCamera.ProjectRayNormal(mousePos);
        // Place target at 62% of camera-to-eye depth so hovering over the face makes direct eye contact
        // while moving toward viewport edges produces responsive, natural eye + head tracking at any zoom.
        float planeDist = eyeDepth * 0.62f;
        worldTarget = rayOrigin + rayDir * planeDist;
        return true;
    }

    private bool UpdateLookAtSmoothing(float dt)
    {
        LookAtAngles target = default;

        if (_lookAtMode != LookAtMode.Off && _skel3D is not null && _targetSkel is not null &&
            _lookAtCamera is not null && GodotObject.IsInstanceValid(_lookAtCamera) &&
            _restGlobalRot.Length == _targetSkel.Bones.Count)
        {
            if (!_hasPreLookAtFrame)
                CapturePreLookAtFrame();

            if (_hasPreLookAtFrame)
            {
                Vector3 targetWorld;
                if (_lookAtFrozen)
                {
                    targetWorld = _frozenLookAtWorldPos;
                }
                else if (!TryResolveLiveLookAtWorldTarget(out targetWorld))
                {
                    targetWorld = _lookAtCamera.GetCameraTransform().Origin;
                }

                Vector3 targetLocal = _skel3D.ToLocal(targetWorld);
                Vector3 headFwd = (_preLookAtHeadDelta * Vector3.Back).Normalized();  // FFXIV character faces +Z
                Vector3 headUp = (_preLookAtHeadDelta * Vector3.Up).Normalized();
                Vector3 headLeft = (_preLookAtHeadDelta * Vector3.Right).Normalized(); // +X is anatomical left

                Vector3 toTarget = targetLocal - _preLookAtEyeOriginLocal;

                target = StudioLookAtMath.Compute(
                    toTarget.Dot(headLeft),
                    toTarget.Dot(headUp),
                    toTarget.Dot(headFwd),
                    _lookAtMode);
            }
        }

        float kHead = 1f - MathF.Exp(-dt * 10f);
        float kEye = 1f - MathF.Exp(-dt * 18f);

        _curNeckYaw = Mathf.Lerp(_curNeckYaw, target.NeckYawRad, kHead);
        _curNeckPitch = Mathf.Lerp(_curNeckPitch, target.NeckPitchRad, kHead);
        _curHeadYaw = Mathf.Lerp(_curHeadYaw, target.HeadYawRad, kHead);
        _curHeadPitch = Mathf.Lerp(_curHeadPitch, target.HeadPitchRad, kHead);
        _curEyeYaw = Mathf.Lerp(_curEyeYaw, target.EyeYawRad, kEye);
        _curEyePitch = Mathf.Lerp(_curEyePitch, target.EyePitchRad, kEye);

        float mag = MathF.Abs(_curNeckYaw) + MathF.Abs(_curNeckPitch)
                  + MathF.Abs(_curHeadYaw) + MathF.Abs(_curHeadPitch)
                  + MathF.Abs(_curEyeYaw) + MathF.Abs(_curEyePitch);

        bool wasActive = _hasActiveLookAt;
        _hasActiveLookAt = mag > 0.0004f;
        if (!_hasActiveLookAt)
        {
            _curNeckYaw = _curNeckPitch = _curHeadYaw = _curHeadPitch = _curEyeYaw = _curEyePitch = 0f;
            return wasActive;
        }
        return true;
    }

    private void ApplyLookAtLayer()
    {
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0 ||
            _restGlobalRot.Length != _targetSkel.Bones.Count)
            return;

        int headIdx = _targetSkel.FindBone("j_kao");
        if (headIdx < 0)
            return;

        ComputeModelSpaceFromLocal(out var mPos, out var mRot, out var mScale);
        int n = _targetSkel.Bones.Count;

        // Establish clean orthonormal head axes in Model Space from the pose BEFORE applying Look-At
        var baseDelta = (mRot[headIdx] * _restGlobalRot[headIdx].Inverse()).Normalized();
        Vector3 headUp = (baseDelta * Vector3.Up).Normalized();
        Vector3 headLeft = (baseDelta * Vector3.Right).Normalized();

        void RotateSubtree(int boneIdx, float yawRad, float pitchRad)
        {
            if (boneIdx < 0 || boneIdx >= n) return;
            if (MathF.Abs(yawRad) < 1e-4f && MathF.Abs(pitchRad) < 1e-4f) return;

            var deltaRot = (new Quaternion(headUp, yawRad) * new Quaternion(-headLeft, pitchRad)).Normalized();
            Vector3 pivot = mPos[boneIdx];
            mRot[boneIdx] = (deltaRot * mRot[boneIdx]).Normalized();

            foreach (int d in _descendants[boneIdx])
            {
                mPos[d] = pivot + deltaRot * (mPos[d] - pivot);
                mRot[d] = (deltaRot * mRot[d]).Normalized();
            }
        }

        int neckIdx = _targetSkel.FindBone("j_kubi");
        RotateSubtree(neckIdx, _curNeckYaw, _curNeckPitch);
        RotateSubtree(headIdx, _curHeadYaw, _curHeadPitch);

        // Rotate eyes in the post-head frame so eye gaze locks accurately onto the camera lens
        var postHeadDelta = (mRot[headIdx] * _restGlobalRot[headIdx].Inverse()).Normalized();
        Vector3 eyeUp = (postHeadDelta * Vector3.Up).Normalized();
        Vector3 eyeLeft = (postHeadDelta * Vector3.Right).Normalized();
        if (MathF.Abs(_curEyeYaw) > 1e-4f || MathF.Abs(_curEyePitch) > 1e-4f)
        {
            var eyeRot = (new Quaternion(eyeUp, _curEyeYaw) * new Quaternion(-eyeLeft, _curEyePitch)).Normalized();
            foreach (var eyeName in new[] { "j_f_eye_l", "j_f_eye_r" })
            {
                int eyeIdx = _targetSkel.FindBone(eyeName);
                if (eyeIdx < 0) continue;
                Vector3 pivot = mPos[eyeIdx];
                mRot[eyeIdx] = (eyeRot * mRot[eyeIdx]).Normalized();
                foreach (int d in _descendants[eyeIdx])
                {
                    mPos[d] = pivot + eyeRot * (mPos[d] - pivot);
                    mRot[d] = (eyeRot * mRot[d]).Normalized();
                }
            }
        }

        // Write updated Model-Space transforms back to Godot local bone poses so downstream manual edits & Customize+ layer cleanly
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

    /// <summary>
    /// Evaluates the settled (end-of-animation / resting loop) bone positions in character model space
    /// (un-scaled, un-lifted) so studio chairs, beds, and floor cushions are placed immediately at their
    /// exact final position and never move or slide while sit-down, lie-down, or /cpose transitions play.
    /// Returns false when a static pose (Brio or Creator Rest A-Pose) is active so callers read the live skeleton.
    /// </summary>
    public bool TryGetSettledFurnitureBonePositions(out Vector3[]? modelSpacePositions)
    {
        modelSpacePositions = null;
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0 || _activeBrioPose is not null)
            return false;

        DecodedAnimation? settledClip;
        float sampleTime;
        if (_activeAnim is not null)
        {
            settledClip = _nextLoopAnim ?? _activeAnim;
            sampleTime = _nextLoopAnim is not null ? 0f : _activeAnim.Duration;
        }
        else if (_defaultIdleAnim is not null)
        {
            // Loop frame 0 matches the exact settled final pose of the sit-down / lie-down intro!
            settledClip = _defaultIdleAnim;
            sampleTime = 0f;
        }
        else if (_defaultIdleIntroAnim is not null)
        {
            settledClip = _defaultIdleIntroAnim;
            sampleTime = _defaultIdleIntroAnim.Duration;
        }
        else
        {
            return false;
        }

        if (settledClip.NumFrames <= 0)
            return false;

        int n = _targetSkel.Bones.Count;
        if (_settledFurnitureBonePosCache is not null && _settledFurnitureBonePosCache.Length == n)
        {
            modelSpacePositions = _settledFurnitureBonePosCache;
            return true;
        }

        var lPos = new Vector3[n];
        var lRot = new Quaternion[n];
        var lScale = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var rest = _skel3D.GetBoneRest(i);
            lPos[i] = rest.Origin;
            lRot[i] = rest.Basis.Orthonormalized().GetRotationQuaternion().Normalized();
            lScale[i] = rest.Basis.Scale;
        }

        var srcSkel = _skeletonDecoder?.GetBaseSkeleton(settledClip.SourceRaceCode) ?? _targetSkel;
        float srcHaraY = GetHaraHeight(srcSkel);
        float dstHaraY = GetHaraHeight(_targetSkel);
        float heightRatio = srcHaraY > 0.05f ? dstHaraY / srcHaraY : 1f;

        SampleFrames(settledClip, sampleTime, loop: false, out int f0, out int f1, out float t);
        foreach (var (boneName, track) in settledClip.Tracks)
        {
            int boneIdx = _targetSkel.FindBone(boneName);
            if (boneIdx < 0)
                continue;

            if (track.HasRotation)
            {
                var rot = SampleRotation(track, f0, f1, t);
                lRot[boneIdx] = settledClip.IsAdditive
                    ? (lRot[boneIdx] * rot).Normalized()
                    : rot;
            }

            if (track.HasPosition && AnimatedPositionBones.Contains(boneName))
            {
                var p0 = track.Positions[f0];
                var p1 = track.Positions[f1];
                var animPos = System.Numerics.Vector3.Lerp(p0, p1, t);

                var dstRest = _targetSkel.Bones[boneIdx].LocalPos;
                int srcIdx = srcSkel?.FindBone(boneName) ?? -1;
                var srcRest = srcIdx >= 0 ? srcSkel!.Bones[srcIdx].LocalPos : dstRest;

                var delta = (animPos - srcRest) * heightRatio;
                var finalPos = dstRest + delta;
                lPos[boneIdx] = new Vector3(finalPos.X, finalPos.Y, finalPos.Z);
            }

            if (track.HasScale && boneName != "n_hara" && boneName != "n_root" && AnimatedPositionBones.Contains(boneName))
            {
                var s = System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t);
                if (float.IsFinite(s.X) && float.IsFinite(s.Y) && float.IsFinite(s.Z))
                {
                    lScale[boneIdx] = new Vector3(
                        MathF.Max(0.001f, s.X),
                        MathF.Max(0.001f, s.Y),
                        MathF.Max(0.001f, s.Z));
                }
            }
        }

        // Overlay manual bone offsets & character creator proportions (matching ApplyCurrentPose)
        foreach (var (boneName, eulerDeg) in _manualEulerDeg)
        {
            int boneIdx = _targetSkel.FindBone(boneName);
            if (boneIdx < 0) continue;
            var offsetQuat = Quaternion.FromEuler(new Vector3(
                Mathf.DegToRad(eulerDeg.X),
                Mathf.DegToRad(eulerDeg.Y),
                Mathf.DegToRad(eulerDeg.Z)));
            lRot[boneIdx] = (lRot[boneIdx] * offsetQuat).Normalized();
        }

        if ((_bustScale - Vector3.One).LengthSquared() > 0.0001f)
        {
            foreach (var bn in BustBones)
            {
                int idx = _targetSkel.FindBone(bn);
                if (idx >= 0)
                    lScale[idx] = MulComp(lScale[idx], _bustScale);
            }
        }
        if (Mathf.Abs(_tailOrEarScale - 1.0f) > 0.001f)
        {
            foreach (var bn in TailEarLengthBones)
            {
                int idx = _targetSkel.FindBone(bn);
                if (idx >= 0)
                    lPos[idx] *= _tailOrEarScale;
            }
        }

        var mPos = new Vector3[n];
        var mRot = new Quaternion[n];
        var mScale = new Vector3[n];
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            int p = _targetSkel.Bones[i].ParentIndex;
            if (p < 0 || p >= n || p == i)
            {
                mPos[i] = lPos[i];
                mRot[i] = lRot[i].Normalized();
                mScale[i] = lScale[i];
            }
            else
            {
                mPos[i] = mPos[p] + (mRot[p] * MulComp(mScale[p], lPos[i]));
                mRot[i] = (mRot[p] * lRot[i]).Normalized();
                mScale[i] = MulComp(mScale[p], lScale[i]);
            }
        }

        if (_customizePlusEnabled && _customizeBones.Count > 0)
            ApplyCustomizePlusToModelSpace(mPos, mRot, mScale);

        _settledFurnitureBonePosCache = mPos;
        modelSpacePositions = mPos;
        return true;
    }

    private void ApplyCustomizePlusLayer()
    {
        if (_skel3D is null || _targetSkel is null || _topoOrder.Length == 0)
            return;

        ComputeModelSpaceFromLocal(out var mPos, out var mRot, out var mScale);
        ApplyCustomizePlusToModelSpace(mPos, mRot, mScale);

        // 3. Push exact Model-Space transforms to Skeleton3D global pose buffer so non-propagating scales never shear/distort children!
        for (int k = 0; k < _topoOrder.Length; k++)
        {
            int i = _topoOrder[k];
            var basis = new Basis(mRot[i]) * Basis.FromScale(mScale[i]);
            _skel3D.SetBoneGlobalPose(i, new Transform3D(basis, mPos[i]));
        }
    }

    private void ApplyCustomizePlusToModelSpace(Vector3[] mPos, Quaternion[] mRot, Vector3[] mScale)
    {
        if (_targetSkel is null || _topoOrder.Length == 0)
            return;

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
    }

    private static Quaternion ToGodotQuat(System.Numerics.Quaternion q) => new(q.X, q.Y, q.Z, q.W);
    private static Vector3 MulComp(Vector3 a, Vector3 b) => new(a.X * b.X, a.Y * b.Y, a.Z * b.Z);
    private static Vector3 SafeDiv(Vector3 a, Vector3 b) => new(
        Mathf.Abs(b.X) > 1e-5f ? a.X / b.X : a.X,
        Mathf.Abs(b.Y) > 1e-5f ? a.Y / b.Y : a.Y,
        Mathf.Abs(b.Z) > 1e-5f ? a.Z / b.Z : a.Z);

    private bool ApplyTimedFacialCues(
        List<FacialCue> cues,
        Dictionary<string, DecodedAnimation> clips,
        float timeSec,
        float animDuration,
        bool isLooping)
    {
        // Collect all cues active at timeSec (FFXIV overlaps adjacent C010 cues by ~10 frames for crossfades)
        var active = new List<(FacialCue Cue, DecodedAnimation Clip, float Weight)>(4);
        float weightSum = 0f;

        foreach (var cue in cues)
        {
            if (timeSec < cue.StartTime || timeSec > cue.StartTime + cue.Duration)
                continue;
            if (!clips.TryGetValue(cue.ClipName, out var clip) || clip.NumFrames <= 0)
                continue;

            float elapsed = timeSec - cue.StartTime;
            float remain = (cue.StartTime + cue.Duration) - timeSec;
            // Smooth relaxed crossfade for pose expressions (e.g. drinking/smiling overlaps by ~0.33s in FFXIV),
            // and subtle edge feathering for motion clips that already envelope smoothly from 0 -> peak -> 0.
            float fade = clip.NumFrames <= 2
                ? MathF.Min(0.32f, cue.Duration * 0.35f)
                : MathF.Min(0.06f, cue.Duration * 0.15f);

            // On looping animations (e.g. sleeping / battle /cpose / bouquet loop), cues anchored to the
            // very start or end of the loop stay continuously held across the loop seam without blinking!
            bool holdStart = isLooping && cue.StartTime <= 0.05f;
            bool holdEnd = isLooping && animDuration > 0.05f && (cue.StartTime + cue.Duration) >= animDuration - 0.08f;

            float w = 1.0f;
            if (fade > 0.005f)
            {
                if (!holdStart && elapsed < fade) w = MathF.Min(w, elapsed / fade);
                if (!holdEnd && remain < fade) w = MathF.Min(w, remain / fade);
            }
            // Smoothstep easing for natural facial transitions
            w = w * w * (3f - 2f * w);
            if (w <= 0.001f)
                continue;

            active.Add((cue, clip, w));
            weightSum += w;
        }

        if (active.Count == 0)
            return false;

        // Normalize overlapping weights only if sum exceeds 1.0 so crossfades never double-exaggerate the face
        float norm = weightSum > 1.0f ? (1.0f / weightSum) : 1.0f;
        foreach (var (cue, clip, rawW) in active)
        {
            float w = rawW * norm;
            float elapsed = MathF.Max(0f, timeSec - cue.StartTime);
            float sampleTime;
            if (clip.NumFrames <= 2)
            {
                sampleTime = clip.Duration;
            }
            else if (cue.IsMotionClip)
            {
                // Play motion clips at natural 1.0x speed (never compressed/accelerated!)
                sampleTime = Math.Clamp(elapsed, 0f, clip.Duration);
            }
            else
            {
                sampleTime = clip.Duration > 0.001f ? elapsed % clip.Duration : 0f;
            }
            ApplyFacialLayer(clip, sampleTime, w);
        }

        return true;
    }

    private void ApplyFacialLayer(DecodedAnimation facial, float timeSec, float weight = 1.0f)
    {
        if (_skel3D is null || _targetSkel is null || weight <= 0.001f)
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
                    ? ToGodotVec3(System.Numerics.Vector3.Lerp(track.Positions[f0], track.Positions[f1], t)) * weight
                    : Vector3.Zero;
                var rawAddRot = track.HasRotation
                    ? SampleRotation(track, f0, f1, t)
                    : Quaternion.Identity;
                var addRot = weight < 0.999f
                    ? Quaternion.Identity.Slerp(rawAddRot.W < 0f ? -rawAddRot : rawAddRot, weight).Normalized()
                    : rawAddRot;
                var rawAddScale = track.HasScale
                    ? ToGodotVec3(System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t))
                    : Vector3.One;
                var addScale = weight < 0.999f
                    ? Vector3.One.Lerp(rawAddScale, weight)
                    : rawAddScale;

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
                {
                    var p = ToGodotVec3(System.Numerics.Vector3.Lerp(track.Positions[f0], track.Positions[f1], t));
                    _skel3D.SetBonePosePosition(boneIdx, weight < 0.999f ? _skel3D.GetBonePosePosition(boneIdx).Lerp(p, weight) : p);
                }
                if (track.HasRotation)
                {
                    var r = SampleRotation(track, f0, f1, t);
                    _skel3D.SetBonePoseRotation(boneIdx, weight < 0.999f ? _skel3D.GetBonePoseRotation(boneIdx).Slerp(r, weight).Normalized() : r);
                }
                if (track.HasScale)
                {
                    var s = ToGodotVec3(System.Numerics.Vector3.Lerp(track.Scales[f0], track.Scales[f1], t));
                    _skel3D.SetBonePoseScale(boneIdx, weight < 0.999f ? _skel3D.GetBonePoseScale(boneIdx).Lerp(s, weight) : s);
                }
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
