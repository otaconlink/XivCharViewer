using System.IO.Compression;
using System.Text;
using System.Text.Json;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public sealed class GlamourerDesignEntry
{
    public Guid Identifier { get; init; }
    public string Name { get; init; } = "Glamourer Design";
    public string Description { get; init; } = string.Empty;
    public string? FilePath { get; init; }
    public DateTimeOffset LastEdit { get; init; }
    public bool HasCustomize { get; init; }
    public byte[]? CustomizeBytes { get; init; }
    public Dictionary<EquipmentSlot, (uint ItemId, uint Stain1, uint Stain2, bool ApplyEquip, bool ApplyStain)> Equipment { get; } = new();
    public ushort? GlassesId { get; init; }
    public bool ApplyGlasses { get; init; }
    public bool? VisorToggled { get; init; }
    public bool? HatVisible { get; init; }

    public string SummaryTag
    {
        get
        {
            var parts = new List<string>(3);
            if (HasCustomize) parts.Add("Aparência");
            int eqCnt = Equipment.Count(kv => kv.Value.ApplyEquip && kv.Value.ItemId > 0);
            if (eqCnt > 0) parts.Add($"{eqCnt} peças");
            if (ApplyGlasses && GlassesId is > 0) parts.Add("Óculos");
            return parts.Count > 0 ? string.Join(" • ", parts) : "Design";
        }
    }
}

/// <summary>
/// Full Glamourer compatibility service:
/// - Auto-detects Glamourer saved designs folder (%AppData%\XIVLauncher\pluginConfigs\Glamourer\designs)
/// - Lists, loads, and saves Glamourer v3 .json design files
/// - Imports and exports Glamourer Base64 sharing strings (v3/v5/v6 GZip + raw JSON)
/// </summary>
public static class GlamourerService
{
    private const byte Base64Version = 6;
    private const int Base64V4HeaderSize = 95;

    private static readonly (string JsonKey, EquipmentSlot Slot)[] SlotMappings =
    [
        ("Head", EquipmentSlot.Head),
        ("Body", EquipmentSlot.Body),
        ("Hands", EquipmentSlot.Hands),
        ("Legs", EquipmentSlot.Legs),
        ("Feet", EquipmentSlot.Feet)
    ];

    private static readonly (string JsonKey, int ByteIdx, byte Mask)[] CustomizeMappings =
    [
        ("Race", 0, 0xFF),
        ("Gender", 1, 0xFF),
        ("BodyType", 2, 0xFF),
        ("Height", 3, 0xFF),
        ("Clan", 4, 0xFF),
        ("Face", 5, 0xFF),
        ("Hairstyle", 6, 0xFF),
        ("Highlights", 7, 0x80),
        ("SkinColor", 8, 0xFF),
        ("EyeColorRight", 9, 0xFF),
        ("HairColor", 10, 0xFF),
        ("HighlightsColor", 11, 0xFF),
        ("FacialFeature1", 12, 0x01),
        ("FacialFeature2", 12, 0x02),
        ("FacialFeature3", 12, 0x04),
        ("FacialFeature4", 12, 0x08),
        ("FacialFeature5", 12, 0x10),
        ("FacialFeature6", 12, 0x20),
        ("FacialFeature7", 12, 0x40),
        ("LegacyTattoo", 12, 0x80),
        ("TattooColor", 13, 0xFF),
        ("Eyebrows", 14, 0xFF),
        ("EyeColorLeft", 15, 0xFF),
        ("EyeShape", 16, 0x7F),
        ("SmallIris", 16, 0x80),
        ("Nose", 17, 0xFF),
        ("Jaw", 18, 0xFF),
        ("Mouth", 19, 0x7F),
        ("Lipstick", 19, 0x80),
        ("LipColor", 20, 0xFF),
        ("MuscleMass", 21, 0xFF),
        ("TailShape", 22, 0xFF),
        ("BustSize", 23, 0xFF),
        ("FacePaint", 24, 0x7F),
        ("FacePaintReversed", 24, 0x80),
        ("FacePaintColor", 25, 0xFF),
    ];

    public static string? AutoDetectDesignsDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] candidates =
        [
            Path.Combine(appData, "XIVLauncher", "pluginConfigs", "Glamourer", "designs"),
            Path.Combine(appData, "XIVLauncherCN", "pluginConfigs", "Glamourer", "designs")
        ];

        foreach (string dir in candidates)
        {
            if (Directory.Exists(dir))
                return dir;
        }

        // Fall back to XivCharViewer's own Glamourer designs directory if XIVLauncher isn't installed
        string localDir = Path.Combine(AppSettingsService.SettingsDirectory, "GlamourerDesigns");
        return Directory.Exists(localDir) ? localDir : null;
    }

    public static List<GlamourerDesignEntry> ListSavedDesigns(string? directoryPath)
    {
        var list = new List<GlamourerDesignEntry>();
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            return list;

        try
        {
            foreach (string file in Directory.EnumerateFiles(directoryPath, "*.json", SearchOption.AllDirectories))
            {
                try
                {
                    string json = File.ReadAllText(file, Encoding.UTF8);
                    var parsed = ParseDesignJson(json, file);
                    if (parsed is not null)
                        list.Add(parsed);
                }
                catch
                {
                    // Skip non-design JSON files cleanly
                }
            }
        }
        catch
        {
            // Ignore inaccessible directories
        }

        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return list;
    }

    /// <summary>
    /// Decodes a Glamourer sharing string (Base64 v3/v5/v6 GZip or raw JSON) into a GlamourerDesignEntry.
    /// </summary>
    public static GlamourerDesignEntry? ParseBase64OrJson(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
            return null;

        string trimmed = input.Trim();
        if (trimmed.StartsWith('{'))
            return ParseDesignJson(trimmed, null);

        byte[] raw;
        try
        {
            raw = Convert.FromBase64String(trimmed);
        }
        catch
        {
            return null;
        }

        if (raw.Length < 2)
            return null;

        byte version = raw[0];
        if (version == (byte)'{')
            return ParseDesignJson(Encoding.UTF8.GetString(raw), null);

        // Locate GZip stream header (0x1F 0x8B):
        // - v3 / v6: byte[0] = version, bytes[1..] = GZip UTF-8 JSON
        // - v5: bytes[Base64V4HeaderSize] = version, followed by GZip UTF-8 JSON
        // - raw GZip: bytes[0..1] = 0x1F 0x8B
        int gzipOffset = -1;
        if (raw[0] == 0x1F && raw[1] == 0x8B)
        {
            gzipOffset = 0;
        }
        else if (raw.Length > 3 && raw[1] == 0x1F && raw[2] == 0x8B)
        {
            gzipOffset = 1;
        }
        else if (version == 5 && raw.Length > Base64V4HeaderSize + 3)
        {
            for (int i = Base64V4HeaderSize; i < Math.Min(raw.Length - 2, Base64V4HeaderSize + 16); i++)
            {
                if (raw[i] == 0x1F && raw[i + 1] == 0x8B)
                {
                    gzipOffset = i;
                    break;
                }
            }
        }
        else
        {
            // General fallback scan for GZip magic
            for (int i = 0; i < Math.Min(raw.Length - 2, 128); i++)
            {
                if (raw[i] == 0x1F && raw[i + 1] == 0x8B)
                {
                    gzipOffset = i;
                    break;
                }
            }
        }

        if (gzipOffset < 0)
            return null;

        try
        {
            using var inMs = new MemoryStream(raw, gzipOffset, raw.Length - gzipOffset, writable: false);
            using var gz = new GZipStream(inMs, CompressionMode.Decompress);
            using var outMs = new MemoryStream();
            gz.CopyTo(outMs);
            byte[] decompressed = outMs.ToArray();

            // Some compressed strings keep a leading version byte before '{'
            int jsonStart = Array.IndexOf(decompressed, (byte)'{');
            if (jsonStart < 0)
                return null;

            string json = Encoding.UTF8.GetString(decompressed, jsonStart, decompressed.Length - jsonStart);
            return ParseDesignJson(json, null);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a Glamourer JSON design (FileVersion 1 DesignBase or FileVersion 3 Design).
    /// </summary>
    public static GlamourerDesignEntry? ParseDesignJson(string json, string? filePath)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (!root.TryGetProperty("Equipment", out _) && !root.TryGetProperty("Customize", out _))
            return null;

        Guid id = Guid.Empty;
        if (root.TryGetProperty("Identifier", out var idProp) && idProp.ValueKind == JsonValueKind.String)
            Guid.TryParse(idProp.GetString(), out id);

        string name = root.TryGetProperty("Name", out var nameProp) && nameProp.ValueKind == JsonValueKind.String
            ? (nameProp.GetString() ?? string.Empty).Trim()
            : string.Empty;
        if (string.IsNullOrEmpty(name))
            name = !string.IsNullOrEmpty(filePath) ? Path.GetFileNameWithoutExtension(filePath) : "Glamourer Design";

        string desc = root.TryGetProperty("Description", out var descProp) && descProp.ValueKind == JsonValueKind.String
            ? descProp.GetString() ?? string.Empty
            : string.Empty;

        DateTimeOffset lastEdit = DateTimeOffset.UtcNow;
        if (root.TryGetProperty("LastEdit", out var leProp) && leProp.ValueKind == JsonValueKind.Number && leProp.TryGetInt64(out long ms))
            lastEdit = DateTimeOffset.FromUnixTimeMilliseconds(ms).ToLocalTime();
        else if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
            lastEdit = File.GetLastWriteTime(filePath);

        // Parse Customize
        bool hasCustomize = false;
        byte[]? custBytes = null;
        if (root.TryGetProperty("Customize", out var custObj) && custObj.ValueKind == JsonValueKind.Object)
        {
            var buf = new byte[26];
            buf[2] = 1; // Default BodyType
            int appliedFields = 0;

            foreach (var (key, byteIdx, mask) in CustomizeMappings)
            {
                if (!custObj.TryGetProperty(key, out var fieldObj) || fieldObj.ValueKind != JsonValueKind.Object)
                    continue;

                if (fieldObj.TryGetProperty("Value", out var valProp) && valProp.TryGetInt32(out int v))
                {
                    if (mask == 0xFF)
                    {
                        buf[byteIdx] = (byte)Math.Clamp(v, 0, 255);
                    }
                    else if (mask == 0x7F)
                    {
                        buf[byteIdx] = (byte)((buf[byteIdx] & 0x80) | (v & 0x7F));
                    }
                    else
                    {
                        // Bit-flag field (Highlights, FacialFeature1..7, SmallIris, Lipstick, FacePaintReversed)
                        if (v != 0)
                            buf[byteIdx] |= mask;
                        else
                            buf[byteIdx] &= (byte)~mask;
                    }

                    bool apply = !fieldObj.TryGetProperty("Apply", out var appProp) || appProp.ValueKind != JsonValueKind.False;
                    if (apply)
                        appliedFields++;
                }
            }

            if (appliedFields > 0 && buf[4] >= 1 && buf[4] <= 16)
            {
                hasCustomize = true;
                custBytes = buf;
            }
        }

        // Parse Bonus (Facewear / Glasses)
        ushort? glassesId = null;
        bool applyGlasses = false;
        if (root.TryGetProperty("Bonus", out var bonusObj) && bonusObj.ValueKind == JsonValueKind.Object &&
            bonusObj.TryGetProperty("Glasses", out var glassObj) && glassObj.ValueKind == JsonValueKind.Object)
        {
            if (glassObj.TryGetProperty("BonusId", out var bidProp) && bidProp.TryGetUInt64(out ulong bid))
            {
                // Glamourer stores empty glasses as 0 or high sentinel (>= 0x10000)
                glassesId = bid < 0x10000 ? (ushort)bid : (ushort)0;
                applyGlasses = !glassObj.TryGetProperty("Apply", out var ap) || ap.ValueKind != JsonValueKind.False;
            }
        }

        // Parse Equipment + Visor + Hat
        bool? visorToggled = null;
        bool? hatVisible = null;
        var entry = new GlamourerDesignEntry
        {
            Identifier = id,
            Name = name,
            Description = desc,
            FilePath = filePath,
            LastEdit = lastEdit,
            HasCustomize = hasCustomize,
            CustomizeBytes = custBytes,
            GlassesId = glassesId,
            ApplyGlasses = applyGlasses
        };

        if (root.TryGetProperty("Equipment", out var eqObj) && eqObj.ValueKind == JsonValueKind.Object)
        {
            foreach (var (jsonKey, slot) in SlotMappings)
            {
                if (!eqObj.TryGetProperty(jsonKey, out var slotObj) || slotObj.ValueKind != JsonValueKind.Object)
                    continue;

                ulong rawItemId = 0;
                if (slotObj.TryGetProperty("ItemId", out var iidProp) && iidProp.TryGetUInt64(out ulong parsedId))
                    rawItemId = parsedId;

                // Glamourer "Nothing" items use high sentinel IDs (>= 0x1_0000_0000 or >= 1_000_000)
                uint itemId = rawItemId < 1_000_000UL ? (uint)rawItemId : 0u;
                uint stain1 = slotObj.TryGetProperty("Stain", out var s1) && s1.TryGetUInt32(out uint u1) ? u1 : 0u;
                uint stain2 = slotObj.TryGetProperty("Stain2", out var s2) && s2.TryGetUInt32(out uint u2) ? u2 : 0u;
                bool applyEq = !slotObj.TryGetProperty("Apply", out var ae) || ae.ValueKind != JsonValueKind.False;
                bool applySt = !slotObj.TryGetProperty("ApplyStain", out var ast) || ast.ValueKind != JsonValueKind.False;

                entry.Equipment[slot] = (itemId, stain1, stain2, applyEq, applySt);
            }

            if (eqObj.TryGetProperty("Visor", out var vObj) && vObj.ValueKind == JsonValueKind.Object)
            {
                bool applyV = !vObj.TryGetProperty("Apply", out var av) || av.ValueKind != JsonValueKind.False;
                if (applyV && vObj.TryGetProperty("IsToggled", out var itProp) && itProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    visorToggled = itProp.GetBoolean();
            }

            if (eqObj.TryGetProperty("Hat", out var hObj) && hObj.ValueKind == JsonValueKind.Object)
            {
                bool applyH = !hObj.TryGetProperty("Apply", out var ah) || ah.ValueKind != JsonValueKind.False;
                if (applyH && hObj.TryGetProperty("Show", out var shProp) && shProp.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    hatVisible = shProp.GetBoolean();
            }
        }

        // Return populated entry with Visor/Hat state
        var final = new GlamourerDesignEntry
        {
            Identifier = entry.Identifier,
            Name = entry.Name,
            Description = entry.Description,
            FilePath = entry.FilePath,
            LastEdit = entry.LastEdit,
            HasCustomize = entry.HasCustomize,
            CustomizeBytes = entry.CustomizeBytes,
            GlassesId = entry.GlassesId,
            ApplyGlasses = entry.ApplyGlasses,
            VisorToggled = visorToggled,
            HatVisible = hatVisible
        };
        foreach (var kv in entry.Equipment)
            final.Equipment[kv.Key] = kv.Value;

        return final;
    }

    /// <summary>
    /// Applies a GlamourerDesignEntry onto CharacterState (Customize, Equipment + Dyes, Facewear, and /visor).
    /// </summary>
    public static void ApplyToState(
        GlamourerDesignEntry design,
        CharacterState state,
        CharacterCatalog catalog,
        CharacterPaletteService palettes,
        EquipmentCatalog equipment,
        bool applyCustomize = true,
        bool applyEquipment = true)
    {
        if (applyCustomize && design.HasCustomize && design.CustomizeBytes is not null)
        {
            CharacterPresetService.ApplyCustomizeBytes(design.CustomizeBytes, state, catalog, palettes);
        }

        if (applyEquipment)
        {
            foreach (var (slot, eq) in design.Equipment)
            {
                var targetSlot = state.Equipment[slot];
                if (eq.ApplyEquip)
                {
                    if (slot == EquipmentSlot.Head && design.HatVisible == false)
                        targetSlot.Item = null;
                    else
                        targetSlot.Item = eq.ItemId > 0 ? equipment.GetItemById(slot, eq.ItemId) : null;
                }

                if (eq.ApplyStain)
                {
                    targetSlot.Dye1Id = eq.Stain1;
                    targetSlot.Dye2Id = eq.Stain2;
                }
            }

            if (design.ApplyGlasses)
                state.Facewear = design.GlassesId is > 0 ? equipment.GetFacewearById(design.GlassesId.Value) : null;

            if (design.VisorToggled.HasValue)
                state.VisorOpen = design.VisorToggled.Value;
        }
    }

    /// <summary>
    /// Exports CharacterState as a Glamourer v6 Base64 sharing string (pasteable directly into FFXIV Glamourer).
    /// </summary>
    public static string ExportBase64Design(
        CharacterState state,
        CharacterCatalog catalog,
        string designName = "XivCharViewer Design",
        bool includeCustomize = true,
        bool includeEquipment = true)
    {
        byte[] jsonBytes = SerializeDesignJsonBytes(
            state, catalog, designName,
            asSavedDesignFile: false,
            includeCustomize: includeCustomize,
            includeEquipment: includeEquipment);

        using var outMs = new MemoryStream();
        outMs.WriteByte(Base64Version);
        using (var gz = new GZipStream(outMs, CompressionLevel.Optimal, leaveOpen: true))
        {
            gz.Write(jsonBytes, 0, jsonBytes.Length);
        }
        return Convert.ToBase64String(outMs.ToArray());
    }

    /// <summary>
    /// Saves CharacterState as a Glamourer v3 .json design file in the specified designs folder.
    /// </summary>
    public static string SaveDesignFile(
        string directoryPath,
        string designName,
        CharacterState state,
        CharacterCatalog catalog)
    {
        Directory.CreateDirectory(directoryPath);
        Guid id = Guid.NewGuid();
        string safeName = string.IsNullOrWhiteSpace(designName) ? "XivCharViewer Design" : designName.Trim();
        byte[] jsonBytes = SerializeDesignJsonBytes(
            state, catalog, safeName,
            asSavedDesignFile: true,
            includeCustomize: true,
            includeEquipment: true,
            identifier: id);

        string filePath = Path.Combine(directoryPath, $"{id}.json");
        File.WriteAllBytes(filePath, jsonBytes);
        return filePath;
    }

    private static byte[] SerializeDesignJsonBytes(
        CharacterState state,
        CharacterCatalog catalog,
        string designName,
        bool asSavedDesignFile,
        bool includeCustomize,
        bool includeEquipment,
        Guid? identifier = null)
    {
        using var ms = new MemoryStream();
        using var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = asSavedDesignFile });

        w.WriteStartObject();
        if (asSavedDesignFile)
        {
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            w.WriteNumber("FileVersion", 3);
            w.WriteString("Identifier", (identifier ?? Guid.NewGuid()).ToString());
            w.WriteNumber("CreationDate", nowMs);
            w.WriteNumber("LastEdit", nowMs);
            w.WriteString("Name", designName);
            w.WriteString("Description", "Exported from XivCharViewer");
        }
        else
        {
            w.WriteNumber("FileVersion", 1);
        }

        // Equipment
        w.WriteStartObject("Equipment");
        foreach (var (jsonKey, slot) in SlotMappings)
        {
            state.Equipment.TryGetValue(slot, out var eq);
            uint itemId = eq?.Item?.ItemId ?? 0u;
            uint stain1 = eq?.Dye1Id ?? 0u;
            uint stain2 = eq?.Dye2Id ?? 0u;

            w.WriteStartObject(jsonKey);
            w.WriteNumber("ItemId", itemId);
            w.WriteNumber("Stain", stain1);
            w.WriteNumber("Stain2", stain2);
            w.WriteBoolean("Apply", includeEquipment);
            w.WriteBoolean("ApplyStain", includeEquipment);
            w.WriteEndObject();
        }

        w.WriteStartObject("Hat");
        w.WriteBoolean("Show", state.Equipment[EquipmentSlot.Head].Item is not null);
        w.WriteBoolean("Apply", includeEquipment);
        w.WriteEndObject();

        w.WriteStartObject("Visor");
        w.WriteBoolean("IsToggled", state.VisorOpen);
        w.WriteBoolean("Apply", includeEquipment);
        w.WriteEndObject();

        w.WriteStartObject("VieraEars");
        w.WriteBoolean("Show", true);
        w.WriteBoolean("Apply", false);
        w.WriteEndObject();

        w.WriteStartObject("Weapon");
        w.WriteBoolean("Show", false);
        w.WriteBoolean("Apply", false);
        w.WriteEndObject();
        w.WriteEndObject(); // Equipment

        // Bonus (Facewear / Glasses)
        w.WriteStartObject("Bonus");
        w.WriteStartObject("Glasses");
        w.WriteNumber("BonusId", state.Facewear?.GlassesId ?? 0);
        w.WriteBoolean("Apply", includeEquipment);
        w.WriteEndObject();
        w.WriteEndObject(); // Bonus

        // Customize (all 36 CustomizeIndex entries from official 26-byte array)
        byte[] cust = CharacterPresetService.BuildCustomizeBytes(state, catalog);
        w.WriteStartObject("Customize");
        w.WriteNumber("ModelId", 0);
        foreach (var (key, byteIdx, mask) in CustomizeMappings)
        {
            int val = mask switch
            {
                0xFF => cust[byteIdx],
                0x7F => cust[byteIdx] & 0x7F,
                _ => (cust[byteIdx] & mask) != 0 ? (mask == 0x80 ? 0x80 : 1) : 0
            };
            w.WriteStartObject(key);
            w.WriteNumber("Value", val);
            w.WriteBoolean("Apply", includeCustomize);
            w.WriteEndObject();
        }
        w.WriteStartObject("Wetness");
        w.WriteBoolean("Value", false);
        w.WriteBoolean("Apply", false);
        w.WriteEndObject();
        w.WriteEndObject(); // Customize

        w.WriteStartObject("Parameters");
        w.WriteEndObject();

        w.WriteEndObject();
        w.Flush();
        return ms.ToArray();
    }
}
