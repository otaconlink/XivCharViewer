using System.Numerics;

namespace XivViewer.Core.Models;

public enum EquipmentSlot
{
    Head = 0,
    Body = 1,
    Hands = 2,
    Legs = 3,
    Feet = 4
}

public static class EquipmentSlotExtensions
{
    public static string ToModelSuffix(this EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Head => "met",
        EquipmentSlot.Body => "top",
        EquipmentSlot.Hands => "glv",
        EquipmentSlot.Legs => "dwn",
        EquipmentSlot.Feet => "sho",
        _ => "top"
    };

    public static int ToImcPartIndex(this EquipmentSlot slot) => (int)slot;

    public static string ToDisplayNamePt(this EquipmentSlot slot) => slot.ToLocalizedName();

    public static string ToLocalizedName(this EquipmentSlot slot) => slot switch
    {
        EquipmentSlot.Head => Services.L.T("slot.head"),
        EquipmentSlot.Body => Services.L.T("slot.body"),
        EquipmentSlot.Hands => Services.L.T("slot.hands"),
        EquipmentSlot.Legs => Services.L.T("slot.legs"),
        EquipmentSlot.Feet => Services.L.T("slot.feet"),
        _ => slot.ToString()
    };
}

[Flags]
public enum EquipRestrictionFlags : ushort
{
    None = 0,
    Hyur = 1 << 0,
    Elezen = 1 << 1,
    Lalafell = 1 << 2,
    Miqote = 1 << 3,
    Roegadyn = 1 << 4,
    AuRa = 1 << 5,
    Hrothgar = 1 << 6,
    Viera = 1 << 7,
    AllRaces = Hyur | Elezen | Lalafell | Miqote | Roegadyn | AuRa | Hrothgar | Viera,
    Male = 1 << 8,
    Female = 1 << 9,
    AllGenders = Male | Female,
    Unrestricted = AllRaces | AllGenders
}

public sealed record EquipmentItem(
    uint ItemId,
    string Name,
    uint IconId,
    EquipmentSlot Slot,
    ushort ModelId,
    ushort VariantId,
    byte DyeCount,
    byte EquipLevel,
    EquipRestrictionFlags AllowedTargets = EquipRestrictionFlags.Unrestricted,
    string RestrictionLabel = "",
    string ClassJobLabel = "")
{
    public bool IsRestricted => AllowedTargets != EquipRestrictionFlags.None && AllowedTargets != EquipRestrictionFlags.Unrestricted;

    public bool CanBeEquippedBy(XivClan clan, XivGender gender)
    {
        if (AllowedTargets == EquipRestrictionFlags.None || AllowedTargets == EquipRestrictionFlags.Unrestricted)
            return true;

        var raceFlag = clan switch
        {
            XivClan.Midlander or XivClan.Highlander => EquipRestrictionFlags.Hyur,
            XivClan.Wildwood or XivClan.Duskwight => EquipRestrictionFlags.Elezen,
            XivClan.Plainsfolk or XivClan.Dunesfolk => EquipRestrictionFlags.Lalafell,
            XivClan.SeekerOfTheSun or XivClan.KeeperOfTheMoon => EquipRestrictionFlags.Miqote,
            XivClan.SeaWolf or XivClan.Hellsguard => EquipRestrictionFlags.Roegadyn,
            XivClan.Raen or XivClan.Xaela => EquipRestrictionFlags.AuRa,
            XivClan.Helions or XivClan.TheLost => EquipRestrictionFlags.Hrothgar,
            XivClan.Rava or XivClan.Veena => EquipRestrictionFlags.Viera,
            _ => EquipRestrictionFlags.Hyur
        };

        var genderFlag = gender == XivGender.Male ? EquipRestrictionFlags.Male : EquipRestrictionFlags.Female;
        return (AllowedTargets & raceFlag) != 0 && (AllowedTargets & genderFlag) != 0;
    }
}

public sealed record StainInfo(
    uint Id,
    string Name,
    RgbaColor Color,
    byte Shade,
    byte SubOrder,
    bool IsMetallic);

public sealed record FacewearItem(
    ushort GlassesId,
    string Name,
    uint IconId,
    ushort ModelId,
    ushort VariantId);

public enum AccessorySlot
{
    Ears = 0,
    Neck = 1,
    Wrists = 2,
    RingRight = 3,
    RingLeft = 4
}

public static class AccessorySlotExtensions
{
    public static string ToModelSuffix(this AccessorySlot slot) => slot switch
    {
        AccessorySlot.Ears => "ear",
        AccessorySlot.Neck => "nek",
        AccessorySlot.Wrists => "wrs",
        AccessorySlot.RingRight => "rir",
        AccessorySlot.RingLeft => "ril",
        _ => "ear"
    };

    public static int ToImcPartIndex(this AccessorySlot slot) => (int)slot;

    public static string ToLocalizedName(this AccessorySlot slot) => slot switch
    {
        AccessorySlot.Ears => Services.L.T("slot.ears"),
        AccessorySlot.Neck => Services.L.T("slot.neck"),
        AccessorySlot.Wrists => Services.L.T("slot.wrists"),
        AccessorySlot.RingRight => Services.L.T("slot.ring_r"),
        AccessorySlot.RingLeft => Services.L.T("slot.ring_l"),
        _ => slot.ToString()
    };
}

public sealed record AccessoryItem(
    uint ItemId,
    string Name,
    uint IconId,
    AccessorySlot Slot,
    ushort ModelId,
    ushort VariantId,
    byte DyeCount,
    byte EquipLevel,
    EquipRestrictionFlags AllowedTargets = EquipRestrictionFlags.Unrestricted,
    string RestrictionLabel = "",
    string ClassJobLabel = "")
{
    public bool CanBeEquippedBy(XivClan clan, XivGender gender) =>
        new EquipmentItem(ItemId, Name, IconId, EquipmentSlot.Head, ModelId, VariantId, DyeCount, EquipLevel, AllowedTargets, RestrictionLabel)
            .CanBeEquippedBy(clan, gender);
}

public sealed class EquippedAccessoryState
{
    public AccessoryItem? Item { get; set; }
    public uint Dye1Id { get; set; }
    public uint Dye2Id { get; set; }

    public EquippedAccessoryState Clone() => new()
    {
        Item = Item,
        Dye1Id = Dye1Id,
        Dye2Id = Dye2Id
    };
}

public sealed record WeaponItem(
    uint ItemId,
    string Name,
    uint IconId,
    string CategoryName,
    bool IsOffHandOnly,
    bool IsTwoHanded,
    bool IsShield,
    ushort MainWeaponId,
    ushort MainBodyId,
    ushort MainVariantId,
    ushort SubWeaponId,
    ushort SubBodyId,
    ushort SubVariantId,
    byte DyeCount,
    byte EquipLevel,
    EquipRestrictionFlags AllowedTargets = EquipRestrictionFlags.Unrestricted,
    string RestrictionLabel = "",
    string ClassJobLabel = "")
{
    public bool HasSubModel => SubWeaponId > 0 && SubBodyId > 0;

    public bool CanBeEquippedBy(XivClan clan, XivGender gender) =>
        new EquipmentItem(ItemId, Name, IconId, EquipmentSlot.Head, MainWeaponId, MainVariantId, DyeCount, EquipLevel, AllowedTargets, RestrictionLabel)
            .CanBeEquippedBy(clan, gender);
}

public sealed class EquippedWeaponState
{
    public WeaponItem? Item { get; set; }
    public uint Dye1Id { get; set; }
    public uint Dye2Id { get; set; }

    public EquippedWeaponState Clone() => new()
    {
        Item = Item,
        Dye1Id = Dye1Id,
        Dye2Id = Dye2Id
    };
}

public sealed record FashionAccessoryItem(
    ushort OrnamentId,
    string Name,
    uint IconId,
    ushort ModelId,
    ushort BodyId,
    ushort VariantId,
    byte AttachmentPoint);

public sealed record EquipmentSet(
    string Name,
    uint IconId,
    ushort ModelId,
    ushort VariantId,
    byte EquipLevel,
    EquipRestrictionFlags AllowedTargets,
    string RestrictionLabel,
    IReadOnlyDictionary<EquipmentSlot, EquipmentItem> Pieces)
{
    public int PieceCount => Pieces.Count;

    public bool CanBeEquippedBy(XivClan clan, XivGender gender)
    {
        foreach (var piece in Pieces.Values)
        {
            if (!piece.CanBeEquippedBy(clan, gender))
                return false;
        }
        return Pieces.Count > 0;
    }
}

public sealed class EquippedSlotState
{
    public EquipmentItem? Item { get; set; }
    public uint Dye1Id { get; set; }
    public uint Dye2Id { get; set; }

    public EquippedSlotState Clone() => new()
    {
        Item = Item,
        Dye1Id = Dye1Id,
        Dye2Id = Dye2Id
    };
}

public readonly record struct ColorSetRow(
    Vector3 Diffuse,
    Vector3 Specular,
    Vector3 Emissive,
    float Gloss,
    bool DyeApplyDiffuse,
    bool DyeApplySpecular,
    int DyeChannel,
    float Roughness = -1f,
    float Metalness = -1f);
