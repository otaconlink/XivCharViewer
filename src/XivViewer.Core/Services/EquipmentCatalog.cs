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
    private readonly List<FacewearItem> _facewear = new();
    private readonly Dictionary<ushort, FacewearItem> _facewearById = new();
    private readonly Dictionary<(EquipmentSlot Slot, uint ItemId), EquipmentItem> _itemsById = new();
    private readonly List<EquipmentSet> _sets = new();
    private readonly Dictionary<ushort, ImcFile?> _imcCache = new();
    private bool _loaded;

    public void ClearImcCache() => _imcCache.Clear();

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
        BuildEquipmentSets();
        LoadFacewear();
        _loaded = true;
    }

    public int GetSetCount()
    {
        EnsureLoaded();
        return _sets.Count;
    }

    public int GetCompatibleSetCount(XivClan clan, XivGender gender)
    {
        EnsureLoaded();
        int count = 0;
        foreach (var set in _sets)
            if (set.CanBeEquippedBy(clan, gender)) count++;
        return count;
    }

    public List<EquipmentSet> SearchSets(
        string? query,
        int maxResults = 80,
        XivClan? filterClan = null,
        XivGender? filterGender = null,
        bool onlyCompatible = true)
    {
        EnsureLoaded();
        bool applyFilter = onlyCompatible && filterClan.HasValue && filterGender.HasValue;

        if (string.IsNullOrWhiteSpace(query))
        {
            if (!applyFilter)
                return _sets.Take(maxResults).ToList();

            var res = new List<EquipmentSet>(maxResults);
            foreach (var s in _sets)
            {
                if (s.CanBeEquippedBy(filterClan!.Value, filterGender!.Value))
                {
                    res.Add(s);
                    if (res.Count >= maxResults) break;
                }
            }
            return res;
        }

        string q = query.Trim();
        var startsWith = new List<EquipmentSet>();
        var contains = new List<EquipmentSet>();
        var pieceMatches = new List<EquipmentSet>();

        foreach (var set in _sets)
        {
            if (applyFilter && !set.CanBeEquippedBy(filterClan!.Value, filterGender!.Value))
                continue;

            if (set.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                startsWith.Add(set);
            else if (set.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                contains.Add(set);
            else if (set.Pieces.Values.Any(p => p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)))
                pieceMatches.Add(set);
        }

        startsWith.AddRange(contains);
        startsWith.AddRange(pieceMatches);
        return startsWith.Take(maxResults).ToList();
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

    public EquipmentItem? GetItemById(EquipmentSlot slot, uint itemId)
    {
        if (itemId == 0)
            return null;

        EnsureLoaded();
        return _itemsById.TryGetValue((slot, itemId), out var item) ? item : null;
    }

    public List<EquipmentItem> GetItemsByModel(ushort modelId, EquipmentSlot slot)
    {
        EnsureLoaded();
        var list = new List<EquipmentItem>();
        if (modelId == 0)
            return list;

        foreach (var item in _itemsBySlot[slot])
        {
            if (item.ModelId == modelId)
                list.Add(item);
        }
        list.Sort((a, b) => a.VariantId.CompareTo(b.VariantId));
        return list;
    }

    public int GetFacewearCount()
    {
        EnsureLoaded();
        return _facewear.Count;
    }

    public FacewearItem? GetFacewearById(ushort glassesId)
    {
        if (glassesId == 0)
            return null;

        EnsureLoaded();
        return _facewearById.TryGetValue(glassesId, out var fw) ? fw : null;
    }

    public List<FacewearItem> SearchFacewear(string? query, int maxResults = 60)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(query))
            return _facewear.Take(maxResults).ToList();

        var q = query.Trim();
        var startsWith = new List<FacewearItem>(maxResults);
        var contains = new List<FacewearItem>(maxResults);
        foreach (var fw in _facewear)
        {
            if (fw.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                startsWith.Add(fw);
            else if (fw.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                contains.Add(fw);
        }
        startsWith.AddRange(contains);
        return startsWith.Take(maxResults).ToList();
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

        int resolvedMat = Math.Max(1, (int)variantId);
        ushort resolvedMask = 0x03FF;

        if (imc is not null)
        {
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
                    resolvedMat = entry.MaterialId > 0
                        ? entry.MaterialId
                        : (def.MaterialId > 0 ? def.MaterialId : 1);
                    resolvedMask = entryValid ? entry.AttributeMask : def.AttributeMask;
                }
                else
                {
                    resolvedMat = def.MaterialId > 0 ? def.MaterialId : 1;
                    resolvedMask = def.AttributeMask != 0 ? def.AttributeMask : (ushort)0x03FF;
                }
            }
            catch
            {
                resolvedMat = 1;
                resolvedMask = 0x03FF;
            }
        }

        // Apply active Penumbra IMC option group / manipulation override (e.g. clothing toggles for atr_tv_a..j)
        if (_data.TryGetImcOverride(modelId, slot, variantId, out var imcOv))
        {
            resolvedMask = imcOv.AttributeMask;
            if (!imcOv.OnlyAttributes && imcOv.MaterialId > 0)
                resolvedMat = imcOv.MaterialId;
        }

        return (resolvedMat, resolvedMask);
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

            var eqItem = new EquipmentItem(
                row.RowId,
                name,
                row.Icon,
                slot.Value,
                modelId,
                variantId,
                row.DyeCount,
                row.LevelEquip,
                allowedFlags,
                restrLabel);
            _itemsBySlot[slot.Value].Add(eqItem);
            _itemsById[(slot.Value, row.RowId)] = eqItem;
        }

        // Sort alphabetically for clean browsing
        foreach (var list in _itemsBySlot.Values)
            list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] RoleSuffixes =
    [
        "of Fending", "of Maiming", "of Striking", "of Scouting",
        "of Aiming", "of Casting", "of Healing", "of Slaying",
        "of Gathering", "of Crafting"
    ];

    private void BuildEquipmentSets()
    {
        _sets.Clear();

        // Group items by (ModelId, VariantId, RoleSuffix, AllowedTargets) so each role & visual armor set forms one clean outfit
        var groups = new Dictionary<(ushort ModelId, ushort VariantId, string Role, EquipRestrictionFlags Targets), Dictionary<EquipmentSlot, EquipmentItem>>();

        foreach (var (slot, items) in _itemsBySlot)
        {
            foreach (var item in items)
            {
                if (item.ModelId == 0) continue;
                string role = ExtractRoleSuffix(item.Name);
                var key = (item.ModelId, item.VariantId, role, item.AllowedTargets);

                if (!groups.TryGetValue(key, out var slotMap))
                {
                    slotMap = new Dictionary<EquipmentSlot, EquipmentItem>();
                    groups[key] = slotMap;
                }

                // Prefer items with more dye channels (e.g. Augmented / 2-channel dyeable versions) and cleaner names
                if (!slotMap.TryGetValue(slot, out var existing) || IsBetterSetRepresentative(item, existing))
                    slotMap[slot] = item;
            }
        }

        var usedNames = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var (key, slotMap) in groups)
        {
            // Complete/partial sets need at least 2 distinct equipment slots (e.g. Body + Legs + Feet or full 5-piece set)
            if (slotMap.Count < 2)
                continue;

            string baseName = DeriveSetName(slotMap.Values, key.Role);
            if (string.IsNullOrWhiteSpace(baseName))
                continue;

            // Disambiguate rare duplicate set names (e.g. different color variants sharing a prefix)
            string finalName = baseName;
            if (usedNames.TryGetValue(baseName, out int dupCount))
            {
                usedNames[baseName] = dupCount + 1;
                finalName = $"{baseName} (v{key.VariantId})";
            }
            else
            {
                usedNames[baseName] = 1;
            }

            var rep = slotMap.TryGetValue(EquipmentSlot.Body, out var body)
                ? body
                : slotMap.Values.First();

            _sets.Add(new EquipmentSet(
                finalName,
                rep.IconId,
                key.ModelId,
                key.VariantId,
                rep.EquipLevel,
                rep.AllowedTargets,
                rep.RestrictionLabel,
                slotMap));
        }

        _sets.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
    }

    private static string ExtractRoleSuffix(string itemName)
    {
        foreach (string suffix in RoleSuffixes)
        {
            if (itemName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return suffix;
        }
        return string.Empty;
    }

    private static bool IsBetterSetRepresentative(EquipmentItem candidate, EquipmentItem existing)
    {
        if (candidate.DyeCount != existing.DyeCount)
            return candidate.DyeCount > existing.DyeCount;
        // Prefer standard set piece over "Replica " when dye count is equal, otherwise prefer shorter clean name
        bool candRep = candidate.Name.StartsWith("Replica ", StringComparison.OrdinalIgnoreCase);
        bool exRep = existing.Name.StartsWith("Replica ", StringComparison.OrdinalIgnoreCase);
        if (candRep != exRep)
            return !candRep;
        if (candidate.Name.Length != existing.Name.Length)
            return candidate.Name.Length < existing.Name.Length;
        return candidate.ItemId > existing.ItemId;
    }

    private static string DeriveSetName(IEnumerable<EquipmentItem> pieces, string roleSuffix)
    {
        var stripped = pieces
            .Select(p => StripRoleSuffix(p.Name, roleSuffix))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        if (stripped.Count == 0)
            return string.Empty;

        // Longest common word prefix across the pieces of the set
        var firstWords = stripped[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int commonLen = firstWords.Length;

        for (int i = 1; i < stripped.Count; i++)
        {
            var words = stripped[i].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            int max = Math.Min(commonLen, words.Length);
            int match = 0;
            while (match < max && firstWords[match].Equals(words[match], StringComparison.OrdinalIgnoreCase))
                match++;
            commonLen = match;
        }

        // Trim trailing connector words ("of", "the", "de", "-")
        while (commonLen > 1 && IsTrailingConnector(firstWords[commonLen - 1]))
            commonLen--;

        string prefix = commonLen > 0
            ? string.Join(' ', firstWords.Take(commonLen)).TrimEnd('-', ':')
            : stripped[0];

        if (!string.IsNullOrEmpty(roleSuffix))
            return $"{prefix} {roleSuffix}";

        return prefix;
    }

    private static string StripRoleSuffix(string name, string roleSuffix)
    {
        if (!string.IsNullOrEmpty(roleSuffix) && name.EndsWith(roleSuffix, StringComparison.OrdinalIgnoreCase))
            return name[..^roleSuffix.Length].Trim();
        return name.Trim();
    }

    private static bool IsTrailingConnector(string word) =>
        word.Equals("of", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("the", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("a", StringComparison.OrdinalIgnoreCase) ||
        word.Equals("-", StringComparison.Ordinal);

    private void LoadFacewear()
    {
        _facewear.Clear();
        _facewearById.Clear();

        var sheet = _data.GetExcelSheet<Glasses>();
        if (sheet is null)
            return;

        foreach (var row in sheet)
        {
            if (row.RowId == 0 || row.Model == 0)
                continue;

            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            ushort modelId = (ushort)(row.Model & 0xFFFF);
            ushort variantId = (ushort)((row.Model >> 16) & 0xFFFF);
            if (modelId == 0)
                continue;
            if (variantId == 0)
                variantId = 1;

            var fw = new FacewearItem((ushort)row.RowId, name, (uint)Math.Max(0, row.Icon), modelId, variantId);
            _facewear.Add(fw);
            _facewearById[fw.GlassesId] = fw;
        }

        _facewear.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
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
