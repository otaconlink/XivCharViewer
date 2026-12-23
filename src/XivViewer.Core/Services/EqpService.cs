using Lumina.Data;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Reads FFXIV's chara/xls/equipmentparameter/equipmentparameter.eqp (Read-Only)
/// to determine which body/pants/sleeve/hair submesh attributes (atr_sne, atr_hiz, atr_ude, atr_hij, etc.)
/// should be hidden by overlapping boots, gloves, and helmets to prevent clipping.
/// </summary>
public sealed class EqpService
{
    private readonly byte[] _eqpData;
    private readonly ulong _blockMask;

    public EqpService(GameDataService data)
    {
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

    /// <summary>
    /// Computes which submesh attribute names (e.g. atr_sne, atr_hiz) should be hidden on the Pants (Legs) slot
    /// based on the currently equipped Boots (Feet).
    /// </summary>
    public HashSet<string> GetHiddenAttributesForLegs(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (state.Equipment.TryGetValue(EquipmentSlot.Feet, out var feetState) && feetState.Item is not null)
        {
            ulong eqp = GetRawEntry(feetState.Item.ModelId);
            byte feetByte = (byte)((eqp >> 32) & 0xFF); // Byte 4 = Feet flags

            // Bit 2 (0x04): tall/mid boots hide lower leg / shin (atr_sne)
            if ((feetByte & 0x04) != 0)
                hidden.Add("atr_sne");

            // Bits 1+2 (0x06): knee/thigh-high boots also hide knee / lower thigh (atr_hiz)
            if ((feetByte & 0x06) == 0x06)
                hidden.Add("atr_hiz");
        }

        return hidden;
    }

    /// <summary>
    /// Computes which submesh attribute names (e.g. atr_ude, atr_hij) should be hidden on the Top (Body) slot
    /// based on the currently equipped Gloves (Hands).
    /// Verified against FFXIV EQP Byte 3:
    ///   bit 0 (0x01) = HandsEnabled
    ///   bit 3 (0x08) = Hide Forearm (atr_ude)
    ///   bit 2 (0x04) = Hide Elbow (atr_hij)
    /// </summary>
    public HashSet<string> GetHiddenAttributesForBody(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (state.Equipment.TryGetValue(EquipmentSlot.Hands, out var handsState) && handsState.Item is not null)
        {
            ulong eqp = GetRawEntry(handsState.Item.ModelId);
            byte handsByte = (byte)((eqp >> 24) & 0xFF); // Byte 3 = Hands flags

            if ((handsByte & 0x01) != 0)
            {
                if ((handsByte & 0x08) != 0)
                    hidden.Add("atr_ude");

                if ((handsByte & 0x04) != 0)
                    hidden.Add("atr_hij");
            }
        }

        return hidden;
    }

    /// <summary>
    /// Returns true if the currently equipped Head item (full helmet / hood) hides the character's entire hair mesh.
    /// </summary>
    public bool DoesHeadHideHair(CharacterState state)
    {
        if (!state.Equipment.TryGetValue(EquipmentSlot.Head, out var headState) || headState.Item is null)
            return false;

        ulong eqp = GetRawEntry(headState.Item.ModelId);
        byte headByte = (byte)((eqp >> 40) & 0xFF); // Byte 5 = Head visibility flags

        // Bit 7 (0x80): 1 = Show Hair, 0 = Hide Hair (full closed helmets like Iron Celata)
        return headByte != 0 && (headByte & 0x80) == 0;
    }

    /// <summary>
    /// Returns hair submesh attributes to hide when wearing open hats/caps (e.g. atr_tv_*).
    /// </summary>
    public HashSet<string> GetHiddenAttributesForHair(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!state.Equipment.TryGetValue(EquipmentSlot.Head, out var headState) || headState.Item is null)
            return hidden;

        ulong eqp = GetRawEntry(headState.Item.ModelId);
        byte headByte = (byte)((eqp >> 40) & 0xFF);

        // Bit 6 (0x40): 0 = Hide crown/top hair pieces under hats
        if (headByte != 0 && (headByte & 0x40) == 0)
        {
            hidden.Add("atr_tv_a");
            hidden.Add("atr_tv_b");
            hidden.Add("atr_tv_c");
            hidden.Add("atr_tv_d");
            hidden.Add("atr_tv_e");
            hidden.Add("atr_tv_f");
        }

        return hidden;
    }
}
