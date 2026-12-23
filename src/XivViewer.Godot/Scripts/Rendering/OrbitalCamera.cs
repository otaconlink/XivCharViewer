using Godot;

namespace XivViewer.Godot.Rendering;

public partial class OrbitalCamera : Camera3D
{
    public Vector3 Target { get; set; } = new(0f, 0.90f, 0f);
    public float Distance { get; set; } = 2.6f;
    public float Yaw { get; set; } = 0f;
    public float Pitch { get; set; } = -0.07f;

    /// <summary>
    /// Normalized horizontal framing bias (e.g. +0.13 shifts character slightly left of center
    /// so the right-side floating inspector panel never overlaps the character).
    /// </summary>
    public float FramingBiasX { get; set; } = 0.13f;

    private float _currentBiasX = 0.13f;
    private float _characterHeight = 1.65f;
    private float _faceCenterY = 1.48f;
    private bool _orbiting;
    private bool _panning;

    public override void _Ready()
    {
        _currentBiasX = FramingBiasX;
        UpdateTransform();
    }

    public override void _Process(double delta)
    {
        if (Mathf.Abs(_currentBiasX - FramingBiasX) > 0.0005f)
        {
            _currentBiasX = Mathf.Lerp(_currentBiasX, FramingBiasX, Mathf.Clamp((float)delta * 10f, 0f, 1f));
            UpdateHOffset();
        }
    }

    public void SetCharacterBounds(float totalHeight, float faceCenterY, bool autoReframe = false)
    {
        _characterHeight = Mathf.Clamp(totalHeight, 0.75f, 2.6f);
        _faceCenterY = Mathf.Clamp(faceCenterY, 0.55f, 2.4f);

        if (autoReframe)
            FocusFullBody(keepAngles: true);
    }

    public void FocusFullBody(bool keepAngles = false)
    {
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
        Target = new Vector3(0f, _faceCenterY, 0f);
        Distance = Mathf.Clamp(_characterHeight * 0.42f, 0.52f, 0.90f);
        Yaw = 0.06f;
        Pitch = -0.02f;
        UpdateTransform();
    }

    public void HandleViewportInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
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
        UpdateHOffset();
    }

    private void UpdateHOffset()
    {
        // Scale HOffset proportionally to camera distance so the character stays nicely framed at any zoom
        HOffset = _currentBiasX * Distance * Mathf.Tan(Mathf.DegToRad(Fov * 0.5f)) * 2.2f;
    }
}
