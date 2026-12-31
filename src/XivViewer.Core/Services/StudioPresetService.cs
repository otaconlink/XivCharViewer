using System.Text.Json;
using System.Text.Json.Serialization;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public sealed record StudioPresetFileEntry(string Name, string FilePath, DateTime ModifiedUtc);

/// <summary>
/// Reads and writes GPose Studio presets (.json) stored under %AppData%\XivCharViewer\StudioPresets.
/// </summary>
public static class StudioPresetService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public static string GetDefaultPresetsDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrWhiteSpace(appData))
            appData = AppContext.BaseDirectory;
        return Path.Combine(appData, "XivCharViewer", "StudioPresets");
    }

    public static string Serialize(StudioGposePreset preset)
    {
        preset.EnsureValid();
        return JsonSerializer.Serialize(preset, JsonOpts);
    }

    public static StudioGposePreset? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            var preset = JsonSerializer.Deserialize<StudioGposePreset>(json, JsonOpts);
            preset?.EnsureValid();
            return preset;
        }
        catch
        {
            return null;
        }
    }

    public static List<StudioPresetFileEntry> ListPresets(string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? GetDefaultPresetsDirectory() : directory;
        var list = new List<StudioPresetFileEntry>();
        if (!Directory.Exists(dir))
            return list;

        try
        {
            foreach (string file in Directory.EnumerateFiles(dir, "*.json"))
            {
                var info = new FileInfo(file);
                string displayName = Path.GetFileNameWithoutExtension(file);
                // Try reading the embedded Name property if present, fallback to filename
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    if (doc.RootElement.TryGetProperty("name", out var nameEl) &&
                        nameEl.ValueKind == JsonValueKind.String &&
                        !string.IsNullOrWhiteSpace(nameEl.GetString()))
                    {
                        displayName = nameEl.GetString()!.Trim();
                    }
                }
                catch { }

                list.Add(new StudioPresetFileEntry(displayName, file, info.LastWriteTimeUtc));
            }
        }
        catch { }

        list.Sort((a, b) => b.ModifiedUtc.CompareTo(a.ModifiedUtc));
        return list;
    }

    public static string SavePreset(StudioGposePreset preset, string? directory = null)
    {
        string dir = string.IsNullOrWhiteSpace(directory) ? GetDefaultPresetsDirectory() : directory;
        Directory.CreateDirectory(dir);

        string rawName = string.IsNullOrWhiteSpace(preset.Name) ? "Studio Preset" : preset.Name.Trim();
        preset.Name = rawName;
        string safeFile = SanitizeFileName(rawName);
        string path = Path.Combine(dir, safeFile + ".json");
        File.WriteAllText(path, Serialize(preset));
        return path;
    }

    public static StudioGposePreset? LoadPresetFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        try
        {
            return Deserialize(File.ReadAllText(filePath));
        }
        catch
        {
            return null;
        }
    }

    public static bool DeletePresetFile(string filePath)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
            {
                File.Delete(filePath);
                return true;
            }
        }
        catch { }
        return false;
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        string cleaned = new string(chars).Trim().Trim('.');
        return string.IsNullOrWhiteSpace(cleaned) ? "Studio_Preset" : cleaned;
    }
}
