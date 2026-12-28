using System.Text.Json;

namespace XivViewer.Core.Services;

public sealed class AppSettings
{
    public string? Language { get; set; } // "pt-BR", "en", "ja" (null = auto-detect OS language)

    public bool EnableGlamourerIntegration { get; set; }
    public string? GlamourerDesignsDirectory { get; set; }

    public bool EnablePenumbraIntegration { get; set; }
    public string? PenumbraModsDirectory { get; set; }
    public List<string> EnabledPenumbraMods { get; set; } = new();
    public Dictionary<string, Dictionary<string, List<string>>> PenumbraModOptions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool EnableBrioIntegration { get; set; }
    public string? BrioPosesDirectory { get; set; }

    public bool EnableCustomizePlusIntegration { get; set; }
    public string? CustomizePlusDirectory { get; set; }
}

/// <summary>
/// Persists user plugin integration toggles and preferences in %AppData%\XivCharViewer\settings.json.
/// </summary>
public static class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static string SettingsDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XivCharViewer");

    public static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json);
                if (parsed is not null)
                    return parsed;
            }
        }
        catch
        {
            // Fall back to clean defaults
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(settings, JsonOpts));
        }
        catch
        {
            // Ignore write errors gracefully
        }
    }
}
