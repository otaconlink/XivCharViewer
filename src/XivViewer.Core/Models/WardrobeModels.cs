namespace XivViewer.Core.Models;

[Flags]
public enum WardrobeLoadScope
{
    None = 0,
    Appearance = 1 << 0,
    Equipment = 1 << 1,
    Pose = 1 << 2,
    Studio = 1 << 3,
    All = Appearance | Equipment | Pose | Studio
}

public sealed class WardrobeSlotDto
{
    public uint ItemId { get; set; }
    public uint Dye1Id { get; set; }
    public uint Dye2Id { get; set; }
}

public sealed class WardrobeCharacterDto
{
    public XivClan Clan { get; set; } = XivClan.SeekerOfTheSun;
    public XivGender Gender { get; set; } = XivGender.Female;
    public int FaceId { get; set; } = 1;
    public int HairId { get; set; } = 1;
    public int BodyId { get; set; } = 1;
    public int TailOrEarId { get; set; } = 1;
    public int Height { get; set; } = 50;
    public int BustSize { get; set; } = 50;
    public int TailOrEarLength { get; set; } = 50;
    public int Jaw { get; set; }
    public int EyeShape { get; set; }
    public int IrisSize { get; set; }
    public int Eyebrows { get; set; }
    public int Nose { get; set; }
    public int Mouth { get; set; }
    public byte FacialFeatureMask { get; set; }
    public int TattooColorIndex { get; set; }
    public int LipMode { get; set; }
    public int LipColorIndex { get; set; } = 42;
    public int FacePaintId { get; set; }
    public bool FlipFacePaint { get; set; }
    public int FacePaintMode { get; set; } = 2;
    public int FacePaintColorIndex { get; set; }
    public int SkinColorIndex { get; set; } = 136;
    public int HairColorIndex { get; set; } = 92;
    public int HairHighlightColorIndex { get; set; } = 48;
    public bool EnableHairHighlights { get; set; }
    public int EyeColorIndex { get; set; } = 81;
    public bool EnableOddEyes { get; set; }
    public int EyeRightColorIndex { get; set; } = 81;

    public static WardrobeCharacterDto FromState(CharacterState s) => new()
    {
        Clan = s.Clan, Gender = s.Gender, FaceId = s.FaceId, HairId = s.HairId, BodyId = s.BodyId, TailOrEarId = s.TailOrEarId,
        Height = s.Height, BustSize = s.BustSize, TailOrEarLength = s.TailOrEarLength,
        Jaw = s.Jaw, EyeShape = s.EyeShape, IrisSize = s.IrisSize, Eyebrows = s.Eyebrows, Nose = s.Nose, Mouth = s.Mouth,
        FacialFeatureMask = s.FacialFeatureMask, TattooColorIndex = s.TattooColorIndex,
        LipMode = s.LipMode, LipColorIndex = s.LipColorIndex,
        FacePaintId = s.FacePaintId, FlipFacePaint = s.FlipFacePaint, FacePaintMode = s.FacePaintMode, FacePaintColorIndex = s.FacePaintColorIndex,
        SkinColorIndex = s.SkinColorIndex, HairColorIndex = s.HairColorIndex,
        HairHighlightColorIndex = s.HairHighlightColorIndex, EnableHairHighlights = s.EnableHairHighlights,
        EyeColorIndex = s.EyeColorIndex, EnableOddEyes = s.EnableOddEyes, EyeRightColorIndex = s.EyeRightColorIndex
    };

    public void ApplyToState(CharacterState s, Services.CharacterPaletteService? palettes)
    {
        s.Clan = Clan;
        s.Gender = Gender;
        s.FaceId = FaceId;
        s.HairId = HairId;
        s.BodyId = BodyId;
        s.TailOrEarId = TailOrEarId;
        s.Height = Math.Clamp(Height, 0, 100);
        s.BustSize = Math.Clamp(BustSize, 0, 100);
        s.TailOrEarLength = Math.Clamp(TailOrEarLength, 0, 100);
        s.Jaw = Jaw;
        s.EyeShape = EyeShape;
        s.IrisSize = IrisSize;
        s.Eyebrows = Eyebrows;
        s.Nose = Nose;
        s.Mouth = Mouth;
        s.FacialFeatureMask = FacialFeatureMask;
        s.TattooColorIndex = TattooColorIndex;
        s.LipMode = Math.Clamp(LipMode, 0, 2);
        s.LipColorIndex = LipColorIndex;
        s.FacePaintId = FacePaintId;
        s.FlipFacePaint = FlipFacePaint;
        s.FacePaintMode = FacePaintMode is 1 or 2 ? FacePaintMode : 2;
        s.FacePaintColorIndex = FacePaintColorIndex;
        s.SkinColorIndex = SkinColorIndex;
        s.HairColorIndex = HairColorIndex;
        s.HairHighlightColorIndex = HairHighlightColorIndex;
        s.EnableHairHighlights = EnableHairHighlights;
        s.EyeColorIndex = EyeColorIndex;
        s.EnableOddEyes = EnableOddEyes;
        s.EyeRightColorIndex = EyeRightColorIndex;

        if (palettes is not null)
        {
            var skinPal = palettes.GetSkinPalette(s.Clan, s.Gender);
            if (skinPal.Length > 0) s.SkinColor = skinPal[Math.Clamp(s.SkinColorIndex, 0, skinPal.Length - 1)];

            var hairPal = palettes.GetHairPalette(s.Clan, s.Gender);
            if (hairPal.Length > 0) s.HairColor = hairPal[Math.Clamp(s.HairColorIndex, 0, hairPal.Length - 1)];

            var hlPal = palettes.GetHairHighlightPalette();
            if (hlPal.Length > 0) s.HairHighlightColor = hlPal[Math.Clamp(s.HairHighlightColorIndex, 0, hlPal.Length - 1)];

            var eyePal = palettes.GetEyePalette();
            if (eyePal.Length > 0)
            {
                s.EyeColor = eyePal[Math.Clamp(s.EyeColorIndex, 0, eyePal.Length - 1)];
                s.EyeRightColor = eyePal[Math.Clamp(s.EyeRightColorIndex, 0, eyePal.Length - 1)];
            }

            var lipPal = palettes.GetLipPalette(dark: s.LipMode == 2);
            if (lipPal.Length > 0) s.LipColor = lipPal[Math.Clamp(s.LipColorIndex, 0, lipPal.Length - 1)];

            var tatPal = palettes.GetTattooPalette();
            if (tatPal.Length > 0) s.TattooColor = tatPal[Math.Clamp(s.TattooColorIndex, 0, tatPal.Length - 1)];

            var fpPal = palettes.GetFacePaintPalette(dark: s.FacePaintMode == 2);
            if (fpPal.Length > 0) s.FacePaintColor = fpPal[Math.Clamp(s.FacePaintColorIndex, 0, fpPal.Length - 1)];
        }
    }
}

public sealed class WardrobeEquipmentDto
{
    public Dictionary<EquipmentSlot, WardrobeSlotDto> Armor { get; set; } = new();
    public Dictionary<AccessorySlot, WardrobeSlotDto> Accessories { get; set; } = new();
    public WardrobeSlotDto? MainHand { get; set; }
    public WardrobeSlotDto? OffHand { get; set; }
    public bool WeaponsSheathed { get; set; }
    public bool VisorOpen { get; set; }
    public ushort FacewearId { get; set; }
    public ushort FashionAccessoryId { get; set; }

    public static WardrobeEquipmentDto FromState(CharacterState s)
    {
        var dto = new WardrobeEquipmentDto
        {
            WeaponsSheathed = s.WeaponsSheathed,
            VisorOpen = s.VisorOpen,
            FacewearId = s.Facewear?.GlassesId ?? 0,
            FashionAccessoryId = s.FashionAccessory?.OrnamentId ?? 0
        };
        foreach (var (slot, eq) in s.Equipment)
            dto.Armor[slot] = new WardrobeSlotDto { ItemId = eq.Item?.ItemId ?? 0, Dye1Id = eq.Dye1Id, Dye2Id = eq.Dye2Id };
        foreach (var (slot, acc) in s.Accessories)
            dto.Accessories[slot] = new WardrobeSlotDto { ItemId = acc.Item?.ItemId ?? 0, Dye1Id = acc.Dye1Id, Dye2Id = acc.Dye2Id };
        dto.MainHand = new WardrobeSlotDto { ItemId = s.MainHand.Item?.ItemId ?? 0, Dye1Id = s.MainHand.Dye1Id, Dye2Id = s.MainHand.Dye2Id };
        dto.OffHand = new WardrobeSlotDto { ItemId = s.OffHand.Item?.ItemId ?? 0, Dye1Id = s.OffHand.Dye1Id, Dye2Id = s.OffHand.Dye2Id };
        return dto;
    }

    public void ApplyToState(CharacterState s, Services.EquipmentCatalog? equipment)
    {
        if (equipment is null) return;
        equipment.EnsureLoaded();

        foreach (EquipmentSlot slot in Enum.GetValues<EquipmentSlot>())
        {
            if (Armor.TryGetValue(slot, out var d) && d.ItemId > 0)
            {
                var item = equipment.GetItemById(slot, d.ItemId);
                s.Equipment[slot] = (item is not null && item.CanBeEquippedBy(s.Clan, s.Gender))
                    ? new EquippedSlotState { Item = item, Dye1Id = d.Dye1Id, Dye2Id = d.Dye2Id }
                    : new EquippedSlotState();
            }
            else
            {
                s.Equipment[slot] = new EquippedSlotState();
            }
        }

        foreach (AccessorySlot slot in Enum.GetValues<AccessorySlot>())
        {
            if (Accessories.TryGetValue(slot, out var d) && d.ItemId > 0)
            {
                var item = equipment.GetAccessoryById(slot, d.ItemId);
                s.Accessories[slot] = (item is not null && item.CanBeEquippedBy(s.Clan, s.Gender))
                    ? new EquippedAccessoryState { Item = item, Dye1Id = d.Dye1Id, Dye2Id = d.Dye2Id }
                    : new EquippedAccessoryState();
            }
            else
            {
                s.Accessories[slot] = new EquippedAccessoryState();
            }
        }

        if (MainHand is { ItemId: > 0 })
        {
            var w = equipment.GetWeaponById(MainHand.ItemId, offHand: false);
            s.MainHand = (w is not null && w.CanBeEquippedBy(s.Clan, s.Gender))
                ? new EquippedWeaponState { Item = w, Dye1Id = MainHand.Dye1Id, Dye2Id = MainHand.Dye2Id }
                : new EquippedWeaponState();
        }
        else s.MainHand = new EquippedWeaponState();

        if (OffHand is { ItemId: > 0 })
        {
            var w = equipment.GetWeaponById(OffHand.ItemId, offHand: true);
            s.OffHand = (w is not null && w.CanBeEquippedBy(s.Clan, s.Gender))
                ? new EquippedWeaponState { Item = w, Dye1Id = OffHand.Dye1Id, Dye2Id = OffHand.Dye2Id }
                : new EquippedWeaponState();
        }
        else s.OffHand = new EquippedWeaponState();

        s.WeaponsSheathed = WeaponsSheathed;
        s.VisorOpen = VisorOpen;
        s.Facewear = FacewearId > 0 ? equipment.GetFacewearById(FacewearId) : null;
        s.FashionAccessory = FashionAccessoryId > 0 ? equipment.GetFashionAccessoryById(FashionAccessoryId) : null;
    }
}

public sealed class WardrobePoseDto
{
    public bool UseInGameIdle { get; set; }
    public IdleStance IdleStance { get; set; } = IdleStance.Standing;
    public int CposeIndex { get; set; }
    public string? FacialExpressionClip { get; set; }
    public Dictionary<string, float[]> ManualBoneEulerDeg { get; set; } = new(StringComparer.Ordinal);
    public StudioFurnitureSettings Furniture { get; set; } = new();
}

public sealed class WardrobeLookPreset
{
    public int Version { get; set; } = 1;
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string Name { get; set; } = "New Look";
    public string RaceSummary { get; set; } = string.Empty;
    public DateTime SavedUtc { get; set; } = DateTime.UtcNow;
    public WardrobeCharacterDto Character { get; set; } = new();
    public WardrobeEquipmentDto Equipment { get; set; } = new();
    public WardrobePoseDto Pose { get; set; } = new();
    public StudioGposePreset Studio { get; set; } = new();

    public void EnsureValid()
    {
        if (string.IsNullOrWhiteSpace(Id))
            Id = Guid.NewGuid().ToString("N")[..12];
        if (string.IsNullOrWhiteSpace(Name))
            Name = "Look";
        Character ??= new();
        Equipment ??= new();
        Pose ??= new();
        Pose.ManualBoneEulerDeg ??= new(StringComparer.Ordinal);
        Pose.Furniture ??= new();
        Pose.Furniture.Normalize();
        Studio ??= new();
        Studio.EnsureValid();
    }
}
