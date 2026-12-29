using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public readonly record struct PenumbraAtrManipulation(string Attribute, bool Entry);

public readonly record struct PenumbraShpManipulation(string Shape, bool Entry);

public readonly record struct PenumbraEqdpManipulation(
    int RaceCode,
    ushort SetId,
    EquipmentSlot Slot,
    bool HasMaterial,
    bool HasModel);

public readonly record struct PenumbraEqpManipulation(
    ushort SetId,
    EquipmentSlot Slot,
    ulong EntryBits);

public readonly record struct PenumbraImcOverride(
    ushort SetId,
    EquipmentSlot Slot,
    int Variant,          // 0 = AllVariants
    bool OnlyAttributes,
    int MaterialId,
    ushort AttributeMask);

public readonly record struct PenumbraEstManipulation(
    int RaceCode,
    ushort SetId,
    EquipmentSlot Slot,
    ushort SkelId);

public readonly record struct PenumbraGmpManipulation(
    ushort SetId,
    GmpEntry Entry);

public sealed class PenumbraImcGroupSpec
{
    public ushort PrimaryId { get; init; }
    public EquipmentSlot Slot { get; init; }
    public int Variant { get; init; } = 1;
    public bool AllVariants { get; init; }
    public bool OnlyAttributes { get; init; }
    public int DefaultMaterialId { get; init; } = 1;
    public ushort DefaultAttributeMask { get; init; } = 0x03FF;
}

public sealed class PenumbraModConflictInfo
{
    public int FilesWon { get; set; }
    public int FilesOverridden { get; set; }
    public HashSet<string> ConflictsWithMods { get; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class PenumbraVfsState
{
    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> FileSwaps { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, bool> AttributeOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, bool> ShapeOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<(int RaceCode, ushort SetId, EquipmentSlot Slot), (bool HasMaterial, bool HasModel)> EqdpOverrides { get; } = new();
    public Dictionary<(ushort SetId, EquipmentSlot Slot), ulong> EqpOverrides { get; } = new();
    public Dictionary<(ushort SetId, EquipmentSlot Slot, int Variant), PenumbraImcOverride> ImcOverrides { get; } = new();
    public Dictionary<(int RaceCode, ushort SetId, EquipmentSlot Slot), ushort> EstOverrides { get; } = new();
    public Dictionary<ushort, GmpEntry> GmpOverrides { get; } = new();

    /// <summary>
    /// Tracks per-mod conflict statistics across stacked mods (higher priority mod wins conflicting files).
    /// </summary>
    public Dictionary<string, PenumbraModConflictInfo> ConflictsByMod { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int TotalFileCount => Files.Count + FileSwaps.Count;
    public int TotalManipulationCount =>
        AttributeOverrides.Count + ShapeOverrides.Count + EqdpOverrides.Count +
        EqpOverrides.Count + ImcOverrides.Count + EstOverrides.Count + GmpOverrides.Count;
}

public sealed class PenumbraOptionEntry
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public int Priority { get; init; }
    public ushort ImcAttributeMask { get; init; }
    public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> FileSwaps { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PenumbraAtrManipulation> AtrManipulations { get; } = new();
    public List<PenumbraShpManipulation> ShpManipulations { get; } = new();
    public List<PenumbraEqdpManipulation> EqdpManipulations { get; } = new();
    public List<PenumbraEqpManipulation> EqpManipulations { get; } = new();
    public List<PenumbraImcOverride> ImcManipulations { get; } = new();
    public List<PenumbraEstManipulation> EstManipulations { get; } = new();
    public List<PenumbraGmpManipulation> GmpManipulations { get; } = new();
}

public sealed class PenumbraOptionGroup
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Type { get; init; } = "Single"; // "Single", "Multi", "Imc", "Combining"
    public int Priority { get; init; }
    public int Page { get; init; }
    public uint DefaultSettings { get; init; }
    public PenumbraImcGroupSpec? ImcSpec { get; init; }
    public List<PenumbraOptionEntry> Options { get; } = new();
    /// <summary>
    /// For "Combining" groups: indexed by the option bitmask (0..(2^N-1)).
    /// </summary>
    public List<PenumbraOptionEntry> CombiningData { get; } = new();

    public bool IsMultiSelect =>
        string.Equals(Type, "Multi", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Type, "Imc", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Type, "Combining", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True for mandatory single-option groups (e.g. "Required Files: ..." or "Default" with 1 option)
    /// that are always active and do not need a user dropdown.
    /// </summary>
    public bool IsFixedSingleOption => !IsMultiSelect && Options.Count <= 1;
}

public sealed class PenumbraModInfo
{
    public string FolderName { get; init; } = string.Empty;
    public string ModDirectory { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Author { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public Dictionary<int, string> PageNames { get; } = new();
    public Dictionary<string, string> DefaultFiles { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> DefaultFileSwaps { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PenumbraAtrManipulation> DefaultAtrManipulations { get; } = new();
    public List<PenumbraShpManipulation> DefaultShpManipulations { get; } = new();
    public List<PenumbraEqdpManipulation> DefaultEqdpManipulations { get; } = new();
    public List<PenumbraEqpManipulation> DefaultEqpManipulations { get; } = new();
    public List<PenumbraImcOverride> DefaultImcManipulations { get; } = new();
    public List<PenumbraEstManipulation> DefaultEstManipulations { get; } = new();
    public List<PenumbraGmpManipulation> DefaultGmpManipulations { get; } = new();
    public List<PenumbraOptionGroup> Groups { get; } = new();

    public int TotalFileCount => DefaultFiles.Count + DefaultFileSwaps.Count
        + Groups.Sum(g => g.Options.Sum(o => o.Files.Count + o.FileSwaps.Count)
                        + g.CombiningData.Sum(o => o.Files.Count + o.FileSwaps.Count));

    public int ConfigurableGroupCount => Groups.Count(g => !g.IsFixedSingleOption);

    /// <summary>
    /// True when this mod is installed inside XivCharViewer's own Mods directory (%AppData%\XivCharViewer\Mods)
    /// and can be safely uninstalled (moved to Recycle Bin) without touching external Penumbra folders.
    /// </summary>
    public bool IsLocallyInstalled
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ModDirectory))
                return false;
            string localRoot = Path.GetFullPath(PenumbraModService.LocalImportedModsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string modFull = Path.GetFullPath(ModDirectory);
            return modFull.StartsWith(localRoot, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Extracts all hairstyle IDs (e.g. 115 from chara/human/c0801/obj/hair/h0115/...) modified by this mod,
    /// so the UI can show affected hairstyles and offer a 1-click "Apply Hair #115" button.
    /// </summary>
    public List<int> GetAffectedHairIds()
    {
        var ids = new HashSet<int>();
        void ScanPath(string path)
        {
            var m = HairPathRegex.Match(path);
            if (m.Success && int.TryParse(m.Groups[1].Value, out int hairId) && hairId > 0)
                ids.Add(hairId);
        }
        foreach (var k in DefaultFiles.Keys) ScanPath(k);
        foreach (var k in DefaultFileSwaps.Keys) ScanPath(k);
        foreach (var g in Groups)
        {
            foreach (var o in g.Options)
            {
                foreach (var k in o.Files.Keys) ScanPath(k);
                foreach (var k in o.FileSwaps.Keys) ScanPath(k);
            }
            foreach (var o in g.CombiningData)
            {
                foreach (var k in o.Files.Keys) ScanPath(k);
                foreach (var k in o.FileSwaps.Keys) ScanPath(k);
            }
        }
        return ids.OrderBy(x => x).ToList();
    }

    private static readonly Regex HairPathRegex = new(
        @"chara/human/c\d{4}/obj/hair/h(\d{4})/",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// Extracts all equipment (ModelId, EquipmentSlot) pairs affected by this mod's files or manipulations,
    /// so the UI can show "Changed Items" (e.g. Southern Seas Swimsuit for e0317) and offer 1-click Equip.
    /// </summary>
    public List<(ushort ModelId, EquipmentSlot Slot)> GetAffectedEquipmentTargets()
    {
        var targets = new HashSet<(ushort, EquipmentSlot)>();

        void ScanPath(string path)
        {
            var m = EquipPathRegex.Match(path);
            if (!m.Success)
                return;

            if (!ushort.TryParse(m.Groups[1].Value, out ushort modelId))
                return;

            string suffix = m.Groups[2].Value.ToLowerInvariant();
            EquipmentSlot? slot = suffix switch
            {
                "met" => EquipmentSlot.Head,
                "top" => EquipmentSlot.Body,
                "glv" => EquipmentSlot.Hands,
                "dwn" => EquipmentSlot.Legs,
                "sho" => EquipmentSlot.Feet,
                _ => null
            };
            if (slot.HasValue)
                targets.Add((modelId, slot.Value));
        }

        void ScanEntry(
            Dictionary<string, string> files,
            Dictionary<string, string> swaps,
            List<PenumbraEqdpManipulation> eqdps,
            List<PenumbraEqpManipulation> eqps,
            List<PenumbraImcOverride> imcs)
        {
            foreach (var k in files.Keys) ScanPath(k);
            foreach (var k in swaps.Keys) ScanPath(k);
            foreach (var e in eqdps) targets.Add((e.SetId, e.Slot));
            foreach (var e in eqps) targets.Add((e.SetId, e.Slot));
            foreach (var e in imcs) targets.Add((e.SetId, e.Slot));
        }

        ScanEntry(DefaultFiles, DefaultFileSwaps, DefaultEqdpManipulations, DefaultEqpManipulations, DefaultImcManipulations);
        foreach (var g in Groups)
        {
            if (g.ImcSpec is { PrimaryId: > 0 } imcSpec)
                targets.Add((imcSpec.PrimaryId, imcSpec.Slot));
            foreach (var o in g.Options)
                ScanEntry(o.Files, o.FileSwaps, o.EqdpManipulations, o.EqpManipulations, o.ImcManipulations);
            foreach (var o in g.CombiningData)
                ScanEntry(o.Files, o.FileSwaps, o.EqdpManipulations, o.EqpManipulations, o.ImcManipulations);
        }

        return targets.OrderBy(t => t.Item1).ThenBy(t => t.Item2).ToList();
    }

    private static readonly Regex EquipPathRegex = new(
        @"chara/equipment/e(\d{4})/(?:model|material|texture)/.*e\d{4}_(met|top|glv|dwn|sho)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
}

/// <summary>
/// Read-only Penumbra mod scanner, .pmp archive importer, and Virtual File System (VFS) resolver.
/// Supports Penumbra FileVersion 3 (meta.json + default_mod.json + group_*.json) and FileVersion 4 (v1.7+ unified meta.json),
/// all 4 group types (Single, Multi, Imc, Combining), Option/Group priorities, per-file priority stacking with conflict reports,
/// and meta manipulations (Atr, Shp, Eqdp, Eqp, Imc).
/// </summary>
public static class PenumbraModService
{
    public static string LocalImportedModsDirectory => Path.Combine(AppSettingsService.SettingsDirectory, "Mods");

    /// <summary>
    /// Auto-detects Penumbra's ModDirectory from %AppData%\XIVLauncher\pluginConfigs\Penumbra.json.
    /// </summary>
    public static string? AutoDetectModDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] configCandidates =
        [
            Path.Combine(appData, "XIVLauncher", "pluginConfigs", "Penumbra.json"),
            Path.Combine(appData, "XIVLauncherCN", "pluginConfigs", "Penumbra.json")
        ];

        foreach (string cfg in configCandidates)
        {
            if (!File.Exists(cfg))
                continue;

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(cfg));
                if (doc.RootElement.TryGetProperty("ModDirectory", out var md) && md.ValueKind == JsonValueKind.String)
                {
                    string? dir = md.GetString();
                    if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                        return dir;
                }
            }
            catch
            {
                // Ignore malformed config
            }
        }

        return Directory.Exists(LocalImportedModsDirectory) ? LocalImportedModsDirectory : null;
    }

    /// <summary>
    /// Lists all valid Penumbra mods found in %AppData%\XivCharViewer\Mods and the configured Penumbra ModDirectory
    /// (deduplicated safely by FolderName).
    /// </summary>
    public static List<PenumbraModInfo> ScanMods(string? primaryModDirectory)
    {
        var result = new List<PenumbraModInfo>();
        var seenDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void ScanRoot(string? root)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return;

            try
            {
                foreach (string subDir in Directory.EnumerateDirectories(root))
                {
                    string full = Path.GetFullPath(subDir);
                    if (!seenDirs.Add(full))
                        continue;

                    var mod = LoadModFromDirectory(full);
                    if (mod is not null && seenFolders.Add(mod.FolderName))
                        result.Add(mod);
                }
            }
            catch
            {
                // Ignore inaccessible dirs
            }
        }

        // Scan locally imported .pmp mods first so freshly imported packages always take precedence if names overlap
        ScanRoot(LocalImportedModsDirectory);
        ScanRoot(primaryModDirectory);

        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>
    /// Imports a .pmp (Penumbra Mod Package = ZIP) file into %AppData%\XivCharViewer\Mods\ (never touches FFXIV or Penumbra folders).
    /// Flattens single-directory wrapped archives so ScanMods always discovers meta.json on restart.
    /// </summary>
    public static PenumbraModInfo? ImportPmpArchive(string pmpFilePath)
    {
        if (string.IsNullOrWhiteSpace(pmpFilePath) || !File.Exists(pmpFilePath))
            return null;

        string baseName = Path.GetFileNameWithoutExtension(pmpFilePath);
        string safeFolder = string.Concat(baseName.Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
        if (string.IsNullOrEmpty(safeFolder))
            safeFolder = $"Mod_{DateTime.Now:yyyyMMdd_HHmmss}";

        Directory.CreateDirectory(LocalImportedModsDirectory);
        string destDir = Path.Combine(LocalImportedModsDirectory, safeFolder);
        string stagingDir = Path.Combine(LocalImportedModsDirectory, $"._import_{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(stagingDir);
            ZipFile.ExtractToDirectory(pmpFilePath, stagingDir, overwriteFiles: true);

            // Some .pmp archives wrap contents in a single inner subdirectory containing meta.json — flatten it
            string sourceRoot = stagingDir;
            if (!File.Exists(Path.Combine(stagingDir, "meta.json")))
            {
                var innerDirs = Directory.GetDirectories(stagingDir);
                if (innerDirs.Length == 1 && File.Exists(Path.Combine(innerDirs[0], "meta.json")))
                    sourceRoot = innerDirs[0];
            }

            if (!File.Exists(Path.Combine(sourceRoot, "meta.json")))
                return null;

            if (Directory.Exists(destDir))
                Directory.Delete(destDir, recursive: true);

            Directory.Move(sourceRoot, destDir);
            return LoadModFromDirectory(destDir);
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, recursive: true); } catch { }
            }
        }
    }

    /// <summary>
    /// Safely uninstalls a locally imported mod by sending its directory to the Windows Recycle Bin.
    /// Refuses to delete anything outside XivCharViewer's own %AppData%\XivCharViewer\Mods directory.
    /// </summary>
    public static bool UninstallModToRecycleBin(PenumbraModInfo mod, out string? errorMessage)
    {
        errorMessage = null;
        if (!mod.IsLocallyInstalled)
        {
            errorMessage = "Only mods installed inside XivCharViewer's Mods folder can be uninstalled here.";
            return false;
        }

        string fullPath = Path.GetFullPath(mod.ModDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!Directory.Exists(fullPath))
            return true;

        if (OperatingSystem.IsWindows())
        {
            var op = new SHFILEOPSTRUCT
            {
                hwnd = IntPtr.Zero,
                wFunc = FO_DELETE,
                pFrom = fullPath + "\0\0",
                pTo = null,
                fFlags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT
            };
            int res = SHFileOperation(ref op);
            if (res == 0 && !op.fAnyOperationsAborted && !Directory.Exists(fullPath))
                return true;

            errorMessage = $"Recycle Bin operation failed (code {res}).";
            return false;
        }

        try
        {
            Directory.Delete(fullPath, recursive: true);
            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    private const uint FO_DELETE = 0x0003;
    private const ushort FOF_SILENT = 0x0004;
    private const ushort FOF_NOCONFIRMATION = 0x0010;
    private const ushort FOF_ALLOWUNDO = 0x0040;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEOPSTRUCT
    {
        public IntPtr hwnd;
        public uint wFunc;
        public string pFrom;
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHFileOperation(ref SHFILEOPSTRUCT lpFileOp);

    public static PenumbraModInfo? LoadModFromDirectory(string modDir)
    {
        string metaPath = Path.Combine(modDir, "meta.json");
        if (!File.Exists(metaPath))
            return null;

        try
        {
            using var metaDoc = JsonDocument.Parse(File.ReadAllText(metaPath));
            var root = metaDoc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return null;

            string folderName = Path.GetFileName(modDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            string name = GetStringProp(root, "Name");
            if (string.IsNullOrWhiteSpace(name))
                name = folderName;

            var mod = new PenumbraModInfo
            {
                FolderName = folderName,
                ModDirectory = modDir,
                Name = name,
                Author = GetStringProp(root, "Author"),
                Version = GetStringProp(root, "Version"),
                Description = GetStringProp(root, "Description")
            };

            if (root.TryGetProperty("PageNames", out var pageNamesObj) && pageNamesObj.ValueKind == JsonValueKind.Object)
            {
                foreach (var prop in pageNamesObj.EnumerateObject())
                {
                    if (int.TryParse(prop.Name, out int pageIdx) && prop.Value.ValueKind == JsonValueKind.String)
                        mod.PageNames[pageIdx] = prop.Value.GetString() ?? $"Page {pageIdx + 1}";
                }
            }

            // 1. Modern Penumbra v1.7+ unified meta.json ("Default" + "Groups")
            if (root.TryGetProperty("Default", out var defObj) && defObj.ValueKind == JsonValueKind.Object)
            {
                ParseFilesSwapsAndManips(
                    defObj, modDir,
                    mod.DefaultFiles, mod.DefaultFileSwaps,
                    mod.DefaultAtrManipulations, mod.DefaultShpManipulations,
                    mod.DefaultEqdpManipulations, mod.DefaultEqpManipulations,
                    mod.DefaultImcManipulations, mod.DefaultEstManipulations, mod.DefaultGmpManipulations);
            }

            if (root.TryGetProperty("Groups", out var groupsArr) && groupsArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var gEl in groupsArr.EnumerateArray())
                {
                    var grp = ParseGroupElement(gEl, modDir);
                    if (grp is not null)
                        mod.Groups.Add(grp);
                }
            }

            // 2. Legacy Penumbra FileVersion 3 layout (default_mod.json + group_*.json)
            string defaultModPath = Path.Combine(modDir, "default_mod.json");
            if (File.Exists(defaultModPath))
            {
                try
                {
                    using var defDoc = JsonDocument.Parse(File.ReadAllText(defaultModPath));
                    ParseFilesSwapsAndManips(
                        defDoc.RootElement, modDir,
                        mod.DefaultFiles, mod.DefaultFileSwaps,
                        mod.DefaultAtrManipulations, mod.DefaultShpManipulations,
                        mod.DefaultEqdpManipulations, mod.DefaultEqpManipulations,
                        mod.DefaultImcManipulations, mod.DefaultEstManipulations, mod.DefaultGmpManipulations);
                }
                catch { }
            }

            foreach (string grpFile in Directory.EnumerateFiles(modDir, "group_*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    using var gDoc = JsonDocument.Parse(File.ReadAllText(grpFile));
                    var grp = ParseGroupElement(gDoc.RootElement, modDir);
                    if (grp is not null && !mod.Groups.Any(x => string.Equals(x.Name, grp.Name, StringComparison.OrdinalIgnoreCase)))
                        mod.Groups.Add(grp);
                }
                catch { }
            }

            return mod;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Builds the combined Penumbra VFS + Meta Manipulation state for all currently enabled mods.
    /// Mods earlier in <paramref name="enabledModOrder"/> (index 0 = top of list) have HIGHER priority
    /// and override lower mods ONLY on conflicting virtual paths / manipulations while preserving non-conflicting files.
    /// </summary>
    public static PenumbraVfsState BuildVfsState(
        IReadOnlyList<PenumbraModInfo> allMods,
        IReadOnlyList<string> enabledModOrder,
        IReadOnlyDictionary<string, Dictionary<string, List<string>>>? selectedOptionsByMod = null)
    {
        var vfs = new PenumbraVfsState();
        if (enabledModOrder.Count == 0)
            return vfs;

        var modByFolder = new Dictionary<string, PenumbraModInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (var m in allMods)
            modByFolder.TryAdd(m.FolderName, m);

        // Track which mod currently owns each virtual file path so we can compute exact conflict reports across stacked mods
        var ownerByVirtualPath = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        // Apply from lowest priority (bottom of list) to highest priority (index 0 = top) so top mod wins conflicts
        for (int i = enabledModOrder.Count - 1; i >= 0; i--)
        {
            if (!modByFolder.TryGetValue(enabledModOrder[i], out var mod))
                continue;

            // Resolve this single mod's own internal files/manipulations first (group & option priorities within this mod)
            var modLocal = ResolveSingleModState(mod, selectedOptionsByMod);

            // Merge this mod onto the stacked VFS, recording any cross-mod file conflicts
            foreach (var (vPath, diskPath) in modLocal.Files)
            {
                if (ownerByVirtualPath.TryGetValue(vPath, out var prevOwner) &&
                    !prevOwner.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase))
                {
                    RecordConflict(vfs, mod.FolderName, prevOwner);
                }
                vfs.Files[vPath] = diskPath;
                vfs.FileSwaps.Remove(vPath);
                ownerByVirtualPath[vPath] = mod.FolderName;
            }

            foreach (var (vPath, targetPath) in modLocal.FileSwaps)
            {
                if (ownerByVirtualPath.TryGetValue(vPath, out var prevOwner) &&
                    !prevOwner.Equals(mod.FolderName, StringComparison.OrdinalIgnoreCase))
                {
                    RecordConflict(vfs, mod.FolderName, prevOwner);
                }
                vfs.FileSwaps[vPath] = targetPath;
                vfs.Files.Remove(vPath);
                ownerByVirtualPath[vPath] = mod.FolderName;
            }

            foreach (var (k, v) in modLocal.AttributeOverrides)
                vfs.AttributeOverrides[k] = v;
            foreach (var (k, v) in modLocal.ShapeOverrides)
                vfs.ShapeOverrides[k] = v;
            foreach (var (k, v) in modLocal.EqdpOverrides)
                vfs.EqdpOverrides[k] = v;
            foreach (var (k, v) in modLocal.EqpOverrides)
                vfs.EqpOverrides[k] = v;
            foreach (var (k, v) in modLocal.ImcOverrides)
                vfs.ImcOverrides[k] = v;
            foreach (var (k, v) in modLocal.EstOverrides)
                vfs.EstOverrides[k] = v;
            foreach (var (k, v) in modLocal.GmpOverrides)
                vfs.GmpOverrides[k] = v;
        }

        return vfs;
    }

    private static PenumbraVfsState ResolveSingleModState(
        PenumbraModInfo mod,
        IReadOnlyDictionary<string, Dictionary<string, List<string>>>? selectedOptionsByMod)
    {
        var vfs = new PenumbraVfsState();

        ApplyEntry(
            mod.DefaultFiles, mod.DefaultFileSwaps,
            mod.DefaultAtrManipulations, mod.DefaultShpManipulations,
            mod.DefaultEqdpManipulations, mod.DefaultEqpManipulations,
            mod.DefaultImcManipulations, mod.DefaultEstManipulations, mod.DefaultGmpManipulations,
            vfs);

        Dictionary<string, List<string>>? modSelection = null;
        selectedOptionsByMod?.TryGetValue(mod.FolderName, out modSelection);

        foreach (var grp in mod.Groups.OrderBy(g => g.Priority))
        {
            if (grp.Options.Count == 0 && grp.ImcSpec is null)
                continue;

            // Resolve active bitmask / selected option list for this group
            uint selectedMask = 0u;
            var activeOptions = new List<PenumbraOptionEntry>();

            if (modSelection is not null && modSelection.TryGetValue(grp.Name, out var chosenNames))
            {
                for (int oi = 0; oi < grp.Options.Count; oi++)
                {
                    if (chosenNames.Contains(grp.Options[oi].Name, StringComparer.OrdinalIgnoreCase))
                    {
                        activeOptions.Add(grp.Options[oi]);
                        if (oi < 32) selectedMask |= 1u << oi;
                    }
                }
            }
            else
            {
                if (grp.IsMultiSelect)
                {
                    selectedMask = grp.DefaultSettings;
                    for (int bit = 0; bit < grp.Options.Count && bit < 32; bit++)
                    {
                        if (((grp.DefaultSettings >> bit) & 1u) != 0)
                            activeOptions.Add(grp.Options[bit]);
                    }
                }
                else if (grp.Options.Count > 0)
                {
                    int defIdx = (int)Math.Min(grp.DefaultSettings, (uint)(grp.Options.Count - 1));
                    activeOptions.Add(grp.Options[defIdx]);
                    if (defIdx < 32) selectedMask = 1u << defIdx;
                }
            }

            // 1. Official Penumbra "Imc" toggle group: combines DefaultEntry.AttributeMask with checked option masks
            if (string.Equals(grp.Type, "Imc", StringComparison.OrdinalIgnoreCase) && grp.ImcSpec is { } spec)
            {
                ushort combinedMask = spec.DefaultAttributeMask;
                foreach (var opt in activeOptions)
                    combinedMask |= opt.ImcAttributeMask;

                int variantKey = spec.AllVariants ? 0 : Math.Max(1, spec.Variant);
                vfs.ImcOverrides[(spec.PrimaryId, spec.Slot, variantKey)] = new PenumbraImcOverride(
                    spec.PrimaryId,
                    spec.Slot,
                    variantKey,
                    spec.OnlyAttributes,
                    spec.DefaultMaterialId,
                    combinedMask);
                continue;
            }

            // 2. Official Penumbra "Combining" group: indexes CombiningData by active option bitmask
            if (string.Equals(grp.Type, "Combining", StringComparison.OrdinalIgnoreCase) && grp.CombiningData.Count > 0)
            {
                int comboIdx = (int)selectedMask;
                if (comboIdx >= 0 && comboIdx < grp.CombiningData.Count)
                {
                    var combo = grp.CombiningData[comboIdx];
                    ApplyEntry(
                        combo.Files, combo.FileSwaps,
                        combo.AtrManipulations, combo.ShpManipulations,
                        combo.EqdpManipulations, combo.EqpManipulations,
                        combo.ImcManipulations, combo.EstManipulations, combo.GmpManipulations,
                        vfs);
                }
                continue;
            }

            // 3. Standard "Single" & "Multi" groups (honor per-option Priority ascending so higher priority wins)
            foreach (var opt in activeOptions.OrderBy(o => o.Priority))
            {
                ApplyEntry(
                    opt.Files, opt.FileSwaps,
                    opt.AtrManipulations, opt.ShpManipulations,
                    opt.EqdpManipulations, opt.EqpManipulations,
                    opt.ImcManipulations, opt.EstManipulations, opt.GmpManipulations,
                    vfs);
            }
        }

        return vfs;
    }

    private static void RecordConflict(PenumbraVfsState vfs, string winnerFolder, string loserFolder)
    {
        if (!vfs.ConflictsByMod.TryGetValue(winnerFolder, out var winInfo))
            vfs.ConflictsByMod[winnerFolder] = winInfo = new PenumbraModConflictInfo();
        winInfo.FilesWon++;
        winInfo.ConflictsWithMods.Add(loserFolder);

        if (!vfs.ConflictsByMod.TryGetValue(loserFolder, out var loseInfo))
            vfs.ConflictsByMod[loserFolder] = loseInfo = new PenumbraModConflictInfo();
        loseInfo.FilesOverridden++;
        loseInfo.ConflictsWithMods.Add(winnerFolder);
    }

    /// <summary>
    /// Legacy convenience wrapper returning only (Files, FileSwaps).
    /// </summary>
    public static (Dictionary<string, string> Files, Dictionary<string, string> FileSwaps) BuildVirtualFileSystem(
        IReadOnlyList<PenumbraModInfo> allMods,
        IReadOnlyList<string> enabledModOrder,
        IReadOnlyDictionary<string, Dictionary<string, List<string>>>? selectedOptionsByMod = null)
    {
        var vfs = BuildVfsState(allMods, enabledModOrder, selectedOptionsByMod);
        return (vfs.Files, vfs.FileSwaps);
    }

    private static void ApplyEntry(
        Dictionary<string, string> srcFiles,
        Dictionary<string, string> srcSwaps,
        List<PenumbraAtrManipulation> srcAtrs,
        List<PenumbraShpManipulation> srcShps,
        List<PenumbraEqdpManipulation> srcEqdps,
        List<PenumbraEqpManipulation> srcEqps,
        List<PenumbraImcOverride> srcImcs,
        List<PenumbraEstManipulation> srcEsts,
        List<PenumbraGmpManipulation> srcGmps,
        PenumbraVfsState vfs)
    {
        foreach (var (k, v) in srcFiles)
        {
            vfs.Files[k] = v;
            vfs.FileSwaps.Remove(k);
        }
        foreach (var (k, v) in srcSwaps)
        {
            vfs.FileSwaps[k] = v;
            vfs.Files.Remove(k);
        }
        foreach (var atr in srcAtrs)
        {
            if (!string.IsNullOrWhiteSpace(atr.Attribute))
                vfs.AttributeOverrides[atr.Attribute] = atr.Entry;
        }
        foreach (var shp in srcShps)
        {
            if (!string.IsNullOrWhiteSpace(shp.Shape))
                vfs.ShapeOverrides[shp.Shape] = shp.Entry;
        }
        foreach (var eqdp in srcEqdps)
        {
            vfs.EqdpOverrides[(eqdp.RaceCode, eqdp.SetId, eqdp.Slot)] = (eqdp.HasMaterial, eqdp.HasModel);
        }
        foreach (var eqp in srcEqps)
        {
            vfs.EqpOverrides[(eqp.SetId, eqp.Slot)] = eqp.EntryBits;
        }
        foreach (var imc in srcImcs)
        {
            vfs.ImcOverrides[(imc.SetId, imc.Slot, imc.Variant)] = imc;
        }
        foreach (var est in srcEsts)
        {
            vfs.EstOverrides[(est.RaceCode, est.SetId, est.Slot)] = est.SkelId;
        }
        foreach (var gmp in srcGmps)
        {
            vfs.GmpOverrides[gmp.SetId] = gmp.Entry;
        }
    }

    private static PenumbraOptionGroup? ParseGroupElement(JsonElement el, string modDir)
    {
        if (el.ValueKind != JsonValueKind.Object)
            return null;

        string name = GetStringProp(el, "Name");
        if (string.IsNullOrWhiteSpace(name))
            return null;

        string type = GetStringProp(el, "Type");
        if (string.IsNullOrWhiteSpace(type))
            type = "Single";

        int priority = TryReadInt32(el, "Priority", out int pr) ? pr : 0;
        int page = TryReadInt32(el, "Page", out int pg) ? pg : 0;
        uint defSettings = TryReadUInt32(el, "DefaultSettings", out uint ds) ? ds : 0u;

        PenumbraImcGroupSpec? imcSpec = null;
        if (string.Equals(type, "Imc", StringComparison.OrdinalIgnoreCase))
        {
            imcSpec = ParseImcGroupSpec(el);
        }

        var grp = new PenumbraOptionGroup
        {
            Name = name,
            Description = GetStringProp(el, "Description"),
            Type = type,
            Priority = priority,
            Page = page,
            DefaultSettings = defSettings,
            ImcSpec = imcSpec
        };

        if (el.TryGetProperty("Options", out var optsEl) && optsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var optEl in optsEl.EnumerateArray())
            {
                if (optEl.ValueKind != JsonValueKind.Object)
                    continue;

                int optPrio = TryReadInt32(optEl, "Priority", out int opr) ? opr : 0;
                ushort optAttrMask = TryReadUInt16(optEl, "AttributeMask", out ushort am) ? am : (ushort)0;
                var opt = new PenumbraOptionEntry
                {
                    Name = GetStringProp(optEl, "Name"),
                    Description = GetStringProp(optEl, "Description"),
                    Priority = optPrio,
                    ImcAttributeMask = optAttrMask
                };
                ParseFilesSwapsAndManips(
                    optEl, modDir,
                    opt.Files, opt.FileSwaps,
                    opt.AtrManipulations, opt.ShpManipulations,
                    opt.EqdpManipulations, opt.EqpManipulations,
                    opt.ImcManipulations, opt.EstManipulations, opt.GmpManipulations);
                grp.Options.Add(opt);
            }
        }

        // Penumbra "Combining" group data array ("OptionData")
        if (el.TryGetProperty("OptionData", out var comboArr) && comboArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var cEl in comboArr.EnumerateArray())
            {
                var combo = new PenumbraOptionEntry();
                if (cEl.ValueKind == JsonValueKind.Object)
                {
                    ParseFilesSwapsAndManips(
                        cEl, modDir,
                        combo.Files, combo.FileSwaps,
                        combo.AtrManipulations, combo.ShpManipulations,
                        combo.EqdpManipulations, combo.EqpManipulations,
                        combo.ImcManipulations, combo.EstManipulations, combo.GmpManipulations);
                }
                grp.CombiningData.Add(combo);
            }
        }

        return grp;
    }

    private static PenumbraImcGroupSpec? ParseImcGroupSpec(JsonElement grpEl)
    {
        if (!grpEl.TryGetProperty("Identifier", out var idEl) || idEl.ValueKind != JsonValueKind.Object)
            return null;

        string objType = GetStringProp(idEl, "ObjectType");
        if (!string.IsNullOrEmpty(objType) && !string.Equals(objType, "Equipment", StringComparison.OrdinalIgnoreCase))
            return null;

        if (!TryReadUInt16(idEl, "PrimaryId", out ushort primaryId))
            return null;

        string slotStr = GetStringProp(idEl, "EquipSlot");
        if (!TryMapPenumbraSlot(slotStr, out EquipmentSlot slot))
            return null;

        int variant = TryReadInt32(idEl, "Variant", out int v) ? v : 1;
        bool allVariants = grpEl.TryGetProperty("AllVariants", out var avEl) && avEl.ValueKind == JsonValueKind.True;
        bool onlyAttrs = grpEl.TryGetProperty("OnlyAttributes", out var oaEl) && oaEl.ValueKind == JsonValueKind.True;

        int defMatId = 1;
        ushort defAttrMask = 0x03FF;
        if (grpEl.TryGetProperty("DefaultEntry", out var defEl) && defEl.ValueKind == JsonValueKind.Object)
        {
            if (TryReadInt32(defEl, "MaterialId", out int mid) && mid > 0)
                defMatId = mid;
            if (TryReadUInt16(defEl, "AttributeMask", out ushort am))
                defAttrMask = am;
        }

        return new PenumbraImcGroupSpec
        {
            PrimaryId = primaryId,
            Slot = slot,
            Variant = variant,
            AllVariants = allVariants,
            OnlyAttributes = onlyAttrs,
            DefaultMaterialId = defMatId,
            DefaultAttributeMask = defAttrMask
        };
    }

    private static void ParseFilesSwapsAndManips(
        JsonElement container,
        string modDir,
        Dictionary<string, string> filesOut,
        Dictionary<string, string> swapsOut,
        List<PenumbraAtrManipulation> atrOut,
        List<PenumbraShpManipulation> shpOut,
        List<PenumbraEqdpManipulation> eqdpOut,
        List<PenumbraEqpManipulation> eqpOut,
        List<PenumbraImcOverride> imcOut,
        List<PenumbraEstManipulation> estOut,
        List<PenumbraGmpManipulation> gmpOut)
    {
        if (container.TryGetProperty("Files", out var filesObj) && filesObj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in filesObj.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String)
                    continue;

                string relPath = prop.Value.GetString() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(relPath))
                    continue;

                string absPath = Path.IsPathRooted(relPath)
                    ? relPath
                    : Path.GetFullPath(Path.Combine(modDir, relPath.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar)));

                if (File.Exists(absPath))
                    filesOut[GameDataService.NormalizeGamePath(prop.Name)] = absPath;
            }
        }

        if (container.TryGetProperty("FileSwaps", out var swapsObj) && swapsObj.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in swapsObj.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.String)
                    continue;

                string target = prop.Value.GetString() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(target))
                    swapsOut[GameDataService.NormalizeGamePath(prop.Name)] = GameDataService.NormalizeGamePath(target);
            }
        }

        if (container.TryGetProperty("Manipulations", out var manipsArr) && manipsArr.ValueKind == JsonValueKind.Array)
        {
            foreach (var mEl in manipsArr.EnumerateArray())
            {
                if (mEl.ValueKind != JsonValueKind.Object)
                    continue;

                string mType = GetStringProp(mEl, "Type");
                if (!mEl.TryGetProperty("Manipulation", out var payload) || payload.ValueKind != JsonValueKind.Object)
                    continue;

                if (string.Equals(mType, "Atr", StringComparison.OrdinalIgnoreCase))
                {
                    string attr = GetStringProp(payload, "Attribute");
                    if (!string.IsNullOrWhiteSpace(attr) && payload.TryGetProperty("Entry", out var entryEl) &&
                        (entryEl.ValueKind == JsonValueKind.True || entryEl.ValueKind == JsonValueKind.False))
                    {
                        atrOut.Add(new PenumbraAtrManipulation(attr.Trim(), entryEl.GetBoolean()));
                    }
                }
                else if (string.Equals(mType, "Shp", StringComparison.OrdinalIgnoreCase))
                {
                    string shape = GetStringProp(payload, "Shape");
                    if (!string.IsNullOrWhiteSpace(shape) && payload.TryGetProperty("Entry", out var entryEl) &&
                        (entryEl.ValueKind == JsonValueKind.True || entryEl.ValueKind == JsonValueKind.False))
                    {
                        shpOut.Add(new PenumbraShpManipulation(shape.Trim(), entryEl.GetBoolean()));
                    }
                }
                else if (string.Equals(mType, "Eqdp", StringComparison.OrdinalIgnoreCase))
                {
                    string raceStr = GetStringProp(payload, "Race");
                    string genderStr = GetStringProp(payload, "Gender");
                    string slotStr = GetStringProp(payload, "Slot");
                    if (TryReadInt32(payload, "SetId", out int setId) &&
                        TryReadInt32(payload, "Entry", out int entryBits) &&
                        TryMapPenumbraRaceCode(raceStr, genderStr, out int raceCode) &&
                        TryMapPenumbraSlot(slotStr, out EquipmentSlot slot))
                    {
                        // Official Penumbra EqdpEntry stores 2 bits per slot shifted by slot index:
                        // Head=bits 0-1 (1..3), Body=bits 2-3 (4..12), Hands=bits 4-5 (16..48),
                        // Legs=bits 6-7 (64..192), Feet=bits 8-9 (256..768).
                        int shift = slot switch
                        {
                            EquipmentSlot.Head => 0,
                            EquipmentSlot.Body => 2,
                            EquipmentSlot.Hands => 4,
                            EquipmentSlot.Legs => 6,
                            EquipmentSlot.Feet => 8,
                            _ => 0
                        };
                        int slotBits = (entryBits >> shift) & 0x03;
                        if (slotBits == 0 && shift > 0 && entryBits > 0 && entryBits <= 3)
                            slotBits = entryBits; // Also tolerate unshifted 2-bit values (1..3)

                        bool hasMat = (slotBits & 0x01) != 0;
                        bool hasMdl = (slotBits & 0x02) != 0;
                        eqdpOut.Add(new PenumbraEqdpManipulation(raceCode, (ushort)setId, slot, hasMat, hasMdl));
                    }
                }
                else if (string.Equals(mType, "Est", StringComparison.OrdinalIgnoreCase))
                {
                    string raceStr = GetStringProp(payload, "Race");
                    string genderStr = GetStringProp(payload, "Gender");
                    string slotStr = GetStringProp(payload, "Slot");
                    if (TryReadInt32(payload, "SetId", out int setId) &&
                        TryReadUInt16(payload, "Entry", out ushort skelId) &&
                        TryMapPenumbraRaceCode(raceStr, genderStr, out int raceCode) &&
                        TryMapPenumbraSlot(slotStr, out EquipmentSlot slot))
                    {
                        estOut.Add(new PenumbraEstManipulation(raceCode, (ushort)setId, slot, skelId));
                    }
                }
                else if (string.Equals(mType, "Gmp", StringComparison.OrdinalIgnoreCase))
                {
                    if (TryReadUInt16(payload, "SetId", out ushort setId) &&
                        payload.TryGetProperty("Entry", out var gmpEl) && gmpEl.ValueKind == JsonValueKind.Object)
                    {
                        bool enabled = gmpEl.TryGetProperty("Enabled", out var enEl) && enEl.ValueKind == JsonValueKind.True;
                        bool animated = gmpEl.TryGetProperty("Animated", out var anEl) && anEl.ValueKind == JsonValueKind.True;
                        ushort rotA = TryReadUInt16(gmpEl, "RotationA", out ushort ra) ? ra : (ushort)0;
                        ushort rotB = TryReadUInt16(gmpEl, "RotationB", out ushort rb) ? rb : (ushort)0;
                        ushort rotC = TryReadUInt16(gmpEl, "RotationC", out ushort rc) ? rc : (ushort)0;
                        byte unkA = TryReadByte(gmpEl, "UnknownA", out byte ua) ? ua : (byte)0;
                        byte unkB = TryReadByte(gmpEl, "UnknownB", out byte ub) ? ub : (byte)0;
                        gmpOut.Add(new PenumbraGmpManipulation(setId, new GmpEntry(enabled, animated, rotA, rotB, rotC, unkA, unkB)));
                    }
                }
                else if (string.Equals(mType, "Eqp", StringComparison.OrdinalIgnoreCase))
                {
                    string slotStr = GetStringProp(payload, "Slot");
                    if (TryReadInt32(payload, "SetId", out int setId) &&
                        TryReadEqpEntry(payload, "Entry", out ulong entryBits) &&
                        TryMapPenumbraSlot(slotStr, out EquipmentSlot slot))
                    {
                        eqpOut.Add(new PenumbraEqpManipulation((ushort)setId, slot, entryBits));
                    }
                }
                else if (string.Equals(mType, "Imc", StringComparison.OrdinalIgnoreCase))
                {
                    string objType = GetStringProp(payload, "ObjectType");
                    string slotStr = GetStringProp(payload, "EquipSlot");
                    if ((string.IsNullOrEmpty(objType) || string.Equals(objType, "Equipment", StringComparison.OrdinalIgnoreCase)) &&
                        TryReadUInt16(payload, "PrimaryId", out ushort pid) &&
                        TryMapPenumbraSlot(slotStr, out EquipmentSlot slot) &&
                        payload.TryGetProperty("Entry", out var imcEntry) && imcEntry.ValueKind == JsonValueKind.Object)
                    {
                        int variant = TryReadInt32(payload, "Variant", out int v) ? v : 1;
                        int matId = TryReadInt32(imcEntry, "MaterialId", out int mid) ? mid : 1;
                        ushort attrMask = TryReadUInt16(imcEntry, "AttributeMask", out ushort am) ? am : (ushort)0x03FF;
                        imcOut.Add(new PenumbraImcOverride(pid, slot, variant, OnlyAttributes: false, matId, attrMask));
                    }
                }
            }
        }
    }

    private static bool TryMapPenumbraRaceCode(string race, string gender, out int raceCode)
    {
        bool female = string.Equals(gender, "Female", StringComparison.OrdinalIgnoreCase) ||
                      race.Contains("Female", StringComparison.OrdinalIgnoreCase);
        string cleanRace = race.Replace(" ", "", StringComparison.Ordinal)
                               .Replace("'", "", StringComparison.Ordinal)
                               .Replace("Female", "", StringComparison.OrdinalIgnoreCase)
                               .Replace("Male", "", StringComparison.OrdinalIgnoreCase)
                               .Trim().ToLowerInvariant();
        raceCode = cleanRace switch
        {
            "midlander" => female ? 201 : 101,
            "highlander" => female ? 401 : 301,
            "elezen" => female ? 601 : 501,
            "miqote" => female ? 801 : 701,
            "roegadyn" => female ? 1001 : 901,
            "lalafell" => female ? 1201 : 1101,
            "aura" => female ? 1401 : 1301,
            "hrothgar" => female ? 1601 : 1501,
            "viera" => female ? 1801 : 1701,
            _ => 0
        };
        return raceCode != 0;
    }

    private static bool TryMapPenumbraSlot(string slot, out EquipmentSlot eqSlot)
    {
        switch (slot.Trim().ToLowerInvariant())
        {
            case "head": eqSlot = EquipmentSlot.Head; return true;
            case "body": eqSlot = EquipmentSlot.Body; return true;
            case "hands": eqSlot = EquipmentSlot.Hands; return true;
            case "legs": eqSlot = EquipmentSlot.Legs; return true;
            case "feet": eqSlot = EquipmentSlot.Feet; return true;
            default: eqSlot = default; return false;
        }
    }

    private static string GetStringProp(JsonElement obj, string propName)
        => obj.TryGetProperty(propName, out var el) && el.ValueKind == JsonValueKind.String
            ? el.GetString() ?? string.Empty
            : string.Empty;

    private static bool TryReadInt32(JsonElement obj, string propName, out int value)
    {
        value = 0;
        if (!obj.TryGetProperty(propName, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) return el.TryGetInt32(out value);
        if (el.ValueKind == JsonValueKind.String) return int.TryParse(el.GetString()?.Trim(), out value);
        return false;
    }

    private static bool TryReadUInt16(JsonElement obj, string propName, out ushort value)
    {
        value = 0;
        if (!obj.TryGetProperty(propName, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) return el.TryGetUInt16(out value);
        if (el.ValueKind == JsonValueKind.String) return ushort.TryParse(el.GetString()?.Trim(), out value);
        return false;
    }

    private static bool TryReadUInt32(JsonElement obj, string propName, out uint value)
    {
        value = 0;
        if (!obj.TryGetProperty(propName, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) return el.TryGetUInt32(out value);
        if (el.ValueKind == JsonValueKind.String) return uint.TryParse(el.GetString()?.Trim(), out value);
        return false;
    }

    private static bool TryReadByte(JsonElement obj, string propName, out byte value)
    {
        value = 0;
        if (!obj.TryGetProperty(propName, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) return el.TryGetByte(out value);
        if (el.ValueKind == JsonValueKind.String) return byte.TryParse(el.GetString()?.Trim(), out value);
        return false;
    }

    private static bool TryReadEqpEntry(JsonElement obj, string propName, out ulong value)
    {
        value = 0;
        if (!obj.TryGetProperty(propName, out var el)) return false;
        if (el.ValueKind == JsonValueKind.Number) return el.TryGetUInt64(out value);
        if (el.ValueKind == JsonValueKind.String)
        {
            string? s = el.GetString()?.Trim();
            if (string.IsNullOrEmpty(s)) return false;
            if (ulong.TryParse(s, out value)) return true;
            if (Enum.TryParse<EqpService.EqpFlags>(s, ignoreCase: true, out var flags))
            {
                value = (ulong)flags;
                return true;
            }
        }
        return false;
    }
}
