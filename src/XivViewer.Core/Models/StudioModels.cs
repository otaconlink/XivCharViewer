namespace XivViewer.Core.Models;

public enum LookAtMode
{
    Off = 0,
    EyesOnly = 1,
    EyesAndHead = 2
}

public enum LookAtTarget
{
    Camera = 0,
    MouseCursor = 1
}

public enum BackdropFitMode
{
    Cover = 0,
    Contain = 1
}

public enum StudioLightType
{
    Omni = 0,
    Directional = 1
}

public readonly record struct LookAtAngles(
    float NeckYawRad,
    float NeckPitchRad,
    float HeadYawRad,
    float HeadPitchRad,
    float EyeYawRad,
    float EyePitchRad,
    float VisibilityWeight);

/// <summary>
/// Pure mathematical solver for GPose-style Look-At tracking (eyes, head, and neck)
/// with realistic anatomical angular limits and smooth rear-camera attenuation.
/// </summary>
public static class StudioLookAtMath
{
    private const float Deg2Rad = MathF.PI / 180f;

    public static LookAtAngles Compute(float localX, float localY, float localZ, LookAtMode mode)
    {
        if (mode == LookAtMode.Off)
            return default;

        float lenSq = localX * localX + localY * localY + localZ * localZ;
        if (lenSq < 1e-6f)
            return default;

        float invLen = 1f / MathF.Sqrt(lenSq);
        float nx = localX * invLen;
        float ny = localY * invLen;
        float nz = localZ * invLen;

        // Smoothly attenuate when camera moves behind the character's head (~95°..135° from forward)
        // so the head never violently snaps backward when orbiting behind the character.
        float horizLen = MathF.Sqrt(nx * nx + nz * nz);
        float rawYaw = MathF.Atan2(nx, nz);
        float rawPitch = MathF.Atan2(ny, MathF.Max(1e-4f, horizLen));

        float absYaw = MathF.Abs(rawYaw);
        float fadeStart = 95f * Deg2Rad;
        float fadeEnd = 135f * Deg2Rad;
        float weight = 1f;
        if (absYaw > fadeStart)
        {
            float t = Math.Clamp((absYaw - fadeStart) / (fadeEnd - fadeStart), 0f, 1f);
            weight = 1f - (t * t * (3f - 2f * t));
        }

        if (weight <= 0.001f)
            return default;

        if (mode == LookAtMode.EyesOnly)
        {
            float eyeYaw = Math.Clamp(rawYaw, -26f * Deg2Rad, 26f * Deg2Rad) * weight;
            float eyePitch = Math.Clamp(rawPitch, -16f * Deg2Rad, 16f * Deg2Rad) * weight;
            return new LookAtAngles(0f, 0f, 0f, 0f, eyeYaw, eyePitch, weight);
        }

        // Eyes + Head (GPose-authentic natural weight split: neck 22%, head 50%, eyes pick up remainder)
        float neckYaw = Math.Clamp(rawYaw * 0.22f, -14f * Deg2Rad, 14f * Deg2Rad) * weight;
        float neckPitch = Math.Clamp(rawPitch * 0.20f, -10f * Deg2Rad, 10f * Deg2Rad) * weight;

        float headYaw = Math.Clamp(rawYaw * 0.50f, -38f * Deg2Rad, 38f * Deg2Rad) * weight;
        float headPitch = Math.Clamp(rawPitch * 0.48f, -22f * Deg2Rad, 22f * Deg2Rad) * weight;

        float remYaw = (rawYaw * weight) - neckYaw - headYaw;
        float remPitch = (rawPitch * weight) - neckPitch - headPitch;

        float finalEyeYaw = Math.Clamp(remYaw, -24f * Deg2Rad, 24f * Deg2Rad);
        float finalEyePitch = Math.Clamp(remPitch, -15f * Deg2Rad, 15f * Deg2Rad);

        return new LookAtAngles(neckYaw, neckPitch, headYaw, headPitch, finalEyeYaw, finalEyePitch, weight);
    }
}

/// <summary>
/// Coordinate conversions and color parsing for GPose orbital light placement.
/// Convention: Azimuth 0° = character front (+Z), +90° = right (+X), -90° = left (-X), ±180° = back (-Z).
/// </summary>
public static class StudioLightMath
{
    private const float Deg2Rad = MathF.PI / 180f;
    private const float Rad2Deg = 180f / MathF.PI;

    public static (float X, float Y, float Z) OrbitalToCartesian(float azimuthDeg, float height, float distance)
    {
        float rad = azimuthDeg * Deg2Rad;
        float d = Math.Clamp(distance, 0.25f, 10f);
        float h = Math.Clamp(height, 0.05f, 5f);
        return (MathF.Sin(rad) * d, h, MathF.Cos(rad) * d);
    }

    public static (float AzimuthDeg, float Height, float Distance) CartesianToOrbital(float x, float y, float z)
    {
        float horiz = MathF.Sqrt(x * x + z * z);
        float az = horiz > 1e-4f ? MathF.Atan2(x, z) * Rad2Deg : 0f;
        float height = Math.Clamp(y, 0.1f, 2.8f);
        float dist = Math.Clamp(horiz, 0.5f, 4.5f);
        return (az, height, dist);
    }

    public static (float R, float G, float B) ParseHexRgb(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return (1f, 1f, 1f);

        ReadOnlySpan<char> span = hex.AsSpan().Trim();
        if (span.Length > 0 && span[0] == '#')
            span = span[1..];

        if (span.Length >= 6 &&
            byte.TryParse(span[0..2], System.Globalization.NumberStyles.HexNumber, null, out byte r) &&
            byte.TryParse(span[2..4], System.Globalization.NumberStyles.HexNumber, null, out byte g) &&
            byte.TryParse(span[4..6], System.Globalization.NumberStyles.HexNumber, null, out byte b))
        {
            return (r / 255f, g / 255f, b / 255f);
        }

        return (1f, 1f, 1f);
    }

    public static string ToHexRgb(float r, float g, float b)
    {
        int ri = Math.Clamp((int)MathF.Round(r * 255f), 0, 255);
        int gi = Math.Clamp((int)MathF.Round(g * 255f), 0, 255);
        int bi = Math.Clamp((int)MathF.Round(b * 255f), 0, 255);
        return $"#{ri:X2}{gi:X2}{bi:X2}";
    }
}

public sealed class StudioCameraSettings
{
    public float Fov { get; set; } = 36f;
    public float RollDegrees { get; set; } = 0f;
    public bool DofEnabled { get; set; }
    public bool DofAutoFocus { get; set; } = true;
    public float DofFocusDistance { get; set; } = 2.6f;
    public float DofTransition { get; set; } = 1.6f;
    public float DofBlurAmount { get; set; } = 0.12f;

    public void CopyFrom(StudioCameraSettings other)
    {
        Fov = Math.Clamp(other.Fov, 15f, 70f);
        RollDegrees = Math.Clamp(other.RollDegrees, -45f, 45f);
        DofEnabled = other.DofEnabled;
        DofAutoFocus = other.DofAutoFocus;
        DofFocusDistance = Math.Clamp(other.DofFocusDistance, 0.4f, 8.0f);
        DofTransition = Math.Clamp(other.DofTransition, 0.3f, 5.0f);
        DofBlurAmount = Math.Clamp(other.DofBlurAmount, 0.02f, 0.35f);
    }
}

public sealed class StudioBackdropSettings
{
    public string? ImagePath { get; set; }
    public BackdropFitMode FitMode { get; set; } = BackdropFitMode.Cover;
    public float BlurAmount { get; set; } = 0f;
    public float Brightness { get; set; } = 1.0f;
    public bool ShowFloorWithImage { get; set; } = false;

    public void CopyFrom(StudioBackdropSettings other)
    {
        ImagePath = other.ImagePath;
        FitMode = other.FitMode;
        BlurAmount = Math.Clamp(other.BlurAmount, 0f, 1f);
        Brightness = Math.Clamp(other.Brightness, 0.2f, 1.5f);
        ShowFloorWithImage = other.ShowFloorWithImage;
    }
}

public sealed class StudioLightSlot
{
    public bool Enabled { get; set; } = true;
    public StudioLightType Type { get; set; } = StudioLightType.Omni;
    public string ColorHex { get; set; } = "#FFF8F0";
    public float Intensity { get; set; } = 1.15f;
    public float Range { get; set; } = 5.5f;
    public float AzimuthDegrees { get; set; } = 32f;
    public float Height { get; set; } = 1.85f;
    public float Distance { get; set; } = 2.0f;
    public bool CastShadows { get; set; } = true;

    public StudioLightSlot Clone() => new()
    {
        Enabled = Enabled,
        Type = Type,
        ColorHex = ColorHex,
        Intensity = Intensity,
        Range = Range,
        AzimuthDegrees = AzimuthDegrees,
        Height = Height,
        Distance = Distance,
        CastShadows = CastShadows
    };

    public void Normalize()
    {
        var (r, g, b) = StudioLightMath.ParseHexRgb(ColorHex);
        ColorHex = StudioLightMath.ToHexRgb(r, g, b);
        Intensity = Math.Clamp(Intensity, 0f, 4.0f);
        Range = Math.Clamp(Range, 1.0f, 10.0f);
        AzimuthDegrees = Math.Clamp(AzimuthDegrees, -180f, 180f);
        Height = Math.Clamp(Height, 0.1f, 2.8f);
        Distance = Math.Clamp(Distance, 0.5f, 4.5f);
    }
}

public sealed class StudioLightingSettings
{
    public bool UseCustomLights { get; set; } = false;
    public float AmbientMultiplier { get; set; } = 0.85f;
    public bool ShowLightMarkers { get; set; } = false;
    public string PresetId { get; set; } = "auto";
    public StudioLightSlot[] Lights { get; set; } = CreateDefaultSlots();

    public static StudioLightSlot[] CreateDefaultSlots() =>
    [
        new StudioLightSlot
        {
            Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FFF7EE",
            Intensity = 1.30f, Range = 6.0f, AzimuthDegrees = 32f, Height = 1.90f, Distance = 2.0f, CastShadows = true
        },
        new StudioLightSlot
        {
            Enabled = true, Type = StudioLightType.Omni, ColorHex = "#D2E4FF",
            Intensity = 0.55f, Range = 6.0f, AzimuthDegrees = -48f, Height = 1.35f, Distance = 2.3f, CastShadows = false
        },
        new StudioLightSlot
        {
            Enabled = true, Type = StudioLightType.Omni, ColorHex = "#EEF5FF",
            Intensity = 0.90f, Range = 5.5f, AzimuthDegrees = 148f, Height = 1.95f, Distance = 1.9f, CastShadows = false
        }
    ];

    public void EnsureValid()
    {
        var defaults = CreateDefaultSlots();
        if (Lights is null || Lights.Length != 3)
        {
            var fixedArr = new StudioLightSlot[3];
            for (int i = 0; i < 3; i++)
                fixedArr[i] = (Lights is not null && i < Lights.Length && Lights[i] is not null)
                    ? Lights[i]
                    : defaults[i];
            Lights = fixedArr;
        }
        for (int i = 0; i < 3; i++)
        {
            Lights[i] ??= defaults[i];
            Lights[i].Normalize();
        }
        AmbientMultiplier = Math.Clamp(AmbientMultiplier, 0f, 2.0f);
    }

    public void CopyFrom(StudioLightingSettings other)
    {
        other.EnsureValid();
        UseCustomLights = other.UseCustomLights;
        AmbientMultiplier = other.AmbientMultiplier;
        ShowLightMarkers = other.ShowLightMarkers;
        PresetId = other.PresetId;
        Lights = [other.Lights[0].Clone(), other.Lights[1].Clone(), other.Lights[2].Clone()];
    }
}

public static class StudioLightingPresets
{
    public static readonly string[] PresetIds =
    [
        "auto",
        "soft_portrait",
        "dramatic",
        "rim_neon",
        "golden_sunset",
        "cool_moonlight"
    ];

    public static void ApplyPreset(StudioLightingSettings target, string presetId)
    {
        target.EnsureValid();
        target.PresetId = presetId;

        switch (presetId)
        {
            case "auto":
                target.UseCustomLights = false;
                target.AmbientMultiplier = 1.0f;
                break;

            case "soft_portrait":
                target.UseCustomLights = true;
                target.AmbientMultiplier = 0.95f;
                target.Lights =
                [
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FFF6EC", Intensity = 1.25f, Range = 6.5f, AzimuthDegrees = 28f, Height = 1.85f, Distance = 2.0f, CastShadows = true },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#DCE9FF", Intensity = 0.65f, Range = 6.5f, AzimuthDegrees = -45f, Height = 1.40f, Distance = 2.2f, CastShadows = false },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FFF0F6", Intensity = 0.75f, Range = 5.5f, AzimuthDegrees = 152f, Height = 1.95f, Distance = 1.85f, CastShadows = false }
                ];
                break;

            case "dramatic":
                target.UseCustomLights = true;
                target.AmbientMultiplier = 0.25f;
                target.Lights =
                [
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FFE4C4", Intensity = 2.10f, Range = 5.5f, AzimuthDegrees = 58f, Height = 2.15f, Distance = 1.85f, CastShadows = true },
                    new() { Enabled = false, Type = StudioLightType.Omni, ColorHex = "#90B4E8", Intensity = 0.25f, Range = 5.0f, AzimuthDegrees = -65f, Height = 1.15f, Distance = 2.5f, CastShadows = false },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#C2DCFF", Intensity = 1.55f, Range = 5.0f, AzimuthDegrees = -142f, Height = 1.90f, Distance = 1.75f, CastShadows = false }
                ];
                break;

            case "rim_neon":
                target.UseCustomLights = true;
                target.AmbientMultiplier = 0.35f;
                target.Lights =
                [
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#F4F6FF", Intensity = 0.68f, Range = 5.5f, AzimuthDegrees = 8f, Height = 1.55f, Distance = 2.3f, CastShadows = true },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#2EE8FF", Intensity = 1.95f, Range = 5.5f, AzimuthDegrees = -112f, Height = 1.70f, Distance = 1.65f, CastShadows = false },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FF48B4", Intensity = 1.95f, Range = 5.5f, AzimuthDegrees = 112f, Height = 1.75f, Distance = 1.65f, CastShadows = false }
                ];
                break;

            case "golden_sunset":
                target.UseCustomLights = true;
                target.AmbientMultiplier = 0.72f;
                target.Lights =
                [
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FFB86C", Intensity = 1.75f, Range = 6.5f, AzimuthDegrees = 48f, Height = 1.65f, Distance = 2.0f, CastShadows = true },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#A794E0", Intensity = 0.58f, Range = 6.0f, AzimuthDegrees = -58f, Height = 1.35f, Distance = 2.2f, CastShadows = false },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#FF863A", Intensity = 1.35f, Range = 5.5f, AzimuthDegrees = 145f, Height = 1.80f, Distance = 1.75f, CastShadows = false }
                ];
                break;

            case "cool_moonlight":
                target.UseCustomLights = true;
                target.AmbientMultiplier = 0.50f;
                target.Lights =
                [
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#A6CCFF", Intensity = 1.50f, Range = 6.5f, AzimuthDegrees = -32f, Height = 2.20f, Distance = 2.05f, CastShadows = true },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#5A7AB8", Intensity = 0.55f, Range = 6.0f, AzimuthDegrees = 55f, Height = 1.20f, Distance = 2.3f, CastShadows = false },
                    new() { Enabled = true, Type = StudioLightType.Omni, ColorHex = "#D2EAFF", Intensity = 1.40f, Range = 5.5f, AzimuthDegrees = -152f, Height = 2.00f, Distance = 1.80f, CastShadows = false }
                ];
                break;
        }
    }
}

public sealed class StudioPostProcessSettings
{
    public string FilterPreset { get; set; } = "natural";
    public float Exposure { get; set; } = 0.96f;
    public float Brightness { get; set; } = 1.00f;
    public float Contrast { get; set; } = 1.00f;
    public float Saturation { get; set; } = 1.00f;
    public string TintHex { get; set; } = "#FFFFFF";
    public float TintStrength { get; set; } = 0.0f;
    public float SepiaAmount { get; set; } = 0.0f;
    public bool BloomEnabled { get; set; } = false;
    public float BloomIntensity { get; set; } = 0.55f;
    public float BloomThreshold { get; set; } = 0.95f;
    public float Vignette { get; set; } = 0.0f;

    public void Normalize()
    {
        Exposure = Math.Clamp(Exposure, 0.45f, 1.65f);
        Brightness = Math.Clamp(Brightness, 0.60f, 1.50f);
        Contrast = Math.Clamp(Contrast, 0.60f, 1.60f);
        Saturation = Math.Clamp(Saturation, 0.00f, 1.80f);
        var (r, g, b) = StudioLightMath.ParseHexRgb(TintHex);
        TintHex = StudioLightMath.ToHexRgb(r, g, b);
        TintStrength = Math.Clamp(TintStrength, 0f, 0.55f);
        SepiaAmount = Math.Clamp(SepiaAmount, 0f, 1.0f);
        BloomIntensity = Math.Clamp(BloomIntensity, 0f, 2.0f);
        BloomThreshold = Math.Clamp(BloomThreshold, 0.50f, 1.80f);
        Vignette = Math.Clamp(Vignette, 0f, 1.0f);
    }

    public void CopyFrom(StudioPostProcessSettings other)
    {
        FilterPreset = other.FilterPreset;
        Exposure = other.Exposure;
        Brightness = other.Brightness;
        Contrast = other.Contrast;
        Saturation = other.Saturation;
        TintHex = other.TintHex;
        TintStrength = other.TintStrength;
        SepiaAmount = other.SepiaAmount;
        BloomEnabled = other.BloomEnabled;
        BloomIntensity = other.BloomIntensity;
        BloomThreshold = other.BloomThreshold;
        Vignette = other.Vignette;
        Normalize();
    }
}

public static class StudioPostPresets
{
    public static readonly string[] PresetIds =
    [
        "natural",
        "cinematic",
        "warm_gold",
        "cool_ishgard",
        "pastel_elpis",
        "vivid",
        "noir",
        "sepia"
    ];

    public static void ApplyPreset(StudioPostProcessSettings s, string presetId)
    {
        s.FilterPreset = presetId;
        switch (presetId)
        {
            case "natural":
                s.Exposure = 0.96f; s.Brightness = 1.00f; s.Contrast = 1.00f; s.Saturation = 1.00f;
                s.TintHex = "#FFFFFF"; s.TintStrength = 0.0f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = false; s.BloomIntensity = 0.55f; s.BloomThreshold = 0.95f;
                s.Vignette = 0.0f;
                break;

            case "cinematic":
                s.Exposure = 0.94f; s.Brightness = 0.98f; s.Contrast = 1.16f; s.Saturation = 0.92f;
                s.TintHex = "#E8F0FF"; s.TintStrength = 0.14f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = true; s.BloomIntensity = 0.50f; s.BloomThreshold = 0.92f;
                s.Vignette = 0.35f;
                break;

            case "warm_gold":
                s.Exposure = 1.00f; s.Brightness = 1.03f; s.Contrast = 1.08f; s.Saturation = 1.12f;
                s.TintHex = "#FFD8A8"; s.TintStrength = 0.24f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = true; s.BloomIntensity = 0.65f; s.BloomThreshold = 0.88f;
                s.Vignette = 0.22f;
                break;

            case "cool_ishgard":
                s.Exposure = 0.95f; s.Brightness = 0.99f; s.Contrast = 1.12f; s.Saturation = 0.86f;
                s.TintHex = "#B4D4FF"; s.TintStrength = 0.24f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = true; s.BloomIntensity = 0.45f; s.BloomThreshold = 0.96f;
                s.Vignette = 0.30f;
                break;

            case "pastel_elpis":
                s.Exposure = 1.04f; s.Brightness = 1.07f; s.Contrast = 0.91f; s.Saturation = 0.96f;
                s.TintHex = "#FFE2F2"; s.TintStrength = 0.20f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = true; s.BloomIntensity = 0.72f; s.BloomThreshold = 0.82f;
                s.Vignette = 0.12f;
                break;

            case "vivid":
                s.Exposure = 1.00f; s.Brightness = 1.02f; s.Contrast = 1.14f; s.Saturation = 1.32f;
                s.TintHex = "#FFFFFF"; s.TintStrength = 0.0f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = true; s.BloomIntensity = 0.58f; s.BloomThreshold = 0.90f;
                s.Vignette = 0.18f;
                break;

            case "noir":
                s.Exposure = 0.95f; s.Brightness = 0.98f; s.Contrast = 1.28f; s.Saturation = 0.00f;
                s.TintHex = "#FFFFFF"; s.TintStrength = 0.0f; s.SepiaAmount = 0.0f;
                s.BloomEnabled = false; s.BloomIntensity = 0.40f; s.BloomThreshold = 1.00f;
                s.Vignette = 0.52f;
                break;

            case "sepia":
                s.Exposure = 0.97f; s.Brightness = 1.01f; s.Contrast = 1.10f; s.Saturation = 0.18f;
                s.TintHex = "#E4BC8A"; s.TintStrength = 0.42f; s.SepiaAmount = 0.85f;
                s.BloomEnabled = false; s.BloomIntensity = 0.45f; s.BloomThreshold = 0.95f;
                s.Vignette = 0.40f;
                break;
        }
        s.Normalize();
    }
}

public sealed class StudioGposePreset
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "Studio Preset";
    public int SkyboxMode { get; set; } = 0;
    public LookAtMode LookAtMode { get; set; } = LookAtMode.Off;
    public LookAtTarget LookAtTarget { get; set; } = LookAtTarget.Camera;
    public StudioCameraSettings Camera { get; set; } = new();
    public StudioLightingSettings Lighting { get; set; } = new();
    public StudioPostProcessSettings PostProcess { get; set; } = new();
    public StudioBackdropSettings Backdrop { get; set; } = new();

    public void EnsureValid()
    {
        SkyboxMode = Math.Clamp(SkyboxMode, 0, 9);
        Camera ??= new();
        Lighting ??= new();
        Lighting.EnsureValid();
        PostProcess ??= new();
        PostProcess.Normalize();
        Backdrop ??= new();
    }
}
