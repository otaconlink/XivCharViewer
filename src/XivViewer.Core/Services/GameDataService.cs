using Lumina;
using Lumina.Data;
using Lumina.Excel;

namespace XivViewer.Core.Services;

/// <summary>
/// Strictly read-only wrapper around Lumina.GameData.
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

        // Direct sqpack folder
        if (IsValidSqPackDir(trimmed))
            return trimmed;

        // "game" folder
        var gameSqPack = Path.Combine(trimmed, "sqpack");
        if (IsValidSqPackDir(gameSqPack))
            return gameSqPack;

        // Root "FINAL FANTASY XIV Online" folder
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

    public bool FileExists(string path) => GameData.FileExists(path);

    public T? GetFile<T>(string path) where T : FileResource => GameData.GetFile<T>(path);

    public ExcelSheet<T>? GetExcelSheet<T>() where T : struct, IExcelRow<T>
        => GameData.GetExcelSheet<T>();

    public void Dispose()
    {
        // Lumina GameData does not hold writable handles; nothing to flush.
    }
}
