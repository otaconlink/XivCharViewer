namespace XivViewer.Core.Models;

public enum StudioFurnitureKind
{
    None = 0,
    StudioStool = 1,       // Minimalist round stool (never clips capes/dresses/tails)
    ClassicBench = 2,      // Wood & gold classic bench
    VelvetArmchair = 3,    // Upholstered armchair / throne
    PhotoCube = 4,         // Editorial studio cube
    StudioDaybed = 5,      // Minimalist daybed / mat with soft pillow (for Lie Down)
    EorzeanBed = 6,        // Classic wood & gold bed with headboard & pillows (for Lie Down)
    FloorCushion = 7       // Floor rug + plush cushion (great for Sit Ground / Lie Down)
}

public sealed class StudioFurnitureSettings
{
    public bool AutoShowForStance { get; set; } = true;
    public StudioFurnitureKind SelectedKind { get; set; } = StudioFurnitureKind.None;
    public StudioFurnitureKind PreferredChairKind { get; set; } = StudioFurnitureKind.StudioStool;
    public StudioFurnitureKind PreferredBedKind { get; set; } = StudioFurnitureKind.StudioDaybed;
    public float HeightOffset { get; set; } = 0f;     // -0.25 .. +0.25 m
    public float DepthOffset { get; set; } = 0f;      // -0.25 .. +0.25 m
    public string FabricColorHex { get; set; } = "#2B3856";
    public bool IncludeInTransparentPhotos { get; set; } = false;

    public void Normalize()
    {
        HeightOffset = Math.Clamp(HeightOffset, -0.25f, 0.25f);
        DepthOffset = Math.Clamp(DepthOffset, -0.25f, 0.25f);
        var (r, g, b) = StudioLightMath.ParseHexRgb(FabricColorHex);
        FabricColorHex = StudioLightMath.ToHexRgb(r, g, b);
    }

    public void CopyFrom(StudioFurnitureSettings other)
    {
        AutoShowForStance = other.AutoShowForStance;
        SelectedKind = other.SelectedKind;
        PreferredChairKind = other.PreferredChairKind;
        PreferredBedKind = other.PreferredBedKind;
        HeightOffset = other.HeightOffset;
        DepthOffset = other.DepthOffset;
        FabricColorHex = other.FabricColorHex;
        IncludeInTransparentPhotos = other.IncludeInTransparentPhotos;
        Normalize();
    }

    public StudioFurnitureKind ResolveEffectiveKind(bool inGameIdleActive, IdleStance stance, bool weaponsSheathed, bool hasWeapon)
    {
        if (!AutoShowForStance)
            return SelectedKind;

        bool canUseStance = inGameIdleActive && (!hasWeapon || weaponsSheathed);
        if (!canUseStance)
            return StudioFurnitureKind.None;

        return stance switch
        {
            IdleStance.SitChair => PreferredChairKind == StudioFurnitureKind.None ? StudioFurnitureKind.StudioStool : PreferredChairKind,
            IdleStance.LieDown => PreferredBedKind == StudioFurnitureKind.None ? StudioFurnitureKind.StudioDaybed : PreferredBedKind,
            _ => StudioFurnitureKind.None
        };
    }
}
