namespace XivViewer.Core.Models;

public enum XivRace
{
    Hyur = 1,
    Elezen = 2,
    Lalafell = 3,
    Miqote = 4,
    Roegadyn = 5,
    AuRa = 6,
    Hrothgar = 7,
    Viera = 8
}

public enum XivClan
{
    Midlander = 1,
    Highlander = 2,
    Wildwood = 3,
    Duskwight = 4,
    Plainsfolk = 5,
    Dunesfolk = 6,
    SeekerOfTheSun = 7,
    KeeperOfTheMoon = 8,
    SeaWolf = 9,
    Hellsguard = 10,
    Raen = 11,
    Xaela = 12,
    Helions = 13,
    TheLost = 14,
    Rava = 15,
    Veena = 16
}

public enum XivGender
{
    Male = 0,
    Female = 1
}

public readonly record struct RgbaColor(byte R, byte G, byte B, byte A = 255)
{
    public float Rf => R / 255f;
    public float Gf => G / 255f;
    public float Bf => B / 255f;
    public float Af => A / 255f;
}

public sealed class CharacterState
{
    public XivClan Clan { get; set; } = XivClan.SeekerOfTheSun;
    public XivGender Gender { get; set; } = XivGender.Female;
    public int FaceId { get; set; } = 1;
    public int HairId { get; set; } = 1;
    public int BodyId { get; set; } = 1;
    public int TailOrEarId { get; set; } = 1;

    // Body proportions (0..100 sliders, mapped to official human.cmp racial min/max curves)
    public int Height { get; set; } = 50;
    public int BustSize { get; set; } = 50;
    public int TailOrEarLength { get; set; } = 50;

    // Face morph shapes (0 = base, 1..N = shp_*_a..e)
    public int Jaw { get; set; } = 0;
    public int EyeShape { get; set; } = 0;
    public int IrisSize { get; set; } = 0; // 0 = Grande (base), 1 = Pequena (shp_irs_a)
    public int Eyebrows { get; set; } = 0;
    public int Nose { get; set; } = 0;
    public int Mouth { get; set; } = 0;

    // Facial features & tattoos (bits 0..6 -> atr_fv_a..atr_fv_g)
    public byte FacialFeatureMask { get; set; } = 0;
    public int TattooColorIndex { get; set; } = 0;
    public RgbaColor TattooColor { get; set; } = new(44, 40, 38);

    // Lip color (0 = Nenhum, 1 = Claro, 2 = Escuro)
    public int LipMode { get; set; } = 0;
    public int LipColorIndex { get; set; } = 42;
    public RgbaColor LipColor { get; set; } = new(186, 98, 102);

    // Face paint / makeup (0 = Nenhum, 1..N = decal_face/_decal_N.tex)
    public int FacePaintId { get; set; } = 0;
    public bool FlipFacePaint { get; set; } = false;
    public int FacePaintMode { get; set; } = 2; // 1 = Claro, 2 = Escuro
    public int FacePaintColorIndex { get; set; } = 0;
    public RgbaColor FacePaintColor { get; set; } = new(185, 58, 66);

    // Core palettes (Skin, Hair, Highlights, Eyes + Odd Eyes)
    public int SkinColorIndex { get; set; } = 136;
    public int HairColorIndex { get; set; } = 92;
    public int HairHighlightColorIndex { get; set; } = 48;
    public bool EnableHairHighlights { get; set; } = false;
    public int EyeColorIndex { get; set; } = 81;
    public bool EnableOddEyes { get; set; } = false;
    public int EyeRightColorIndex { get; set; } = 81;

    public RgbaColor SkinColor { get; set; } = new(226, 189, 166);
    public RgbaColor HairColor { get; set; } = new(168, 84, 62);
    public RgbaColor HairHighlightColor { get; set; } = new(220, 145, 110);
    public RgbaColor EyeColor { get; set; } = new(74, 156, 212);
    public RgbaColor EyeRightColor { get; set; } = new(74, 156, 212);

    public Dictionary<EquipmentSlot, EquippedSlotState> Equipment { get; } = new()
    {
        [EquipmentSlot.Head] = new EquippedSlotState(),
        [EquipmentSlot.Body] = new EquippedSlotState(),
        [EquipmentSlot.Hands] = new EquippedSlotState(),
        [EquipmentSlot.Legs] = new EquippedSlotState(),
        [EquipmentSlot.Feet] = new EquippedSlotState()
    };

    // Headgear /visor toggle state (false = default/closed, true = toggled/open)
    public bool VisorOpen { get; set; } = false;

    // Dawntrail 7.0+ Facewear (Glasses bonus slot, worn independently of Head equipment)
    public FacewearItem? Facewear { get; set; }

    // Accessories (Earrings, Necklace, Bracelets, Right Ring, Left Ring)
    public Dictionary<AccessorySlot, EquippedAccessoryState> Accessories { get; } = new()
    {
        [AccessorySlot.Ears] = new EquippedAccessoryState(),
        [AccessorySlot.Neck] = new EquippedAccessoryState(),
        [AccessorySlot.Wrists] = new EquippedAccessoryState(),
        [AccessorySlot.RingRight] = new EquippedAccessoryState(),
        [AccessorySlot.RingLeft] = new EquippedAccessoryState()
    };

    // Weapons (Main Hand & Off Hand / Shield) + Drawn/Sheathed display toggle
    public EquippedWeaponState MainHand { get; set; } = new();
    public EquippedWeaponState OffHand { get; set; } = new();
    public bool WeaponsSheathed { get; set; } = false;

    // Fashion Accessory / Ornament (Wings, Parasols, Backpacks, Spectacles, Lanterns, etc.)
    public FashionAccessoryItem? FashionAccessory { get; set; }

    public CharacterState Clone()
    {
        var copy = new CharacterState
        {
            Clan = Clan,
            Gender = Gender,
            FaceId = FaceId,
            HairId = HairId,
            BodyId = BodyId,
            TailOrEarId = TailOrEarId,
            Height = Height,
            BustSize = BustSize,
            TailOrEarLength = TailOrEarLength,
            Jaw = Jaw,
            EyeShape = EyeShape,
            IrisSize = IrisSize,
            Eyebrows = Eyebrows,
            Nose = Nose,
            Mouth = Mouth,
            FacialFeatureMask = FacialFeatureMask,
            TattooColorIndex = TattooColorIndex,
            TattooColor = TattooColor,
            LipMode = LipMode,
            LipColorIndex = LipColorIndex,
            LipColor = LipColor,
            FacePaintId = FacePaintId,
            FlipFacePaint = FlipFacePaint,
            FacePaintMode = FacePaintMode,
            FacePaintColorIndex = FacePaintColorIndex,
            FacePaintColor = FacePaintColor,
            SkinColorIndex = SkinColorIndex,
            HairColorIndex = HairColorIndex,
            HairHighlightColorIndex = HairHighlightColorIndex,
            EnableHairHighlights = EnableHairHighlights,
            EyeColorIndex = EyeColorIndex,
            EnableOddEyes = EnableOddEyes,
            EyeRightColorIndex = EyeRightColorIndex,
            SkinColor = SkinColor,
            HairColor = HairColor,
            HairHighlightColor = HairHighlightColor,
            EyeColor = EyeColor,
            EyeRightColor = EyeRightColor,
            VisorOpen = VisorOpen,
            Facewear = Facewear,
            MainHand = MainHand.Clone(),
            OffHand = OffHand.Clone(),
            WeaponsSheathed = WeaponsSheathed,
            FashionAccessory = FashionAccessory
        };
        foreach (var (slot, eq) in Equipment)
            copy.Equipment[slot] = eq.Clone();
        foreach (var (accSlot, acc) in Accessories)
            copy.Accessories[accSlot] = acc.Clone();
        return copy;
    }
}
