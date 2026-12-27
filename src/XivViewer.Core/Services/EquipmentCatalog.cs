using Lumina.Data.Files;
using Lumina.Excel.Sheets;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Read-only catalog of all wearable FFXIV equipment (Head, Body, Hands, Legs, Feet),
/// official Dyes (Stain sheet), and IMC material variant resolution.
/// </summary>
public sealed class EquipmentCatalog
{
    private readonly GameDataService _data;
    private readonly Dictionary<EquipmentSlot, List<EquipmentItem>> _itemsBySlot = new()
    {
        [EquipmentSlot.Head] = new(),
        [EquipmentSlot.Body] = new(),
        [EquipmentSlot.Hands] = new(),
        [EquipmentSlot.Legs] = new(),
        [EquipmentSlot.Feet] = new()
    };

    private readonly List<StainInfo> _dyes = new();
    private readonly Dictionary<uint, StainInfo> _dyesById = new();
    private readonly Dictionary<ushort, ImcFile?> _imcCache = new();
    private bool _loaded;

    public EquipmentCatalog(GameDataService data)
    {
        _data = data;
    }

    public void EnsureLoaded()
    {
        if (_loaded)
            return;

        LoadStains();
        LoadItems();
        _loaded = true;
    }

    public int GetItemCount(EquipmentSlot slot)
    {
        EnsureLoaded();
        return _itemsBySlot[slot].Count;
    }

    public int GetCompatibleItemCount(EquipmentSlot slot, XivClan clan, XivGender gender)
    {
        EnsureLoaded();
        int count = 0;
        foreach (var item in _itemsBySlot[slot])
            if (item.CanBeEquippedBy(clan, gender)) count++;
        return count;
    }

    public List<EquipmentItem> SearchItems(
        EquipmentSlot slot,
        string? query,
        int maxResults = 80,
        XivClan? filterClan = null,
        XivGender? filterGender = null,
        bool onlyCompatible = true)
    {
        EnsureLoaded();
        var list = _itemsBySlot[slot];
        bool applyFilter = onlyCompatible && filterClan.HasValue && filterGender.HasValue;

        if (string.IsNullOrWhiteSpace(query))
        {
            if (!applyFilter)
                return list.Take(maxResults).ToList();

            var res = new List<EquipmentItem>(maxResults);
            foreach (var item in list)
            {
                if (item.CanBeEquippedBy(filterClan!.Value, filterGender!.Value))
                {
                    res.Add(item);
                    if (res.Count >= maxResults) break;
                }
            }
            return res;
        }

        var q = query.Trim();
        var startsWith = new List<EquipmentItem>();
        var contains = new List<EquipmentItem>();

        foreach (var item in list)
        {
            if (applyFilter && !item.CanBeEquippedBy(filterClan!.Value, filterGender!.Value))
                continue;

            if (item.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                startsWith.Add(item);
            else if (item.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                contains.Add(item);
        }

        startsWith.AddRange(contains);
        return startsWith.Take(maxResults).ToList();
    }

    public List<StainInfo> GetAllDyes()
    {
        EnsureLoaded();
        return _dyes;
    }

    public StainInfo? GetDyeById(uint dyeId)
    {
        if (dyeId == 0)
            return null;

        EnsureLoaded();
        return _dyesById.TryGetValue(dyeId, out var stain) ? stain : null;
    }

    /// <summary>
    /// Resolves an equipment item's IMC MaterialId (v0001, v0002, ...) and 10-bit AttributeMask
    /// (controlling atr_mv/tv/gv/dv/sv_a..j submesh visibility) for its slot and variant.
    /// </summary>
    public (int MaterialVariant, ushort AttributeMask) ResolveVariantInfo(ushort modelId, EquipmentSlot slot, ushort variantId)
    {
        if (modelId == 0)
            return (1, 0x03FF);

        if (!_imcCache.TryGetValue(modelId, out var imc))
        {
            string imcPath = $"chara/equipment/e{modelId:D4}/e{modelId:D4}.imc";
            imc = _data.FileExists(imcPath) ? _data.GetFile<ImcFile>(imcPath) : null;
            _imcCache[modelId] = imc;
        }

        if (imc is null)
            return (Math.Max(1, (int)variantId), 0x03FF);

        try
        {
            var part = imc.GetPart(slot.ToImcPartIndex());
            var def = part.DefaultVariant;
            if (part.Variants is { Length: > 0 })
            {
                // IMC variants are 1-based in Item.ModelMain (variantId 1 -> index 0)
                int idx = variantId > 0 ? variantId - 1 : 0;
                if (idx >= part.Variants.Length)
                    idx = 0;

                var entry = part.Variants[idx];
                bool entryValid = entry.MaterialId > 0 || entry.AttributeMask != 0;
                int matId = entry.MaterialId > 0
                    ? entry.MaterialId
                    : (def.MaterialId > 0 ? def.MaterialId : 1);
                ushort attrMask = entryValid ? entry.AttributeMask : def.AttributeMask;
                return (matId, attrMask);
            }

            return (def.MaterialId > 0 ? def.MaterialId : 1, def.AttributeMask != 0 ? def.AttributeMask : (ushort)0x03FF);
        }
        catch
        {
            // Fall back safely to v0001 + all attributes visible
        }

        return (1, 0x03FF);
    }

    public int ResolveMaterialVariant(ushort modelId, EquipmentSlot slot, ushort variantId)
        => ResolveVariantInfo(modelId, slot, variantId).MaterialVariant;

    private void LoadStains()
    {
        _dyes.Clear();
        _dyesById.Clear();

        var none = new StainInfo(0, "Sem Tintura", new RgbaColor(0, 0, 0, 0), 0, 0, false);
        _dyes.Add(none);
        _dyesById[0] = none;

        var sheet = _data.GetExcelSheet<Stain>();
        if (sheet is null)
            return;

        var rawDyes = new List<StainInfo>();
        foreach (var row in sheet)
        {
            if (row.RowId == 0)
                continue;

            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            byte r = (byte)((row.Color >> 16) & 0xFF);
            byte g = (byte)((row.Color >> 8) & 0xFF);
            byte b = (byte)(row.Color & 0xFF);

            var stain = new StainInfo(
                row.RowId,
                name,
                new RgbaColor(r, g, b, 255),
                row.Shade,
                row.SubOrder,
                row.IsMetallic);

            rawDyes.Add(stain);
            _dyesById[stain.Id] = stain;
        }

        // Order cleanly like FFXIV's Dye menu (by Shade group, then SubOrder, then RowId)
        rawDyes.Sort((a, b) =>
        {
            int cmp = a.Shade.CompareTo(b.Shade);
            if (cmp != 0) return cmp;
            cmp = a.SubOrder.CompareTo(b.SubOrder);
            return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
        });

        _dyes.AddRange(rawDyes);
    }

    private void LoadItems()
    {
        foreach (var list in _itemsBySlot.Values)
            list.Clear();

        var sheet = _data.GetExcelSheet<Item>();
        if (sheet is null)
            return;

        foreach (var row in sheet)
        {
            if (row.ModelMain == 0)
                continue;

            var slot = MapSlotCategory(row.EquipSlotCategory.RowId);
            if (slot is null)
                continue;

            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            ushort modelId = (ushort)(row.ModelMain & 0xFFFF);
            ushort variantId = (ushort)((row.ModelMain >> 16) & 0xFFFF);
            if (modelId == 0)
                continue;

            var (allowedFlags, restrLabel) = ResolveRestriction(row.EquipRestriction.ValueNullable);

            _itemsBySlot[slot.Value].Add(new EquipmentItem(
                row.RowId,
                name,
                row.Icon,
                slot.Value,
                modelId,
                variantId,
                row.DyeCount,
                row.LevelEquip,
                allowedFlags,
                restrLabel));
        }

        // Sort alphabetically for clean browsing
        foreach (var list in _itemsBySlot.Values)
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static (EquipRestrictionFlags Flags, string Label) ResolveRestriction(EquipRaceCategory? erc)
    {
        if (erc is null || erc.Value.RowId == 0)
            return (EquipRestrictionFlags.Unrestricted, string.Empty);

        var c = erc.Value;
        EquipRestrictionFlags flags = EquipRestrictionFlags.None;
        if (c.Hyur) flags |= EquipRestrictionFlags.Hyur;
        if (c.Elezen) flags |= EquipRestrictionFlags.Elezen;
        if (c.Lalafell) flags |= EquipRestrictionFlags.Lalafell;
        if (c.Miqote) flags |= EquipRestrictionFlags.Miqote;
        if (c.Roegadyn) flags |= EquipRestrictionFlags.Roegadyn;
        if (c.AuRa) flags |= EquipRestrictionFlags.AuRa;
        if (c.Hrothgar) flags |= EquipRestrictionFlags.Hrothgar;
        if (c.Viera) flags |= EquipRestrictionFlags.Viera;
        if (c.Male) flags |= EquipRestrictionFlags.Male;
        if (c.Female) flags |= EquipRestrictionFlags.Female;

        if (flags == EquipRestrictionFlags.None || flags == EquipRestrictionFlags.Unrestricted)
            return (EquipRestrictionFlags.Unrestricted, string.Empty);

        var races = new List<string>(2);
        if ((flags & EquipRestrictionFlags.AllRaces) != EquipRestrictionFlags.AllRaces)
        {
            if (c.Hyur) races.Add("Hyur");
            if (c.Elezen) races.Add("Elezen");
            if (c.Lalafell) races.Add("Lalafell");
            if (c.Miqote) races.Add("Miqo'te");
            if (c.Roegadyn) races.Add("Roegadyn");
            if (c.AuRa) races.Add("Au Ra");
            if (c.Hrothgar) races.Add("Hrothgar");
            if (c.Viera) races.Add("Viera");
        }

        string genderStr = (c.Male, c.Female) switch
        {
            (true, false) => races.Count == 0 ? "Apenas Masculino" : "Masc.",
            (false, true) => races.Count == 0 ? "Apenas Feminino" : "Fem.",
            _ => string.Empty
        };

        string label = races.Count > 0 && !string.IsNullOrEmpty(genderStr)
            ? $"{string.Join("/", races)} {genderStr}"
            : races.Count > 0
                ? string.Join("/", races)
                : genderStr;

        return (flags, label);
    }

    private static EquipmentSlot? MapSlotCategory(uint equipSlotCategoryId) => equipSlotCategoryId switch
    {
        3 => EquipmentSlot.Head,
        4 or 15 or 16 or 19 or 20 or 21 => EquipmentSlot.Body,
        5 => EquipmentSlot.Hands,
        7 or 18 => EquipmentSlot.Legs,
        8 => EquipmentSlot.Feet,
        _ => null
    };
}
