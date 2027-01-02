using System.Text.Json;
using System.Text.Json.Serialization;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public sealed record WardrobeLookEntry(
    string Id,
    string Name,
    string RaceSummary,
    string JsonPath,
    string ThumbnailPath,
    DateTime SavedUtc);

/// <summary>
/// Persists full character looks (Appearance + Glamour + Pose/Furniture + GPose Studio)
/// alongside captured PNG thumbnails under %AppData%\XivCharViewer\Wardrobe.
/// </summary>
public static class WardrobeService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string GetDefaultWardrobeDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = AppContext.BaseDirectory;
        return Path.Combine(appData, "XivCharViewer", "Wardrobe");
    }

    public static string Serialize(WardrobeLookPreset look)
    {
        look.EnsureValid();
        return JsonSerializer.Serialize(look, JsonOpts);
    }

    public static WardrobeLookPreset? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            var look = JsonSerializer.Deserialize<WardrobeLookPreset>(json, JsonOpts);
            look?.EnsureValid();
            return look;
        }
        catch
        {
            return null;
        }
    }

    public static List<WardrobeLookEntry> ListLooks(string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? GetDefaultWardrobeDirectory() : directory;
        var list = new List<WardrobeLookEntry>();
        if (!Directory.Exists(dir))
            return list;

        try
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
            {
                var look = LoadLook(file);
                if (look is null) continue;
                string thumb = Path.ChangeExtension(file, ".png");
                DateTime ts = look.SavedUtc != default ? look.SavedUtc : File.GetLastWriteTimeUtc(file);
                list.Add(new WardrobeLookEntry(look.Id, look.Name, look.RaceSummary, file, thumb, ts));
            }
        }
        catch { }

        list.Sort((a, b) => b.SavedUtc.CompareTo(a.SavedUtc));
        return list;
    }

    public static (string JsonPath, string ThumbnailPath) SaveLook(
        WardrobeLookPreset look,
        byte[]? thumbnailPngBytes = null,
        string? directory = null,
        string? overwriteJsonPath = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? GetDefaultWardrobeDirectory() : directory;
        Directory.CreateDirectory(dir);

        look.EnsureValid();
        look.SavedUtc = DateTime.UtcNow;

        string jsonPath;
        if (!string.IsNullOrWhiteSpace(overwriteJsonPath))
        {
            jsonPath = overwriteJsonPath;
        }
        else
        {
            string safe = StudioPresetService.SanitizeFileName(look.Name);
            jsonPath = Path.Combine(dir, $"{safe}_{look.Id}.json");
        }

        string thumbPath = Path.ChangeExtension(jsonPath, ".png");
        File.WriteAllText(jsonPath, Serialize(look));
        if (thumbnailPngBytes is { Length: > 0 })
            File.WriteAllBytes(thumbPath, thumbnailPngBytes);

        return (jsonPath, thumbPath);
    }

    public static WardrobeLookPreset? LoadLook(string jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath) || !File.Exists(jsonPath))
            return null;
        try
        {
            return Deserialize(File.ReadAllText(jsonPath));
        }
        catch
        {
            return null;
        }
    }

    public static WardrobeLookEntry? DuplicateLook(string sourceJsonPath, string? newName = null, string? directory = null)
    {
        var look = LoadLook(sourceJsonPath);
        if (look is null) return null;

        look.Id = Guid.NewGuid().ToString("N")[..12];
        look.Name = string.IsNullOrWhiteSpace(newName) ? $"{look.Name} (Copy)" : newName.Trim();

        string srcThumb = Path.ChangeExtension(sourceJsonPath, ".png");
        byte[]? thumbBytes = File.Exists(srcThumb) ? File.ReadAllBytes(srcThumb) : null;
        var (jsonPath, thumbPath) = SaveLook(look, thumbBytes, directory);
        return new WardrobeLookEntry(look.Id, look.Name, look.RaceSummary, jsonPath, thumbPath, look.SavedUtc);
    }

    public static bool DeleteLook(string jsonPath)
    {
        try
        {
            bool deleted = false;
            if (!string.IsNullOrWhiteSpace(jsonPath) && File.Exists(jsonPath))
            {
                File.Delete(jsonPath);
                deleted = true;
            }
            string thumb = Path.ChangeExtension(jsonPath, ".png");
            if (!string.IsNullOrWhiteSpace(thumb) && File.Exists(thumb))
                File.Delete(thumb);
            return deleted;
        }
        catch
        {
            return false;
        }
    }
}
