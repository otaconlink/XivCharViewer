using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace XivViewer.Core.Services;

/// <summary>
/// Per-bone transform matching Aether-Tools/CustomizePlus BoneTransform schema (Template versions 4–7).
/// Rotation is stored in degrees and converted via Quaternion.CreateFromYawPitchRoll(X, Y, Z) to match Customize+.
/// </summary>
public sealed class CustomizeBoneTransform
{
    public const float MinLimit = -10f;
    public const float MaxLimit = 10f;

    public Vector3 Translation { get; set; } = Vector3.Zero;
    public Vector3 Rotation { get; set; } = Vector3.Zero;
    public Vector3 Scaling { get; set; } = Vector3.One;
    public Vector3 ChildScaling { get; set; } = Vector3.One;

    public bool PropagateTranslation { get; set; }
    public bool PropagateRotation { get; set; }
    public bool PropagateScale { get; set; }
    public bool ChildScalingIndependent { get; set; }

    public bool IsEdited(bool includePropagationFlags = false)
    {
        bool prop = includePropagationFlags && (PropagateTranslation || PropagateRotation || PropagateScale);
        return !Approx(Translation, Vector3.Zero, 0.0001f) ||
               !Approx(Rotation, Vector3.Zero, 0.05f) ||
               !Approx(Scaling, Vector3.One, 0.0001f) ||
               (ChildScalingIndependent && !Approx(ChildScaling, Vector3.One, 0.0001f)) ||
               prop;
    }

    public CustomizeBoneTransform Clone() => new()
    {
        Translation = Translation,
        Rotation = Rotation,
        Scaling = Scaling,
        ChildScaling = ChildScaling,
        PropagateTranslation = PropagateTranslation,
        PropagateRotation = PropagateRotation,
        PropagateScale = PropagateScale,
        ChildScalingIndependent = ChildScalingIndependent
    };

    /// <summary>
    /// Converts Customize+ Euler rotation degrees into a Quaternion using the exact
    /// Customize+ VectorExtensions.ToQuaternion convention: CreateFromYawPitchRoll(X, Y, Z).
    /// </summary>
    public Quaternion GetRotationQuaternion()
    {
        const float Deg2Rad = MathF.PI / 180f;
        return Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(
            Rotation.X * Deg2Rad,
            Rotation.Y * Deg2Rad,
            Rotation.Z * Deg2Rad));
    }

    public CustomizeBoneTransform GetMirrored(bool isIvcs = false)
    {
        if (isIvcs)
        {
            return new CustomizeBoneTransform
            {
                Translation = new Vector3(Translation.X, -Translation.Y, Translation.Z),
                Rotation = new Vector3(Rotation.X, -Rotation.Y, -Rotation.Z),
                Scaling = Scaling,
                ChildScaling = ChildScaling,
                PropagateTranslation = PropagateTranslation,
                PropagateRotation = PropagateRotation,
                PropagateScale = PropagateScale,
                ChildScalingIndependent = ChildScalingIndependent
            };
        }

        return new CustomizeBoneTransform
        {
            Translation = new Vector3(Translation.X, Translation.Y, -Translation.Z),
            Rotation = new Vector3(-Rotation.X, -Rotation.Y, Rotation.Z),
            Scaling = Scaling,
            ChildScaling = ChildScaling,
            PropagateTranslation = PropagateTranslation,
            PropagateRotation = PropagateRotation,
            PropagateScale = PropagateScale,
            ChildScalingIndependent = ChildScalingIndependent
        };
    }

    public void Sanitize()
    {
        Translation = ClampVec(Translation);
        Scaling = ClampVec(Scaling);
        ChildScaling = ChildScaling == Vector3.Zero && !ChildScalingIndependent ? Vector3.One : ClampVec(ChildScaling);
        Rotation = new Vector3(WrapAngle(Rotation.X), WrapAngle(Rotation.Y), WrapAngle(Rotation.Z));
    }

    private static Vector3 ClampVec(Vector3 v) => new(
        float.IsFinite(v.X) ? Math.Clamp(v.X, MinLimit, MaxLimit) : 0f,
        float.IsFinite(v.Y) ? Math.Clamp(v.Y, MinLimit, MaxLimit) : 0f,
        float.IsFinite(v.Z) ? Math.Clamp(v.Z, MinLimit, MaxLimit) : 0f);

    private static float WrapAngle(float a)
    {
        if (!float.IsFinite(a)) return 0f;
        while (a > 180f) a -= 360f;
        while (a < -180f) a += 360f;
        return a;
    }

    private static bool Approx(Vector3 a, Vector3 b, float eps) =>
        MathF.Abs(a.X - b.X) < eps && MathF.Abs(a.Y - b.Y) < eps && MathF.Abs(a.Z - b.Z) < eps;
}

public sealed class CustomizeTemplate
{
    public const int CurrentVersion = 7;

    public int Version { get; set; } = CurrentVersion;
    public Guid UniqueId { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Template";
    public DateTimeOffset CreationDate { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset ModifiedDate { get; set; } = DateTimeOffset.UtcNow;
    public string? FilePath { get; set; }
    public bool IsWriteProtected { get; set; }

    public Dictionary<string, CustomizeBoneTransform> Bones { get; set; } = new(StringComparer.Ordinal);

    public int EditedBoneCount => Bones.Values.Count(b => b.IsEdited());

    public Dictionary<string, CustomizeBoneTransform> CloneEditedBones()
    {
        var copy = new Dictionary<string, CustomizeBoneTransform>(StringComparer.Ordinal);
        foreach (var (bone, tf) in Bones)
        {
            if (tf.IsEdited())
                copy[bone] = tf.Clone();
        }
        return copy;
    }
}

public sealed class CustomizeProfile
{
    public Guid UniqueId { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "Profile";
    public bool Enabled { get; set; }
    public int Priority { get; set; }
    public string? FilePath { get; set; }
    public List<Guid> TemplateIds { get; set; } = new();
    public HashSet<Guid> DisabledTemplateIds { get; set; } = new();

    /// <summary>
    /// Resolves all enabled templates in this profile in order (later templates override earlier ones per bone,
    /// matching Customize+ Armature.RebuildBoneTemplateBinding).
    /// </summary>
    public Dictionary<string, CustomizeBoneTransform> ResolveMergedBones(IReadOnlyDictionary<Guid, CustomizeTemplate> templates)
    {
        var merged = new Dictionary<string, CustomizeBoneTransform>(StringComparer.Ordinal);
        foreach (var id in TemplateIds)
        {
            if (DisabledTemplateIds.Contains(id))
                continue;
            if (!templates.TryGetValue(id, out var tpl))
                continue;

            foreach (var (bone, tf) in tpl.Bones)
            {
                if (tf.IsEdited())
                    merged[bone] = tf.Clone();
            }
        }
        return merged;
    }
}

public sealed class CustomizePlusLibrary
{
    public string? ConfigDirectory { get; set; }
    public List<CustomizeProfile> Profiles { get; set; } = new();
    public List<CustomizeTemplate> Templates { get; set; } = new();
}

/// <summary>
/// Read-only scanner, importer, and exporter for Aether-Tools/CustomizePlus
/// templates (.json), profiles (.json), and GZip+Base64 clipboard sharing strings.
/// </summary>
public static class CustomizePlusService
{
    private static readonly JsonSerializerOptions PrettyJsonOpts = new() { WriteIndented = true };
    private static readonly JsonDocumentOptions ReadOpts = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public static string LocalTemplatesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XivCharViewer",
        "CustomizePlus",
        "templates");

    public static string? AutoDetectConfigDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string[] candidates =
        [
            Path.Combine(appData, "XIVLauncher", "pluginConfigs", "CustomizePlus"),
            Path.Combine(appData, "XIVLauncher", "pluginConfigs", "CustomizePlus", "templates"),
            Path.Combine(appData, "XivCharViewer", "CustomizePlus")
        ];

        foreach (string dir in candidates)
        {
            if (Directory.Exists(dir))
                return dir;
        }

        return Path.Combine(appData, "XivCharViewer", "CustomizePlus");
    }

    /// <summary>
    /// Scans Customize+ templates and profiles from both the configured Customize+ directory
    /// and XivCharViewer's local templates folder.
    /// </summary>
    public static CustomizePlusLibrary ScanLibrary(string? customizePlusDir)
    {
        var lib = new CustomizePlusLibrary { ConfigDirectory = customizePlusDir };
        var templatesById = new Dictionary<Guid, CustomizeTemplate>();
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void ScanTemplateDir(string? dir)
        {
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                return;

            foreach (string file in Directory.EnumerateFiles(dir, "*.json", SearchOption.TopDirectoryOnly))
            {
                string full = Path.GetFullPath(file);
                if (!seenFiles.Add(full)) continue;

                try
                {
                    var tpl = LoadTemplateFile(full);
                    if (tpl is not null)
                    {
                        templatesById[tpl.UniqueId] = tpl;
                        lib.Templates.Add(tpl);
                    }
                }
                catch
                {
                    // Skip unreadable / non-template JSON files
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(customizePlusDir) && Directory.Exists(customizePlusDir))
        {
            string tplSub = Path.Combine(customizePlusDir, "templates");
            if (Directory.Exists(tplSub))
                ScanTemplateDir(tplSub);
            else
                ScanTemplateDir(customizePlusDir);

            string profSub = Path.Combine(customizePlusDir, "profiles");
            if (Directory.Exists(profSub))
            {
                foreach (string file in Directory.EnumerateFiles(profSub, "*.json", SearchOption.TopDirectoryOnly))
                {
                    try
                    {
                        var profile = LoadProfileFile(file);
                        if (profile is not null)
                            lib.Profiles.Add(profile);
                    }
                    catch
                    {
                        // Skip invalid profile JSON
                    }
                }
            }
        }

        // Also scan XivCharViewer's own saved templates
        ScanTemplateDir(LocalTemplatesDirectory);

        lib.Templates.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        lib.Profiles.Sort((a, b) =>
        {
            int en = b.Enabled.CompareTo(a.Enabled);
            return en != 0 ? en : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        });

        return lib;
    }

    public static CustomizeTemplate? LoadTemplateFile(string filePath)
    {
        string text = File.ReadAllText(filePath);
        var tpl = ParseTemplateJson(text, Path.GetFileNameWithoutExtension(filePath));
        if (tpl is not null)
            tpl.FilePath = filePath;
        return tpl;
    }

    public static CustomizeProfile? LoadProfileFile(string filePath)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(filePath), ReadOpts);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            return null;

        if (!TryGetPropertyIgnoreCase(root, "Templates", out var templatesEl) || templatesEl.ValueKind != JsonValueKind.Array)
            return null;

        var profile = new CustomizeProfile
        {
            FilePath = filePath,
            Name = TryGetString(root, "Name") ?? Path.GetFileNameWithoutExtension(filePath),
            Enabled = TryGetBool(root, "Enabled") ?? false,
            Priority = TryGetInt(root, "Priority") ?? 0
        };

        if (TryGetString(root, "UniqueId") is string uidStr && Guid.TryParse(uidStr, out var uid))
            profile.UniqueId = uid;

        foreach (var entry in templatesEl.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;
            string? tidStr = TryGetString(entry, "TemplateId");
            if (string.IsNullOrWhiteSpace(tidStr) || !Guid.TryParse(tidStr, out var tid))
                continue;

            profile.TemplateIds.Add(tid);
            if (TryGetBool(entry, "Disabled") == true)
                profile.DisabledTemplateIds.Add(tid);
        }

        return profile;
    }

    /// <summary>
    /// Imports a Customize+ clipboard Base64 string (GZip with prepended version byte inside stream)
    /// OR raw Customize+ template/bones JSON.
    /// </summary>
    public static CustomizeTemplate ImportFromBase64OrJson(string input, string defaultName = "Imported Template")
    {
        string trimmed = input.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new FormatException("Empty Customize+ string.");

        // Raw JSON pasted directly
        if (trimmed.StartsWith('{') || trimmed.StartsWith('['))
        {
            var raw = ParseTemplateJson(trimmed, defaultName);
            if (raw is not null)
                return raw;
            throw new FormatException("Invalid Customize+ JSON.");
        }

        // Customize+ Base64Helper format: Base64 -> GZip -> [versionByte][UTF-8 JSON]
        byte[] compressed = Convert.FromBase64String(trimmed);
        using var ms = new MemoryStream(compressed);
        using var gz = new GZipStream(ms, CompressionMode.Decompress);
        using var outMs = new MemoryStream();
        gz.CopyTo(outMs);

        byte[] decompressed = outMs.ToArray();
        if (decompressed.Length < 2)
            throw new FormatException("Decompressed Customize+ payload is too short.");

        byte versionByte = decompressed[0];
        string json = Encoding.UTF8.GetString(decompressed, 1, decompressed.Length - 1);

        var parsed = ParseTemplateJson(json, defaultName);
        if (parsed is null)
            throw new FormatException($"Could not parse Customize+ payload (v{versionByte}).");

        if (parsed.Version <= 0)
            parsed.Version = versionByte;
        return parsed;
    }

    /// <summary>
    /// Exports a CustomizeTemplate to a 100% Customize+-compatible Base64 clipboard string
    /// (GZip stream containing leading Template.Version byte 7 + compact UTF-8 JSON).
    /// </summary>
    public static string ExportTemplateToBase64(CustomizeTemplate template)
    {
        string compactJson = SerializeTemplateJson(template, indented: false);
        byte[] jsonBytes = Encoding.UTF8.GetBytes(compactJson);

        using var compressed = new MemoryStream();
        using (var gz = new GZipStream(compressed, CompressionMode.Compress))
        {
            gz.WriteByte((byte)CustomizeTemplate.CurrentVersion);
            gz.Write(jsonBytes, 0, jsonBytes.Length);
        }

        return Convert.ToBase64String(compressed.ToArray());
    }

    public static string SerializeTemplateJson(CustomizeTemplate template, bool indented = true)
    {
        var bonesObj = new JsonObject();
        foreach (var (boneName, tf) in template.Bones)
        {
            if (!tf.IsEdited(includePropagationFlags: true))
                continue;

            var b = new JsonObject
            {
                ["Translation"] = MakeVec3Obj(tf.Translation),
                ["Rotation"] = MakeVec3Obj(tf.Rotation),
                ["Scaling"] = MakeVec3Obj(tf.Scaling),
                ["PropagateTranslation"] = tf.PropagateTranslation,
                ["PropagateRotation"] = tf.PropagateRotation,
                ["PropagateScale"] = tf.PropagateScale,
                ["ChildScalingIndependent"] = tf.ChildScalingIndependent
            };

            if (tf.ChildScalingIndependent)
                b["ChildScaling"] = MakeVec3Obj(tf.ChildScaling);

            bonesObj[boneName] = b;
        }

        var root = new JsonObject
        {
            ["Version"] = CustomizeTemplate.CurrentVersion,
            ["UniqueId"] = template.UniqueId.ToString(),
            ["CreationDate"] = template.CreationDate,
            ["ModifiedDate"] = DateTimeOffset.UtcNow,
            ["Name"] = string.IsNullOrWhiteSpace(template.Name) ? "Template" : template.Name,
            ["Bones"] = bonesObj,
            ["IsWriteProtected"] = template.IsWriteProtected,
            ["Source"] = 0
        };

        return indented
            ? root.ToJsonString(PrettyJsonOpts)
            : root.ToJsonString();
    }

    /// <summary>
    /// Saves a Customize+ v7 template JSON file (into XivCharViewer's local templates folder by default).
    /// </summary>
    public static string SaveTemplateFile(CustomizeTemplate template, string? targetDirectory = null)
    {
        string dir = string.IsNullOrWhiteSpace(targetDirectory) ? LocalTemplatesDirectory : targetDirectory;
        Directory.CreateDirectory(dir);

        if (template.UniqueId == Guid.Empty)
            template.UniqueId = Guid.NewGuid();

        string path = Path.Combine(dir, $"{template.UniqueId}.json");
        template.FilePath = path;
        template.ModifiedDate = DateTimeOffset.UtcNow;
        File.WriteAllText(path, SerializeTemplateJson(template, indented: true));
        return path;
    }

    public static CustomizeTemplate? ParseTemplateJson(string json, string fallbackName = "Template")
    {
        using var doc = JsonDocument.Parse(json, ReadOpts);
        var root = doc.RootElement;

        // Edited-bones clipboard list (Base64Helper.ExportEditedBonesToBase64 -> version byte 1 + JSON array)
        if (root.ValueKind == JsonValueKind.Array)
        {
            var tpl = new CustomizeTemplate
            {
                Version = CustomizeTemplate.CurrentVersion,
                Name = fallbackName
            };

            foreach (var item in root.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                string? boneName = TryGetString(item, "BoneCodeName") ?? TryGetString(item, "BoneName");
                if (string.IsNullOrWhiteSpace(boneName)) continue;

                var tf = ParseBoneTransform(item);
                if (tf.IsEdited(includePropagationFlags: true))
                    tpl.Bones[boneName] = tf;
            }

            return tpl.Bones.Count > 0 ? tpl : null;
        }

        if (root.ValueKind != JsonValueKind.Object)
            return null;

        // Standard v4..v7 Template JSON or IPCCharacterProfile JSON (both contain "Bones" object!)
        if (!TryGetPropertyIgnoreCase(root, "Bones", out var bonesEl) || bonesEl.ValueKind != JsonValueKind.Object)
            return null;

        var template = new CustomizeTemplate
        {
            Version = TryGetInt(root, "Version") ?? CustomizeTemplate.CurrentVersion,
            Name = TryGetString(root, "Name") ?? fallbackName,
            IsWriteProtected = TryGetBool(root, "IsWriteProtected") ?? false
        };

        if (TryGetString(root, "UniqueId") is string uidStr && Guid.TryParse(uidStr, out var uid))
            template.UniqueId = uid;

        if (TryGetString(root, "CreationDate") is string cd && DateTimeOffset.TryParse(cd, out var created))
            template.CreationDate = created;

        if (TryGetString(root, "ModifiedDate") is string md && DateTimeOffset.TryParse(md, out var modified))
            template.ModifiedDate = modified;

        foreach (var prop in bonesEl.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object) continue;
            string boneName = BrioPoseService.SanitizeBoneName(prop.Name);
            var tf = ParseBoneTransform(prop.Value);
            template.Bones[boneName] = tf;
        }

        return template;
    }

    public static string? GetMirrorBoneName(string boneName)
    {
        if (boneName.EndsWith("_l", StringComparison.Ordinal))
            return boneName[..^2] + "_r";
        if (boneName.EndsWith("_r", StringComparison.Ordinal))
            return boneName[..^2] + "_l";
        return null;
    }

    private static CustomizeBoneTransform ParseBoneTransform(JsonElement el)
    {
        var tf = new CustomizeBoneTransform();

        if (TryGetVec3(el, "Translation", out var trans) || TryGetVec3(el, "Position", out trans))
            tf.Translation = trans;

        if (TryGetVec3(el, "Rotation", out var rot))
            tf.Rotation = rot;

        if (TryGetVec3(el, "Scaling", out var sc) || TryGetVec3(el, "Scale", out sc))
            tf.Scaling = sc;

        if (TryGetVec3(el, "ChildScaling", out var csc))
            tf.ChildScaling = csc;

        tf.PropagateTranslation = TryGetBool(el, "PropagateTranslation") ?? false;
        tf.PropagateRotation = TryGetBool(el, "PropagateRotation") ?? false;
        tf.PropagateScale = TryGetBool(el, "PropagateScale") ?? false;
        tf.ChildScalingIndependent = TryGetBool(el, "ChildScalingIndependent") ?? false;

        tf.Sanitize();
        return tf;
    }

    private static JsonObject MakeVec3Obj(Vector3 v) => new()
    {
        ["X"] = v.X,
        ["Y"] = v.Y,
        ["Z"] = v.Z
    };

    private static bool TryGetVec3(JsonElement obj, string name, out Vector3 v)
    {
        v = Vector3.Zero;
        if (!TryGetPropertyIgnoreCase(obj, name, out var el) || el.ValueKind != JsonValueKind.Object)
            return false;

        if (TryGetFloat(el, "X", out float x) &&
            TryGetFloat(el, "Y", out float y) &&
            TryGetFloat(el, "Z", out float z))
        {
            v = new Vector3(x, y, z);
            return true;
        }

        return false;
    }

    private static bool TryGetPropertyIgnoreCase(JsonElement obj, string name, out JsonElement val)
    {
        if (obj.TryGetProperty(name, out val))
            return true;
        foreach (var p in obj.EnumerateObject())
        {
            if (p.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                val = p.Value;
                return true;
            }
        }
        val = default;
        return false;
    }

    private static string? TryGetString(JsonElement obj, string name)
        => TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static int? TryGetInt(JsonElement obj, string name)
        => TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int v) ? v : null;

    private static bool? TryGetBool(JsonElement obj, string name)
        => TryGetPropertyIgnoreCase(obj, name, out var el) && (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False)
            ? el.GetBoolean()
            : null;

    private static bool TryGetFloat(JsonElement obj, string name, out float v)
    {
        if (TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out v))
            return true;
        v = 0f;
        return false;
    }
}
