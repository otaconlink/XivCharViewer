using Lumina;
using Lumina.Data;
using Lumina.Excel;

namespace XivViewer.Core.Services;

/// <summary>
/// Strictly read-only wrapper around Lumina.GameData with an optional Penumbra VFS override layer.
/// Never writes to or modifies anything inside the FFXIV installation directory.
/// </summary>
public sealed class GameDataService : IDisposable
{
    public static readonly string[] DefaultCandidatePaths =
    [
        @"C:\Program Files (x86)\Steam\steamapps\common\FINAL FANTASY XIV Online",
        @"C:\Program Files (x86)\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
        @"C:\Program Files\SquareEnix\FINAL FANTASY XIV - A Realm Reborn",
        @"D:\SteamLibrary\steamapps\common\FINAL FANTASY XIV Online",
        @"E:\SteamLibrary\steamapps\common\FINAL FANTASY XIV Online"
    ];

    public string SqPackPath { get; }
    public GameData GameData { get; }

    // Optional read-only Penumbra VFS overlay (normalized game path -> local mod file path / swapped game path)
    private Dictionary<string, string>? _modFileOverrides;
    private Dictionary<string, string>? _modFileSwaps;
    private Dictionary<string, bool>? _modAttributeOverrides;
    private Dictionary<string, bool>? _modShapeOverrides;
    private Dictionary<(int RaceCode, ushort SetId, Models.EquipmentSlot Slot), (bool HasMaterial, bool HasModel)>? _modEqdpOverrides;
    private Dictionary<(ushort SetId, Models.EquipmentSlot Slot), ulong>? _modEqpOverrides;
    private Dictionary<(ushort SetId, Models.EquipmentSlot Slot, int Variant), PenumbraImcOverride>? _modImcOverrides;

    public int ActiveModFileCount => (_modFileOverrides?.Count ?? 0) + (_modFileSwaps?.Count ?? 0);
    public int ActiveModManipulationCount =>
        (_modAttributeOverrides?.Count ?? 0) + (_modShapeOverrides?.Count ?? 0) +
        (_modEqdpOverrides?.Count ?? 0) + (_modEqpOverrides?.Count ?? 0) + (_modImcOverrides?.Count ?? 0);
    public IReadOnlyDictionary<string, bool>? ModAttributeOverrides => _modAttributeOverrides;
    public IReadOnlyDictionary<string, bool>? ModShapeOverrides => _modShapeOverrides;

    public bool TryGetEqdpOverride(int raceCode, ushort modelId, Models.EquipmentSlot slot, out bool hasModel)
    {
        if (_modEqdpOverrides is not null && _modEqdpOverrides.TryGetValue((raceCode, modelId, slot), out var entry))
        {
            hasModel = entry.HasModel;
            return true;
        }
        hasModel = true;
        return false;
    }

    public bool TryGetEqpOverride(ushort modelId, Models.EquipmentSlot slot, out ulong entryBits)
    {
        if (_modEqpOverrides is not null && _modEqpOverrides.TryGetValue((modelId, slot), out entryBits))
            return true;

        entryBits = 0UL;
        return false;
    }

    public bool TryGetImcOverride(ushort modelId, Models.EquipmentSlot slot, int variantId, out PenumbraImcOverride imcOverride)
    {
        if (_modImcOverrides is not null)
        {
            int v = Math.Max(1, variantId);
            if (_modImcOverrides.TryGetValue((modelId, slot, v), out imcOverride))
                return true;
            if (_modImcOverrides.TryGetValue((modelId, slot, 0), out imcOverride)) // AllVariants
                return true;
        }
        imcOverride = default;
        return false;
    }

    public GameDataService(string userProvidedPath)
    {
        SqPackPath = NormalizeToSqPackPath(userProvidedPath)
            ?? throw new DirectoryNotFoundException(
                $"Pasta 'game\\sqpack' do FFXIV não encontrada a partir de: {userProvidedPath}");

        var options = new LuminaOptions
        {
            LoadMultithreaded = true,
            PanicOnSheetChecksumMismatch = false,
            DefaultExcelLanguage = Language.English
        };

        GameData = new GameData(SqPackPath, options);
    }

    public static string? AutoDetectGamePath()
    {
        foreach (var candidate in DefaultCandidatePaths)
        {
            var sqpack = NormalizeToSqPackPath(candidate);
            if (sqpack is not null)
                return sqpack;
        }

        return null;
    }

    public static string? NormalizeToSqPackPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var trimmed = path.Trim().Trim('"');
        if (!Directory.Exists(trimmed))
            return null;

        if (IsValidSqPackDir(trimmed))
            return trimmed;

        var gameSqPack = Path.Combine(trimmed, "sqpack");
        if (IsValidSqPackDir(gameSqPack))
            return gameSqPack;

        var rootSqPack = Path.Combine(trimmed, "game", "sqpack");
        if (IsValidSqPackDir(rootSqPack))
            return rootSqPack;

        return null;
    }

    private static bool IsValidSqPackDir(string dir)
    {
        if (!Directory.Exists(dir))
            return false;

        return Directory.Exists(Path.Combine(dir, "ffxiv"))
            && File.Exists(Path.Combine(dir, "ffxiv", "040000.win32.index"));
    }

    public void SetModOverrides(
        IReadOnlyDictionary<string, string>? fileOverrides,
        IReadOnlyDictionary<string, string>? fileSwaps,
        IReadOnlyDictionary<string, bool>? attributeOverrides = null,
        IReadOnlyDictionary<(int RaceCode, ushort SetId, Models.EquipmentSlot Slot), (bool HasMaterial, bool HasModel)>? eqdpOverrides = null,
        IReadOnlyDictionary<string, bool>? shapeOverrides = null,
        IReadOnlyDictionary<(ushort SetId, Models.EquipmentSlot Slot), ulong>? eqpOverrides = null,
        IReadOnlyDictionary<(ushort SetId, Models.EquipmentSlot Slot, int Variant), PenumbraImcOverride>? imcOverrides = null)
    {
        if (fileOverrides is { Count: > 0 })
        {
            _modFileOverrides = new Dictionary<string, string>(fileOverrides.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in fileOverrides)
                _modFileOverrides[NormalizeGamePath(k)] = v;
        }
        else
        {
            _modFileOverrides = null;
        }

        if (fileSwaps is { Count: > 0 })
        {
            _modFileSwaps = new Dictionary<string, string>(fileSwaps.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (k, v) in fileSwaps)
                _modFileSwaps[NormalizeGamePath(k)] = NormalizeGamePath(v);
        }
        else
        {
            _modFileSwaps = null;
        }

        _modAttributeOverrides = attributeOverrides is { Count: > 0 }
            ? new Dictionary<string, bool>(attributeOverrides, StringComparer.OrdinalIgnoreCase)
            : null;

        _modShapeOverrides = shapeOverrides is { Count: > 0 }
            ? new Dictionary<string, bool>(shapeOverrides, StringComparer.OrdinalIgnoreCase)
            : null;

        _modEqdpOverrides = eqdpOverrides is { Count: > 0 }
            ? new Dictionary<(int, ushort, Models.EquipmentSlot), (bool, bool)>(eqdpOverrides)
            : null;

        _modEqpOverrides = eqpOverrides is { Count: > 0 }
            ? new Dictionary<(ushort, Models.EquipmentSlot), ulong>(eqpOverrides)
            : null;

        _modImcOverrides = imcOverrides is { Count: > 0 }
            ? new Dictionary<(ushort, Models.EquipmentSlot, int), PenumbraImcOverride>(imcOverrides)
            : null;
    }

    public void SetModOverrides(PenumbraVfsState? vfs)
    {
        if (vfs is null)
        {
            ClearModOverrides();
            return;
        }
        SetModOverrides(
            vfs.Files, vfs.FileSwaps, vfs.AttributeOverrides, vfs.EqdpOverrides,
            vfs.ShapeOverrides, vfs.EqpOverrides, vfs.ImcOverrides);
    }

    public void ClearModOverrides()
    {
        _modFileOverrides = null;
        _modFileSwaps = null;
        _modAttributeOverrides = null;
        _modShapeOverrides = null;
        _modEqdpOverrides = null;
        _modEqpOverrides = null;
        _modImcOverrides = null;
    }

    public static string NormalizeGamePath(string path)
        => path.Trim().TrimStart('/').Replace('\\', '/');

    public bool FileExists(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        string norm = NormalizeGamePath(path);
        if (_modFileOverrides is not null && _modFileOverrides.TryGetValue(norm, out var diskPath) && File.Exists(diskPath))
            return true;

        if (_modFileSwaps is not null && _modFileSwaps.TryGetValue(norm, out var swapped))
            norm = swapped;

        return GameData.FileExists(norm);
    }

    public T? GetFile<T>(string path) where T : FileResource
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        string norm = NormalizeGamePath(path);
        if (_modFileOverrides is not null && _modFileOverrides.TryGetValue(norm, out var diskPath) && File.Exists(diskPath))
        {
            try
            {
                return GameData.GetFileFromDisk<T>(diskPath);
            }
            catch
            {
                // Fall back to vanilla game file if modded file is corrupt/incompatible
            }
        }

        if (_modFileSwaps is not null && _modFileSwaps.TryGetValue(norm, out var swapped))
            norm = swapped;

        return GameData.GetFile<T>(norm);
    }

    public ExcelSheet<T>? GetExcelSheet<T>() where T : struct, IExcelRow<T>
        => GameData.GetExcelSheet<T>();

    public void Dispose()
    {
        // Lumina GameData does not hold writable handles; nothing to flush.
    }
}
