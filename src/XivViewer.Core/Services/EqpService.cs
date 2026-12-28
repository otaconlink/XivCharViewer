using Lumina.Data;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Reads FFXIV's chara/xls/equipmentparameter/equipmentparameter.eqp (Read-Only) using the full 64-bit EqpEntry bit layout
/// to control overlapping anti-clipping attributes (atr_sne, atr_hiz, atr_ude, atr_hij, atr_kod, atr_nek, atr_arm, atr_leg, atr_lpd),
/// racial tail variants (atr_tlh / atr_tls &amp; Tail slot visibility), hair/scalp compression (shp_hib / atr_kam),
/// and racial ears/horns under hats &amp; helmets (Miqo'te atr_top ear flaps, Human/Elezen/Lalafell atr_mim, Au Ra atr_hrn, Viera Ear).
/// </summary>
public sealed class EqpService
{
    [Flags]
    public enum EqpFlags : ulong
    {
        None = 0UL,

        // Bytes 0-1: Body
        BodyEnabled              = 0x00_01UL,
        BodyHideWaist            = 0x00_02UL,
        BodyHideThighs           = 0x00_04UL,
        BodyHideGlovesS          = 0x00_08UL,
        BodyHideGloveCuffs       = 0x00_10UL,
        BodyHideGlovesM          = 0x00_20UL,
        BodyHideGlovesL          = 0x00_40UL,
        BodyHideGorget           = 0x00_80UL,
        BodyShowLeg              = 0x01_00UL,
        BodyShowHand             = 0x02_00UL,
        BodyShowHead             = 0x04_00UL,
        BodyShowNecklace         = 0x08_00UL,
        BodyShowBracelet         = 0x10_00UL,
        BodyShowTail             = 0x20_00UL,

        // Byte 2: Legs
        LegsEnabled              = 0x01UL << 16,
        LegsHideKneePads         = 0x02UL << 16,
        LegsHideBootsS           = 0x04UL << 16,
        LegsHideBootsM           = 0x08UL << 16,
        LegsShowFoot             = 0x20UL << 16,
        LegsShowTail             = 0x40UL << 16,

        // Byte 3: Hands
        HandsEnabled             = 0x01UL << 24,
        HandsHideElbow           = 0x02UL << 24,
        HandsHideForearm         = 0x04UL << 24,

        // Byte 4: Feet
        FeetEnabled              = 0x01UL << 32,
        FeetHideKnee             = 0x02UL << 32,
        FeetHideCalf             = 0x04UL << 32,
        FeetHideAnkle            = 0x08UL << 32,

        // Bytes 5-7: Head
        HeadEnabled              = 0x00_00_01UL << 40,
        HeadHideScalp            = 0x00_00_02UL << 40,
        HeadHideHair             = 0x00_00_04UL << 40,
        HeadShowHairOverride     = 0x00_00_08UL << 40,
        HeadHideNeck             = 0x00_00_10UL << 40,
        HeadShowHead             = 0x00_00_20UL << 40, // 0 on closed full-face helmets & mascot heads (hides Face!)
        HeadShowNecklace         = 0x00_00_40UL << 40,
        HeadShowEarrings         = 0x00_00_80UL << 40,
        HeadShowEarHuman         = 0x00_04_00UL << 40,
        HeadShowEarMiqote        = 0x00_08_00UL << 40,
        HeadShowEarAuRa          = 0x00_10_00UL << 40,
        HeadShowEarViera         = 0x00_20_00UL << 40,
        HeadShowHrothgarHat      = 0x01_00_00UL << 40,
        HeadShowVieraHat         = 0x02_00_00UL << 40,
    }

    private readonly GameDataService _data;
    private readonly byte[] _eqpData;
    private readonly ulong _blockMask;

    public EqpService(GameDataService data)
    {
        _data = data;
        var raw = data.GetFile<FileResource>("chara/xls/equipmentparameter/equipmentparameter.eqp");
        _eqpData = raw?.Data ?? [];
        _blockMask = _eqpData.Length >= 8 ? BitConverter.ToUInt64(_eqpData, 0) : 0UL;
    }

    public ulong GetRawEntry(int modelId)
    {
        if (_eqpData.Length < 8 || modelId < 0)
            return 0UL;

        int blockIdx = modelId / 160;
        int entryInBlock = modelId % 160;
        if (blockIdx >= 64 || ((_blockMask >> blockIdx) & 1UL) == 0)
            return 0UL;

        int blocksBefore = 0;
        for (int b = 0; b < blockIdx; b++)
        {
            if (((_blockMask >> b) & 1UL) != 0)
                blocksBefore++;
        }

        int offset = (blocksBefore * 160 + entryInBlock) * 8;
        return offset + 8 <= _eqpData.Length
            ? BitConverter.ToUInt64(_eqpData, offset)
            : 0UL;
    }

    public EqpFlags GetSlotEntry(CharacterState state, EquipmentSlot slot)
    {
        if (state.Equipment.TryGetValue(slot, out var eqState) &&
            eqState.Item is not null &&
            eqState.Item.CanBeEquippedBy(state.Clan, state.Gender))
        {
            ulong raw = GetRawEntry(eqState.Item.ModelId);
            // Apply active Penumbra Eqp manipulation override for this slot (e.g. bodysuits hiding legs)
            if (_data.TryGetEqpOverride(eqState.Item.ModelId, slot, out ulong modBits))
            {
                (ulong mask, int shift) = slot switch
                {
                    EquipmentSlot.Body => (0x0000_0000_0000_FFFFUL, 0),
                    EquipmentSlot.Legs => (0x0000_0000_00FF_0000UL, 16),
                    EquipmentSlot.Hands => (0x0000_0000_FF00_0000UL, 24),
                    EquipmentSlot.Feet => (0x0000_00FF_0000_0000UL, 32),
                    EquipmentSlot.Head => (0xFFFF_FF00_0000_0000UL, 40),
                    _ => (0UL, 0)
                };
                if (mask != 0UL)
                {
                    // Support both Penumbra's pre-shifted 64-bit EqpEntry and unshifted slot-local values
                    ulong shifted = ((modBits & mask) == 0UL && modBits > 0UL && modBits <= (mask >> shift))
                        ? (modBits << shift)
                        : (modBits & mask);
                    raw = (raw & ~mask) | (shifted & mask);
                }
            }
            return (EqpFlags)raw;
        }
        return EqpFlags.None;
    }

    public bool DoesBodyHideHead(CharacterState state)
    {
        var body = GetSlotEntry(state, EquipmentSlot.Body);
        return body.HasFlag(EqpFlags.BodyEnabled) && !body.HasFlag(EqpFlags.BodyShowHead);
    }

    public bool DoesBodyHideHands(CharacterState state)
    {
        var body = GetSlotEntry(state, EquipmentSlot.Body);
        return body.HasFlag(EqpFlags.BodyEnabled) && !body.HasFlag(EqpFlags.BodyShowHand);
    }

    public bool DoesBodyHideLegs(CharacterState state)
    {
        var body = GetSlotEntry(state, EquipmentSlot.Body);
        return body.HasFlag(EqpFlags.BodyEnabled) && !body.HasFlag(EqpFlags.BodyShowLeg);
    }

    public bool DoesLegsHideFeet(CharacterState state)
    {
        if (DoesBodyHideLegs(state))
            return false;

        var legs = GetSlotEntry(state, EquipmentSlot.Legs);
        return legs.HasFlag(EqpFlags.LegsEnabled) && !legs.HasFlag(EqpFlags.LegsShowFoot);
    }

    /// <summary>
    /// Returns true if equipped Body or Legs gear hides the character's Tail (e.g. bulky robes/costumes).
    /// </summary>
    public bool DoesEquipmentHideTail(CharacterState state)
    {
        var body = GetSlotEntry(state, EquipmentSlot.Body);
        if (body.HasFlag(EqpFlags.BodyEnabled) && !body.HasFlag(EqpFlags.BodyShowTail))
            return true;

        if (!DoesBodyHideLegs(state))
        {
            var legs = GetSlotEntry(state, EquipmentSlot.Legs);
            if (legs.HasFlag(EqpFlags.LegsEnabled) && !legs.HasFlag(EqpFlags.LegsShowTail))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Effective Head EQP flags: uses Body's built-in hood flags when Body hides Head (e.g. Cowls),
    /// otherwise uses the equipped Head item's flags.
    /// </summary>
    private EqpFlags GetEffectiveHeadEntry(CharacterState state)
    {
        if (DoesBodyHideHead(state))
            return GetSlotEntry(state, EquipmentSlot.Body);

        return GetSlotEntry(state, EquipmentSlot.Head);
    }

    /// <summary>
    /// Returns true if the equipped Head item (or hooded Body cowl) completely encloses the face
    /// (HeadShowHead == 0, e.g. Abyssos Helm, Iron Celata, Moogle/Toad mascot heads) and should hide the Face mesh.
    /// </summary>
    public bool DoesHeadHideFace(CharacterState state)
    {
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return false;

        return !head.HasFlag(EqpFlags.HeadShowHead);
    }

    /// <summary>
    /// Returns true if the equipped Head item (or hooded Body cowl) hides the entire Hair mesh.
    /// </summary>
    public bool DoesHeadHideHair(CharacterState state)
    {
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return false;

        return head.HasFlag(EqpFlags.HeadHideHair) && !head.HasFlag(EqpFlags.HeadShowHairOverride);
    }

    /// <summary>
    /// Returns true if the equipped Head item (or hooded Body cowl) hides Viera separate Ear (zear) meshes.
    /// </summary>
    public bool DoesHeadHideVieraEars(CharacterState state)
    {
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return false;

        return !head.HasFlag(EqpFlags.HeadShowEarViera);
    }

    /// <summary>
    /// Returns active hair shape keys (e.g. shp_hib to flatten hair crown cleanly beneath hats/hoods).
    /// </summary>
    public HashSet<string> GetActiveShapesForHair(CharacterState state)
    {
        var shapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return shapes;

        if (head.HasFlag(EqpFlags.HeadHideScalp) || (head.HasFlag(EqpFlags.HeadHideHair) && head.HasFlag(EqpFlags.HeadShowHairOverride)))
            shapes.Add("shp_hib");

        return shapes;
    }

    /// <summary>
    /// Returns Hair submesh attributes to hide under hats/hoods:
    /// - atr_kam when HeadHideScalp is set (hides upper hair crown beneath hats while keeping bangs/sides!)
    ///   or when HeadHideHair + HeadShowHairOverride leaves only bangs visible inside hoods
    /// - atr_top on Miqo'te (and Hrothgar) when HeadShowEarMiqote == 0 (hides outer furry ear geometry)
    /// </summary>
    public HashSet<string> GetHiddenAttributesForHair(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return hidden;

        if (head.HasFlag(EqpFlags.HeadHideScalp) || (head.HasFlag(EqpFlags.HeadHideHair) && head.HasFlag(EqpFlags.HeadShowHairOverride)))
            hidden.Add("atr_kam");

        if (IsMiqoteOrHrothgar(state.Clan) && !head.HasFlag(EqpFlags.HeadShowEarMiqote))
            hidden.Add("atr_top");

        return hidden;
    }

    /// <summary>
    /// Returns Face submesh attributes to hide under hats/helmets:
    /// - atr_top on Miqo'te / Hrothgar when HeadShowEarMiqote == 0 (hides inner skin ear flaps!)
    /// - atr_mim on Hyur / Elezen / Lalafell / Roegadyn when HeadShowEarHuman == 0
    /// - atr_hrn on Au Ra when HeadShowEarAuRa == 0
    /// </summary>
    public HashSet<string> GetHiddenAttributesForFace(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var head = GetEffectiveHeadEntry(state);
        if (!head.HasFlag(EqpFlags.HeadEnabled))
            return hidden;

        if (IsMiqoteOrHrothgar(state.Clan))
        {
            if (!head.HasFlag(EqpFlags.HeadShowEarMiqote))
                hidden.Add("atr_top");
        }
        else if (IsAuRa(state.Clan))
        {
            if (!head.HasFlag(EqpFlags.HeadShowEarAuRa))
                hidden.Add("atr_hrn");
        }
        else if (!PathResolver.HasVieraEars(state.Clan))
        {
            if (!head.HasFlag(EqpFlags.HeadShowEarHuman))
                hidden.Add("atr_mim");
        }

        return hidden;
    }

    /// <summary>
    /// Computes hidden submesh attributes for the Legs (Pants) slot from Feet/Body EQP and racial tail visibility.
    /// </summary>
    public HashSet<string> GetHiddenAttributesForLegs(CharacterState state, bool tailVisible)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!DoesLegsHideFeet(state) && !DoesLegsHideFeetCuff(state))
        {
            var feet = GetSlotEntry(state, EquipmentSlot.Feet);
            byte feetByte = (byte)(((ulong)feet >> 32) & 0xFF);
            if ((feetByte & 0x01) != 0)
            {
                // 0x03 (Emperor's New Boots / sandals) & 0x0B (shoes) hide nothing;
                // 0x0D (mid-calf boots) hides atr_sne (shin); 0x0F (knee/thigh-high boots) hides atr_sne + atr_hiz (knee).
                if ((feetByte & 0x04) != 0)
                    hidden.Add("atr_sne");
                if ((feetByte & 0x06) == 0x06)
                    hidden.Add("atr_hiz");
            }
        }

        var body = GetSlotEntry(state, EquipmentSlot.Body);
        if (body.HasFlag(EqpFlags.BodyEnabled))
        {
            if (body.HasFlag(EqpFlags.BodyHideWaist))
                hidden.Add("atr_kod");
            if (body.HasFlag(EqpFlags.BodyHideThighs))
                hidden.Add("atr_hiz");
        }

        ApplyTailVariantAttributes(hidden, tailVisible);
        return hidden;
    }

    /// <summary>
    /// Computes hidden submesh attributes for the Body (Top) slot from Hands/Head EQP and racial tail visibility.
    /// Note FFXIV Body attribute geometry:
    /// - atr_hij = forearm / lower sleeve (elbow-to-wrist) -> hidden by mid-forearm (0x0D) and long (0x0F) gauntlets
    /// - atr_ude = upper arm / elbow (shoulder-to-elbow)   -> hidden ONLY by full-arm (0x0F) gauntlets
    /// </summary>
    public HashSet<string> GetHiddenAttributesForBody(CharacterState state, bool tailVisible)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (!DoesBodyHideHands(state) && !DoesBodyHideHandsCuff(state))
        {
            var hands = GetSlotEntry(state, EquipmentSlot.Hands);
            byte handsByte = (byte)(((ulong)hands >> 24) & 0xFF);
            if ((handsByte & 0x01) != 0)
            {
                // 0x03/0x73/0x13/0x0B (short/wrist gloves) hide nothing;
                // 0x0D (mid-forearm gauntlets) hides atr_hij (forearm) while keeping atr_ude (upper arm);
                // 0x0F (full elbow-to-bicep gauntlets) hides both atr_hij and atr_ude.
                if ((handsByte & 0x04) != 0)
                    hidden.Add("atr_hij");
                if ((handsByte & 0x06) == 0x06)
                    hidden.Add("atr_ude");
            }
        }

        var head = GetEffectiveHeadEntry(state);
        if (head.HasFlag(EqpFlags.HeadEnabled) && head.HasFlag(EqpFlags.HeadHideNeck))
            hidden.Add("atr_nek");

        ApplyTailVariantAttributes(hidden, tailVisible);
        return hidden;
    }

    private bool DoesBodyHideHandsCuff(CharacterState state)
    {
        var body = GetSlotEntry(state, EquipmentSlot.Body);
        if (!body.HasFlag(EqpFlags.BodyEnabled))
            return false;

        var hands = GetSlotEntry(state, EquipmentSlot.Hands);
        byte handsByte = (byte)(((ulong)hands >> 24) & 0xFF);
        if ((handsByte & 0x01) == 0)
            return false;

        bool isLongGloves = (handsByte & 0x06) == 0x06;
        bool isMedGloves = !isLongGloves && (handsByte & 0x04) != 0;

        if (isLongGloves)
            return body.HasFlag(EqpFlags.BodyHideGlovesL);
        if (isMedGloves)
            return body.HasFlag(EqpFlags.BodyHideGlovesM) || body.HasFlag(EqpFlags.BodyHideGloveCuffs);
        return body.HasFlag(EqpFlags.BodyHideGlovesS) || body.HasFlag(EqpFlags.BodyHideGloveCuffs);
    }

    private bool DoesLegsHideFeetCuff(CharacterState state)
    {
        if (DoesBodyHideLegs(state))
            return false;

        var legs = GetSlotEntry(state, EquipmentSlot.Legs);
        if (!legs.HasFlag(EqpFlags.LegsEnabled))
            return false;

        var feet = GetSlotEntry(state, EquipmentSlot.Feet);
        byte feetByte = (byte)(((ulong)feet >> 32) & 0xFF);
        if ((feetByte & 0x01) == 0)
            return false;

        bool isLongBoots = (feetByte & 0x06) == 0x06;
        bool isMedBoots = !isLongBoots && (feetByte & 0x04) != 0;

        if (isLongBoots)
            return false;
        if (isMedBoots)
            return legs.HasFlag(EqpFlags.LegsHideBootsM);
        return legs.HasFlag(EqpFlags.LegsHideBootsS) || legs.HasFlag(EqpFlags.LegsHideBootsM);
    }

    public HashSet<string> GetHiddenAttributesForHands(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (DoesBodyHideHandsCuff(state))
            hidden.Add("atr_arm");
        return hidden;
    }

    public HashSet<string> GetHiddenAttributesForFeet(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!DoesBodyHideLegs(state))
        {
            var legs = GetSlotEntry(state, EquipmentSlot.Legs);
            if (legs.HasFlag(EqpFlags.LegsEnabled) && legs.HasFlag(EqpFlags.LegsHideKneePads))
                hidden.Add("atr_lpd");
            if (DoesLegsHideFeetCuff(state))
                hidden.Add("atr_leg");
        }
        return hidden;
    }

    public HashSet<string> GetHiddenAttributesForHead(CharacterState state, bool tailVisible)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ApplyTailVariantAttributes(hidden, tailVisible);
        return hidden;
    }

    /// <summary>
    /// Computes active overlapping-gear morph target shapes (e.g. tucking sleeves into gloves or pants into boots).
    /// </summary>
    public HashSet<string> GetActiveShapesForEquipment(CharacterState state, EquipmentSlot slot)
    {
        var shapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        switch (slot)
        {
            case EquipmentSlot.Body:
                if (!DoesBodyHideHands(state) && !DoesBodyHideHandsCuff(state))
                {
                    var hands = GetSlotEntry(state, EquipmentSlot.Hands);
                    byte handsByte = (byte)(((ulong)hands >> 24) & 0xFF);
                    if ((handsByte & 0x01) != 0)
                    {
                        if ((handsByte & 0x04) != 0) shapes.Add("shp_hij");
                        if ((handsByte & 0x06) == 0x06) shapes.Add("shp_ude");
                    }
                }
                var head = GetEffectiveHeadEntry(state);
                if (head.HasFlag(EqpFlags.HeadEnabled) && head.HasFlag(EqpFlags.HeadHideNeck))
                    shapes.Add("shp_nek");
                break;

            case EquipmentSlot.Legs:
                if (!DoesLegsHideFeet(state) && !DoesLegsHideFeetCuff(state))
                {
                    var feet = GetSlotEntry(state, EquipmentSlot.Feet);
                    byte feetByte = (byte)(((ulong)feet >> 32) & 0xFF);
                    if ((feetByte & 0x01) != 0)
                    {
                        if ((feetByte & 0x04) != 0) shapes.Add("shp_sne");
                        if ((feetByte & 0x06) == 0x06) shapes.Add("shp_hiz");
                    }
                }
                break;

            case EquipmentSlot.Hands:
                if (DoesBodyHideHandsCuff(state))
                    shapes.Add("shp_arm");
                break;

            case EquipmentSlot.Feet:
                if (DoesLegsHideFeetCuff(state))
                    shapes.Add("shp_leg");
                break;
        }
        return shapes;
    }

    /// <summary>
    /// FFXIV racial tail-hole switching on Pants/Tops:
    /// - atr_tls (Tail Show): visible ONLY when the character has a visible tail (tail-hole rim / cutaway)
    /// - atr_tlh (Tail Hide): visible ONLY when the character has NO visible tail (solid cover over tail hole)
    /// </summary>
    private static void ApplyTailVariantAttributes(HashSet<string> hidden, bool tailVisible)
    {
        if (tailVisible)
            hidden.Add("atr_tlh");
        else
            hidden.Add("atr_tls");
    }

    private static bool IsMiqoteOrHrothgar(XivClan clan) => clan is
        XivClan.SeekerOfTheSun or XivClan.KeeperOfTheMoon or
        XivClan.Helions or XivClan.TheLost;

    private static bool IsAuRa(XivClan clan) => clan is XivClan.Raen or XivClan.Xaela;
}
