using Godot;

namespace XivViewer.Godot.Rendering;

/// <summary>
/// Orbital 3D studio camera supporting Mouse, Multi-Touch (1-finger orbit, 2-finger pinch zoom &amp; pan, double-tap focus),
/// OS touchpad gestures, and dedicated Xbox Series analog controls (Right Stick orbit, Left Stick pan/move, LT/RT zoom).
/// </summary>
public partial class OrbitalCamera : Camera3D
{
    public event Action? DoubleTapRequested;

    public Vector3 Target { get; set; } = new(0f, 0.90f, 0f);
    public float Distance { get; set; } = 2.6f;
    public float Yaw { get; set; } = 0f;
    public float Pitch { get; set; } = -0.07f;
    public float RollDegrees { get; set; } = 0f;

    // GPose Depth of Field (Bokeh) controls backed by Godot CameraAttributesPractical
    private CameraAttributesPractical? _dofAttributes;
    private bool _dofEnabled;
    private bool _dofAutoFocus = true;
    private float _dofManualDistance = 2.6f;
    private float _dofTransition = 1.6f;
    private float _dofBlurAmount = 0.12f;

    /// <summary>
    /// Normalized horizontal framing bias (e.g. +0.13 shifts character slightly left of center
    /// so the right-side floating inspector panel never overlaps the character).
    /// </summary>
    public float FramingBiasX { get; set; } = 0.13f;

    /// <summary>
    /// Allows Left Stick to smoothly pan the 3D camera / character framing.
    /// Defaults to true because D-Pad handles UI navigation while analog sticks stay dedicated to camera &amp; character movement.
    /// </summary>
    public bool AllowLeftStickPan { get; set; } = true;

    /// <summary>
    /// Disabled temporarily while modal overlays (like PhotoCropDialog) are active.
    /// </summary>
    public bool EnableGamepadCamera { get; set; } = true;

    public bool IsFaceFocused { get; private set; }

    private float _currentBiasX = 0.13f;
    private float _characterHeight = 1.65f;
    private float _faceCenterY = 1.48f;
    private bool _orbiting;
    private bool _panning;

    // Multi-touch state
    private readonly Dictionary<int, Vector2> _activeTouches = new();
    private float _prevPinchDist;
    private Vector2 _prevPinchMid;
    private ulong _lastTapTimeMs;
    private Vector2 _lastTapPos;
    private Vector2 _touchDownPos;
    private bool _touchMovedSignificantly;

    private const float StickDeadzone = 0.18f;
    private const float TriggerDeadzone = 0.08f;

    public override void _Ready()
    {
        _currentBiasX = FramingBiasX;
        UpdateTransform();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        bool dirty = false;

        if (Mathf.Abs(_currentBiasX - FramingBiasX) > 0.0005f)
        {
            _currentBiasX = Mathf.Lerp(_currentBiasX, FramingBiasX, Mathf.Clamp(dt * 10f, 0f, 1f));
            UpdateHOffset();
        }

        // Xbox / Gamepad continuous camera & character framing controls (polls all connected pads!)
        if (EnableGamepadCamera)
        {
            var pads = Input.GetConnectedJoypads();
            foreach (int dev in pads)
            {
                float rx = ApplyDeadzone(Input.GetJoyAxis(dev, JoyAxis.RightX), StickDeadzone);
                float ry = ApplyDeadzone(Input.GetJoyAxis(dev, JoyAxis.RightY), StickDeadzone);
                if (Mathf.Abs(rx) > 0.001f || Mathf.Abs(ry) > 0.001f)
                {
                    Yaw -= rx * 2.4f * dt;
                    Pitch = Mathf.Clamp(Pitch - ry * 2.0f * dt, -1.35f, 1.35f);
                    dirty = true;
                }

                // LT zooms out, RT zooms in
                float lt = ApplyTriggerDeadzone(Input.GetJoyAxis(dev, JoyAxis.TriggerLeft));
                float rt = ApplyTriggerDeadzone(Input.GetJoyAxis(dev, JoyAxis.TriggerRight));
                float zoomAxis = lt - rt;
                if (Mathf.Abs(zoomAxis) > 0.001f)
                {
                    float factor = 1f + zoomAxis * 1.45f * dt;
                    Distance = Mathf.Clamp(Distance * factor, 0.30f, 8.0f);
                    dirty = true;
                }

                // Dedicated Left Stick pan (moves camera framing smoothly even while browsing UI with D-Pad!)
                if (AllowLeftStickPan)
                {
                    float lx = ApplyDeadzone(Input.GetJoyAxis(dev, JoyAxis.LeftX), StickDeadzone);
                    float ly = ApplyDeadzone(Input.GetJoyAxis(dev, JoyAxis.LeftY), StickDeadzone);
                    if (Mathf.Abs(lx) > 0.001f || Mathf.Abs(ly) > 0.001f)
                    {
                        float panSpeed = Distance * 0.85f * dt;
                        var right = GlobalTransform.Basis.X;
                        var up = GlobalTransform.Basis.Y;
                        Target += right * (lx * panSpeed);
                        Target -= up * (ly * panSpeed);
                        dirty = true;
                    }
                }
            }
        }

        if (dirty)
            UpdateTransform();
    }

    public void SetCharacterBounds(float totalHeight, float faceCenterY, bool autoReframe = false)
    {
        _characterHeight = Mathf.Clamp(totalHeight, 0.75f, 2.6f);
        _faceCenterY = Mathf.Clamp(faceCenterY, 0.55f, 2.4f);

        if (autoReframe)
            FocusFullBody(keepAngles: true);
    }

    public void SetFieldOfView(float fovDegrees)
    {
        Fov = Mathf.Clamp(fovDegrees, 15f, 70f);
        UpdateHOffset();
    }

    public void SetRollDegrees(float rollDegrees)
    {
        RollDegrees = Mathf.Clamp(rollDegrees, -45f, 45f);
        UpdateTransform();
    }

    public void ApplyDofSettings(bool enabled, bool autoFocus, float manualDistance, float transition, float blurAmount)
    {
        _dofEnabled = enabled;
        _dofAutoFocus = autoFocus;
        _dofManualDistance = Mathf.Clamp(manualDistance, 0.35f, 10.0f);
        _dofTransition = Mathf.Clamp(transition, 0.25f, 6.0f);
        _dofBlurAmount = Mathf.Clamp(blurAmount, 0.01f, 0.45f);

        if (!_dofEnabled)
        {
            if (_dofAttributes is not null)
                _dofAttributes.DofBlurFarEnabled = false;
            Attributes = null;
            return;
        }

        _dofAttributes ??= new CameraAttributesPractical();
        _dofAttributes.DofBlurFarEnabled = true;
        _dofAttributes.DofBlurNearEnabled = false;
        _dofAttributes.DofBlurAmount = _dofBlurAmount;
        _dofAttributes.DofBlurFarTransition = _dofTransition;
        UpdateDofFocusDistance();
        Attributes = _dofAttributes;
    }

    public readonly record struct CameraSnapshot(
        Vector3 Target, float Distance, float Yaw, float Pitch, float RollDegrees, float Fov,
        float FramingBiasX, float CurrentBiasX, bool IsFaceFocused,
        bool DofEnabled, bool DofAutoFocus, float DofManualDistance, float DofTransition, float DofBlurAmount);

    public CameraSnapshot CaptureSnapshot() => new(
        Target, Distance, Yaw, Pitch, RollDegrees, Fov,
        FramingBiasX, _currentBiasX, IsFaceFocused,
        _dofEnabled, _dofAutoFocus, _dofManualDistance, _dofTransition, _dofBlurAmount);

    public void RestoreSnapshot(CameraSnapshot snap)
    {
        Target = snap.Target;
        Distance = snap.Distance;
        Yaw = snap.Yaw;
        Pitch = snap.Pitch;
        RollDegrees = snap.RollDegrees;
        Fov = snap.Fov;
        FramingBiasX = snap.FramingBiasX;
        _currentBiasX = snap.CurrentBiasX;
        IsFaceFocused = snap.IsFaceFocused;
        ApplyDofSettings(snap.DofEnabled, snap.DofAutoFocus, snap.DofManualDistance, snap.DofTransition, snap.DofBlurAmount);
        UpdateTransform();
    }

    public void SetTurnaroundView(float yawRad, bool faceCloseUp)
    {
        FramingBiasX = 0f;
        _currentBiasX = 0f;
        RollDegrees = 0f;
        Fov = faceCloseUp ? 26f : 30f;
        ApplyDofSettings(false, true, Distance, 1.6f, 0.12f);

        if (faceCloseUp)
        {
            Target = new Vector3(0f, _faceCenterY, 0f);
            Distance = Mathf.Clamp(_characterHeight * 0.44f, 0.56f, 0.96f);
            Yaw = yawRad;
            Pitch = -0.01f;
        }
        else
        {
            Target = new Vector3(0f, _characterHeight * 0.50f, 0f);
            Distance = _characterHeight * 1.92f;
            Yaw = yawRad;
            Pitch = -0.02f;
        }
        UpdateTransform();
    }

    public void SetImmediateYawAndCenter(float yawRad, bool centerFraming)
    {
        Yaw = yawRad;
        if (centerFraming)
        {
            FramingBiasX = 0f;
            _currentBiasX = 0f;
        }
        UpdateTransform();
    }

    public void ResetCameraOptics()
    {
        Fov = 36f;
        RollDegrees = 0f;
        ApplyDofSettings(false, true, Distance, 1.6f, 0.12f);
        UpdateTransform();
    }

    private void UpdateDofFocusDistance()
    {
        if (!_dofEnabled || _dofAttributes is null)
            return;

        // When AutoFocus is active, keep the character sharp and begin blurring right behind them!
        float focusDist = _dofAutoFocus
            ? Mathf.Max(0.40f, Distance + 0.45f)
            : _dofManualDistance;
        _dofAttributes.DofBlurFarDistance = focusDist;
    }

    public void FocusFullBody(bool keepAngles = false)
    {
        IsFaceFocused = false;
        Target = new Vector3(0f, _characterHeight * 0.50f, 0f);
        Distance = _characterHeight * 1.58f;
        if (!keepAngles)
        {
            Yaw = 0.14f; // Subtle hero 3/4 portrait angle
            Pitch = -0.06f;
        }
        UpdateTransform();
    }

    public void FocusFace()
    {
        IsFaceFocused = true;
        Target = new Vector3(0f, _faceCenterY, 0f);
        Distance = Mathf.Clamp(_characterHeight * 0.42f, 0.52f, 0.90f);
        Yaw = 0.06f;
        Pitch = -0.02f;
        UpdateTransform();
    }

    public void ToggleBodyFaceFocus()
    {
        if (IsFaceFocused)
            FocusFullBody();
        else
            FocusFace();
    }

    public void HandleViewportInput(InputEvent @event)
    {
        // === 1. MULTI-TOUCH (1-finger orbit, 2-finger pinch zoom & pan, double-tap Body/Face) ===
        if (@event is InputEventScreenTouch st)
        {
            if (st.Pressed)
            {
                _activeTouches[st.Index] = st.Position;
                if (_activeTouches.Count == 1)
                {
                    _touchDownPos = st.Position;
                    _touchMovedSignificantly = false;
                }
                else if (_activeTouches.Count == 2)
                {
                    _touchMovedSignificantly = true;
                    CaptureTwoFingerBaseline();
                }
            }
            else
            {
                // Detect clean single-finger double-tap to toggle Body <-> Face focus
                if (_activeTouches.Count == 1 && !_touchMovedSignificantly)
                {
                    ulong now = Time.GetTicksMsec();
                    if (now - _lastTapTimeMs <= 340 && st.Position.DistanceTo(_lastTapPos) <= 40f)
                    {
                        _lastTapTimeMs = 0;
                        ToggleBodyFaceFocus();
                        DoubleTapRequested?.Invoke();
                    }
                    else
                    {
                        _lastTapTimeMs = now;
                        _lastTapPos = st.Position;
                    }
                }

                _activeTouches.Remove(st.Index);
                if (_activeTouches.Count == 2)
                    CaptureTwoFingerBaseline();
                if (_activeTouches.Count == 0)
                {
                    _orbiting = false;
                    _panning = false;
                }
            }
            return;
        }

        if (@event is InputEventScreenDrag sd)
        {
            _activeTouches[sd.Index] = sd.Position;

            if (_activeTouches.Count == 1)
            {
                if (sd.Position.DistanceTo(_touchDownPos) > 10f)
                    _touchMovedSignificantly = true;

                Yaw -= sd.Relative.X * 0.0085f;
                Pitch = Mathf.Clamp(Pitch - sd.Relative.Y * 0.0085f, -1.35f, 1.35f);
                UpdateTransform();
            }
            else if (_activeTouches.Count >= 2)
            {
                GetFirstTwoTouches(out var p0, out var p1);
                float curDist = p0.DistanceTo(p1);
                Vector2 curMid = (p0 + p1) * 0.5f;

                if (_prevPinchDist > 8f && curDist > 8f)
                {
                    float ratio = _prevPinchDist / curDist;
                    Distance = Mathf.Clamp(Distance * ratio, 0.30f, 8.0f);
                }

                Vector2 midDelta = curMid - _prevPinchMid;
                float panSpeed = Distance * 0.0018f;
                var right = GlobalTransform.Basis.X;
                var up = GlobalTransform.Basis.Y;
                Target -= right * (midDelta.X * panSpeed);
                Target += up * (midDelta.Y * panSpeed);

                _prevPinchDist = curDist;
                _prevPinchMid = curMid;
                UpdateTransform();
            }
            return;
        }

        // === 2. OS TOUCHPAD / TOUCHSCREEN PINCH & PAN GESTURES ===
        if (@event is InputEventMagnifyGesture mag && mag.Factor > 0.01f)
        {
            Distance = Mathf.Clamp(Distance / mag.Factor, 0.30f, 8.0f);
            UpdateTransform();
            return;
        }

        if (@event is InputEventPanGesture pan)
        {
            float panSpeed = Distance * 0.012f;
            var right = GlobalTransform.Basis.X;
            var up = GlobalTransform.Basis.Y;
            Target -= right * (pan.Delta.X * panSpeed);
            Target += up * (pan.Delta.Y * panSpeed);
            UpdateTransform();
            return;
        }

        // === 3. MOUSE (ignore Godot's emulated mouse-from-touch Device == -1 to prevent double-handling) ===
        if (@event is InputEventMouseButton mb)
        {
            if (mb.Device == -1 || _activeTouches.Count > 0)
                return;

            if (mb.ButtonIndex == MouseButton.Left)
                _orbiting = mb.Pressed;
            else if (mb.ButtonIndex == MouseButton.Right || mb.ButtonIndex == MouseButton.Middle)
                _panning = mb.Pressed;
            else if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                Distance = Mathf.Clamp(Distance * 0.9f, 0.30f, 8.0f);
                UpdateTransform();
            }
            else if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                Distance = Mathf.Clamp(Distance * 1.12f, 0.30f, 8.0f);
                UpdateTransform();
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (mm.Device == -1 || _activeTouches.Count > 0)
                return;

            if (_orbiting)
            {
                Yaw -= mm.Relative.X * 0.008f;
                Pitch = Mathf.Clamp(Pitch - mm.Relative.Y * 0.008f, -1.35f, 1.35f);
                UpdateTransform();
            }
            else if (_panning)
            {
                float panSpeed = Distance * 0.0018f;
                var right = GlobalTransform.Basis.X;
                var up = GlobalTransform.Basis.Y;
                Target -= right * (mm.Relative.X * panSpeed);
                Target += up * (mm.Relative.Y * panSpeed);
                UpdateTransform();
            }
        }
    }

    private void CaptureTwoFingerBaseline()
    {
        GetFirstTwoTouches(out var p0, out var p1);
        _prevPinchDist = p0.DistanceTo(p1);
        _prevPinchMid = (p0 + p1) * 0.5f;
    }

    private void GetFirstTwoTouches(out Vector2 p0, out Vector2 p1)
    {
        using var it = _activeTouches.Values.GetEnumerator();
        p0 = it.MoveNext() ? it.Current : Vector2.Zero;
        p1 = it.MoveNext() ? it.Current : p0;
    }

    private static float ApplyDeadzone(float value, float deadzone)
    {
        float abs = Mathf.Abs(value);
        if (abs <= deadzone)
            return 0f;
        float scaled = (abs - deadzone) / (1f - deadzone);
        return Mathf.Sign(value) * scaled * scaled;
    }

    private static float ApplyTriggerDeadzone(float value)
    {
        if (value <= TriggerDeadzone)
            return 0f;
        return (value - TriggerDeadzone) / (1f - TriggerDeadzone);
    }

    private void UpdateTransform()
    {
        float cosPitch = Mathf.Cos(Pitch);
        var offset = new Vector3(
            Mathf.Sin(Yaw) * cosPitch,
            -Mathf.Sin(Pitch),
            Mathf.Cos(Yaw) * cosPitch
        ) * Distance;

        Position = Target + offset;
        LookAt(Target, Vector3.Up);
        if (Mathf.Abs(RollDegrees) > 0.01f)
            RotateObjectLocal(Vector3.Back, Mathf.DegToRad(RollDegrees));
        UpdateHOffset();
        UpdateDofFocusDistance();
    }

    private void UpdateHOffset()
    {
        // Scale HOffset proportionally to camera distance so the character stays nicely framed at any zoom
        HOffset = _currentBiasX * Distance * Mathf.Tan(Mathf.DegToRad(Fov * 0.5f)) * 2.2f;
    }
}
