using System.Globalization;
using System.Numerics;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace XivViewer.Core.Services;

public enum BrioPoseScope
{
    Full = 0,
    BodyOnly = 1,
    ExpressionOnly = 2
}

public sealed class BrioImportOptions
{
    public BrioPoseScope Scope { get; set; } = BrioPoseScope.Full;
    public bool ApplyRotation { get; set; } = true;
    public bool ApplyPosition { get; set; } = false;
    public bool ApplyScale { get; set; } = false;

    public BrioImportOptions Clone() => new()
    {
        Scope = Scope,
        ApplyRotation = ApplyRotation,
        ApplyPosition = ApplyPosition,
        ApplyScale = ApplyScale
    };
}

public sealed class BrioBoneTransform
{
    public Vector3 Position { get; set; } = Vector3.Zero;
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Scale { get; set; } = Vector3.One;

    public bool HasPosition { get; set; }
    public bool HasRotation { get; set; }
    public bool HasScale { get; set; }
}

public sealed class BrioPoseData
{
    public int FileVersion { get; set; } = 3;
    public string TypeName { get; set; } = "Brio Pose";
    public string Name { get; set; } = "Pose";
    public string? FilePath { get; set; }
    public int ModelId { get; set; }
    public string? RaceSexId { get; set; }
    public int? FaceId { get; set; }
    public bool IsLegacyCmTool { get; set; }

    public Dictionary<string, BrioBoneTransform> Bones { get; set; } = new(StringComparer.Ordinal);
}

public sealed class BrioPoseFileEntry
{
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string Extension { get; set; } = ".pose";
    public string RelativeFolder { get; set; } = string.Empty;
    public DateTime LastModified { get; set; }
}

/// <summary>
/// Read-only importer and exporter for Brio (.pose v1/v2/v3), Anamnesis (.pose),
/// and legacy CMTool (.cmp) FFXIV character pose files.
/// </summary>
public static class BrioPoseService
{
    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonDocumentOptions ReadOpts = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public static string LocalPosesDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "XivCharViewer",
        "Poses");

    /// <summary>
    /// Maps legacy Anamnesis / CMTool friendly bone names to official FFXIV skeleton bone names.
    /// </summary>
    private static readonly Dictionary<string, string> AnamnesisToGameMap = new(StringComparer.OrdinalIgnoreCase)
    {
        // Body
        ["Root"] = "n_root",
        ["Abdomen"] = "n_hara",
        ["Throw"] = "n_throw",
        ["Waist"] = "j_kosi",
        ["SpineA"] = "j_sebo_a",
        ["LegLeft"] = "j_asi_a_l",
        ["LegRight"] = "j_asi_a_r",
        ["HolsterLeft"] = "j_buki2_kosi_l",
        ["HolsterRight"] = "j_buki2_kosi_r",
        ["SheatheLeft"] = "j_buki_kosi_l",
        ["SheatheRight"] = "j_buki_kosi_r",
        ["SpineB"] = "j_sebo_b",
        ["ClothBackALeft"] = "j_sk_b_a_l",
        ["ClothBackARight"] = "j_sk_b_a_r",
        ["ClothFrontALeft"] = "j_sk_f_a_l",
        ["ClothFrontARight"] = "j_sk_f_a_r",
        ["ClothSideALeft"] = "j_sk_s_a_l",
        ["ClothSideARight"] = "j_sk_s_a_r",
        ["KneeLeft"] = "j_asi_b_l",
        ["KneeRight"] = "j_asi_b_r",
        ["BreastLeft"] = "j_mune_l",
        ["BreastRight"] = "j_mune_r",
        ["SpineC"] = "j_sebo_c",
        ["ClothBackBLeft"] = "j_sk_b_b_l",
        ["ClothBackBRight"] = "j_sk_b_b_r",
        ["ClothFrontBLeft"] = "j_sk_f_b_l",
        ["ClothFrontBRight"] = "j_sk_f_b_r",
        ["ClothSideBLeft"] = "j_sk_s_b_l",
        ["ClothSideBRight"] = "j_sk_s_b_r",
        ["CalfLeft"] = "j_asi_c_l",
        ["CalfRight"] = "j_asi_c_r",
        ["ScabbardLeft"] = "j_buki_sebo_l",
        ["ScabbardRight"] = "j_buki_sebo_r",
        ["Neck"] = "j_kubi",
        ["ClavicleLeft"] = "j_sako_l",
        ["ClavicleRight"] = "j_sako_r",
        ["ClothBackCLeft"] = "j_sk_b_c_l",
        ["ClothBackCRight"] = "j_sk_b_c_r",
        ["ClothFrontCLeft"] = "j_sk_f_c_l",
        ["ClothFrontCRight"] = "j_sk_f_c_r",
        ["ClothSideCLeft"] = "j_sk_s_c_l",
        ["ClothSideCRight"] = "j_sk_s_c_r",
        ["PoleynLeft"] = "n_hizasoubi_l",
        ["PoleynRight"] = "n_hizasoubi_r",
        ["FootLeft"] = "j_asi_d_l",
        ["FootRight"] = "j_asi_d_r",
        ["Head"] = "j_kao",
        ["ArmLeft"] = "j_ude_a_l",
        ["ArmRight"] = "j_ude_a_r",
        ["PauldronLeft"] = "n_kataarmor_l",
        ["PauldronRight"] = "n_kataarmor_r",
        ["ToesLeft"] = "j_asi_e_l",
        ["ToesRight"] = "j_asi_e_r",
        ["HairA"] = "j_kami_a",
        ["HairFrontLeft"] = "j_kami_f_l",
        ["HairFrontRight"] = "j_kami_f_r",
        ["EarLeft"] = "j_mimi_l",
        ["EarRight"] = "j_mimi_r",
        ["ForearmLeft"] = "j_ude_b_l",
        ["ForearmRight"] = "j_ude_b_r",
        ["ShoulderLeft"] = "n_hkata_l",
        ["ShoulderRight"] = "n_hkata_r",
        ["HairB"] = "j_kami_b",
        ["HandLeft"] = "j_te_l",
        ["HandRight"] = "j_te_r",
        ["ShieldLeft"] = "n_buki_tate_l",
        ["ShieldRight"] = "n_buki_tate_r",
        ["EarringALeft"] = "n_ear_a_l",
        ["EarringARight"] = "n_ear_a_r",
        ["ElbowLeft"] = "n_hhiji_l",
        ["ElbowRight"] = "n_hhiji_r",
        ["CouterLeft"] = "n_hijisoubi_l",
        ["CouterRight"] = "n_hijisoubi_r",
        ["WristLeft"] = "n_hte_l",
        ["WristRight"] = "n_hte_r",
        ["IndexALeft"] = "j_hito_a_l",
        ["IndexARight"] = "j_hito_a_r",
        ["PinkyALeft"] = "j_ko_a_l",
        ["PinkyARight"] = "j_ko_a_r",
        ["RingALeft"] = "j_kusu_a_l",
        ["RingARight"] = "j_kusu_a_r",
        ["MiddleALeft"] = "j_naka_a_l",
        ["MiddleARight"] = "j_naka_a_r",
        ["ThumbALeft"] = "j_oya_a_l",
        ["ThumbARight"] = "j_oya_a_r",
        ["WeaponLeft"] = "n_buki_l",
        ["WeaponRight"] = "n_buki_r",
        ["EarringBLeft"] = "n_ear_b_l",
        ["EarringBRight"] = "n_ear_b_r",
        ["IndexBLeft"] = "j_hito_b_l",
        ["IndexBRight"] = "j_hito_b_r",
        ["PinkyBLeft"] = "j_ko_b_l",
        ["PinkyBRight"] = "j_ko_b_r",
        ["RingBLeft"] = "j_kusu_b_l",
        ["RingBRight"] = "j_kusu_b_r",
        ["MiddleBLeft"] = "j_naka_b_l",
        ["MiddleBRight"] = "j_naka_b_r",
        ["ThumbBLeft"] = "j_oya_b_l",
        ["ThumbBRight"] = "j_oya_b_r",
        ["TailA"] = "n_sippo_a",
        ["TailB"] = "n_sippo_b",
        ["TailC"] = "n_sippo_c",
        ["TailD"] = "n_sippo_d",
        ["TailE"] = "n_sippo_e",

        // Head & Face
        ["RootHead"] = "j_kao",
        ["Jaw"] = "j_ago",
        ["EyelidLowerLeft"] = "j_f_dmab_l",
        ["EyelidLowerRight"] = "j_f_dmab_r",
        ["EyeLeft"] = "j_f_eye_l",
        ["EyeRight"] = "j_f_eye_r",
        ["Nose"] = "j_f_hana",
        ["CheekLeft"] = "j_f_hoho_l",
        ["CheekRight"] = "j_f_hoho_r",
        ["LipsLeft"] = "j_f_lip_l",
        ["LipsRight"] = "j_f_lip_r",
        ["EyebrowLeft"] = "j_f_mayu_l",
        ["EyebrowRight"] = "j_f_mayu_r",
        ["Bridge"] = "j_f_memoto",
        ["BrowLeft"] = "j_f_miken_l",
        ["BrowRight"] = "j_f_miken_r",
        ["LipUpperA"] = "j_f_ulip_a",
        ["EyelidUpperLeft"] = "j_f_umab_l",
        ["EyelidUpperRight"] = "j_f_umab_r",
        ["LipLowerA"] = "j_f_dlip_a",
        ["LipUpperB"] = "j_f_ulip_b",
        ["LipLowerB"] = "j_f_dlip_b",

        // Viera Ears
        ["VieraEar01ALeft"] = "j_zera_a_l",
        ["VieraEar01ARight"] = "j_zera_a_r",
        ["VieraEar01BLeft"] = "j_zera_b_l",
        ["VieraEar01BRight"] = "j_zera_b_r",
        ["VieraEar02ALeft"] = "j_zerb_a_l",
        ["VieraEar02ARight"] = "j_zerb_a_r",
        ["VieraEar02BLeft"] = "j_zerb_b_l",
        ["VieraEar02BRight"] = "j_zerb_b_r",
        ["VieraEar03ALeft"] = "j_zerc_a_l",
        ["VieraEar03ARight"] = "j_zerc_a_r",
        ["VieraEar03BLeft"] = "j_zerc_b_l",
        ["VieraEar03BRight"] = "j_zerc_b_r",
        ["VieraEar04ALeft"] = "j_zerd_a_l",
        ["VieraEar04ARight"] = "j_zerd_a_r",
        ["VieraEar04BLeft"] = "j_zerd_b_l",
        ["VieraEar04BRight"] = "j_zerd_b_r",
        ["VieraLipLowerA"] = "j_f_dlip_a",
        ["VieraLipUpperB"] = "j_f_ulip_b",
        ["VieraLipLowerB"] = "j_f_dlip_b",

        // Hrothgar Faces
        ["HrothWhiskersLeft"] = "j_f_hige_l",
        ["HrothWhiskersRight"] = "j_f_hige_r",
        ["HrothEyebrowLeft"] = "j_f_mayu_l",
        ["HrothEyebrowRight"] = "j_f_mayu_r",
        ["HrothBridge"] = "j_f_memoto",
        ["HrothBrowLeft"] = "j_f_miken_l",
        ["HrothBrowRight"] = "j_f_miken_r",
        ["HrothJawUpper"] = "j_f_uago",
        ["HrothLipUpper"] = "j_f_ulip",
        ["HrothEyelidUpperLeft"] = "j_f_umab_l",
        ["HrothEyelidUpperRight"] = "j_f_umab_r",
        ["HrothLipsLeft"] = "n_f_lip_l",
        ["HrothLipsRight"] = "n_f_lip_r",
        ["HrothLipUpperLeft"] = "n_f_ulip_l",
        ["HrothLipUpperRight"] = "n_f_ulip_r",
        ["HrothLipLower"] = "j_f_dlip",
    };

    public static string SanitizeBoneName(string name)
        => AnamnesisToGameMap.TryGetValue(name, out var mapped) ? mapped : name;

    /// <summary>
    /// Returns true for facial expression / head-detail bones (used by BodyOnly & ExpressionOnly scopes).
    /// </summary>
    public static bool IsExpressionBone(string boneName)
    {
        if (string.IsNullOrEmpty(boneName))
            return false;

        return boneName.StartsWith("j_f_", StringComparison.Ordinal) ||
               boneName.StartsWith("n_f_", StringComparison.Ordinal) ||
               boneName == "j_ago" ||
               boneName.StartsWith("j_mimi_", StringComparison.Ordinal) ||
               boneName.StartsWith("j_zer", StringComparison.Ordinal) ||
               boneName.StartsWith("j_kami_", StringComparison.Ordinal) ||
               boneName.StartsWith("j_ex_h", StringComparison.Ordinal);
    }

    public static bool ShouldApplyBoneForScope(string boneName, BrioPoseScope scope) => scope switch
    {
        BrioPoseScope.Full => true,
        BrioPoseScope.BodyOnly => !IsExpressionBone(boneName),
        BrioPoseScope.ExpressionOnly => IsExpressionBone(boneName),
        _ => true
    };

    /// <summary>
    /// Auto-detects Brio or Anamnesis pose libraries on the local PC.
    /// Checks Brio.json Library sources first, then standard Documents & XIVLauncher paths.
    /// </summary>
    public static string? AutoDetectPosesDirectory()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

        // 1. Check Brio's Dalamud config for configured Library FileSystemSource folders
        string brioCfg = Path.Combine(appData, "XIVLauncher", "pluginConfigs", "Brio.json");
        if (File.Exists(brioCfg))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(brioCfg), ReadOpts);
                if (doc.RootElement.TryGetProperty("Library", out var lib) &&
                    lib.TryGetProperty("Files", out var files) &&
                    files.ValueKind == JsonValueKind.Array)
                {
                    foreach (var entry in files.EnumerateArray())
                    {
                        if (entry.TryGetProperty("Path", out var pathEl) && pathEl.ValueKind == JsonValueKind.String)
                        {
                            string? p = pathEl.GetString();
                            if (!string.IsNullOrWhiteSpace(p) && Directory.Exists(p))
                                return p;
                        }
                    }
                }
            }
            catch
            {
                // Fall through to standard paths
            }
        }

        string[] candidates =
        [
            Path.Combine(docs, "Brio", "Poses"),
            Path.Combine(appData, "XIVLauncher", "pluginConfigs", "Brio", "Poses"),
            Path.Combine(docs, "Anamnesis", "Poses"),
            Path.Combine(appData, "Anamnesis", "Poses"),
            LocalPosesDirectory
        ];

        foreach (string dir in candidates)
        {
            if (Directory.Exists(dir))
                return dir;
        }

        return LocalPosesDirectory;
    }

    /// <summary>
    /// Scans one or more directories for Brio/Anamnesis (.pose) and legacy CMTool (.cmp) files.
    /// </summary>
    public static List<BrioPoseFileEntry> ScanPoseFiles(params string?[] directories)
    {
        var results = new List<BrioPoseFileEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string? root in directories)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
                    .Where(f => f.EndsWith(".pose", StringComparison.OrdinalIgnoreCase) ||
                                f.EndsWith(".cmp", StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                continue;
            }

            foreach (string file in files)
            {
                string full = Path.GetFullPath(file);
                if (!seen.Add(full))
                    continue;

                string relDir = Path.GetRelativePath(root, Path.GetDirectoryName(full) ?? root);
                if (relDir == ".") relDir = string.Empty;

                results.Add(new BrioPoseFileEntry
                {
                    Name = Path.GetFileNameWithoutExtension(full),
                    FilePath = full,
                    Extension = Path.GetExtension(full).ToLowerInvariant(),
                    RelativeFolder = relDir,
                    LastModified = File.GetLastWriteTime(full)
                });
            }
        }

        results.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return results;
    }

    public static BrioPoseData LoadPoseFile(string filePath)
    {
        string text = File.ReadAllText(filePath);
        bool isCmp = filePath.EndsWith(".cmp", StringComparison.OrdinalIgnoreCase);
        var pose = ParsePoseJson(text, Path.GetFileNameWithoutExtension(filePath), isCmp);
        pose.FilePath = filePath;
        return pose;
    }

    /// <summary>
    /// Parses a Brio (.pose), Anamnesis (.pose), or legacy CMTool (.cmp) JSON string.
    /// </summary>
    public static BrioPoseData ParsePoseJson(string json, string name = "Pose", bool isCmToolHint = false)
    {
        using var doc = JsonDocument.Parse(json, ReadOpts);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new FormatException("Invalid pose JSON root.");

        // Modern Brio / Anamnesis .pose format has a "Bones" object
        if (TryGetPropertyIgnoreCase(root, "Bones", out var bonesEl) && bonesEl.ValueKind == JsonValueKind.Object)
        {
            var pose = new BrioPoseData
            {
                Name = name,
                FileVersion = TryGetInt(root, "FileVersion") ?? 3,
                TypeName = TryGetString(root, "TypeName") ?? TryGetString(root, "FileExtension") ?? "Brio Pose",
                ModelId = TryGetInt(root, "ModelId") ?? 0,
                RaceSexId = TryGetString(root, "RaceSexId"),
                FaceId = TryGetInt(root, "FaceID") ?? TryGetInt(root, "FaceId")
            };

            foreach (var prop in bonesEl.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Object)
                    continue;

                string boneName = SanitizeBoneName(prop.Name);
                var bone = new BrioBoneTransform();

                if (TryGetPropertyIgnoreCase(prop.Value, "Position", out var posEl) && TryParseVector3(posEl, out var pos))
                {
                    bone.Position = pos;
                    bone.HasPosition = true;
                }

                if (TryGetPropertyIgnoreCase(prop.Value, "Rotation", out var rotEl) && TryParseQuaternion(rotEl, out var rot))
                {
                    bone.Rotation = rot;
                    bone.HasRotation = true;
                }

                if (TryGetPropertyIgnoreCase(prop.Value, "Scale", out var scaleEl) && TryParseVector3(scaleEl, out var scale))
                {
                    bone.Scale = scale;
                    bone.HasScale = scale.LengthSquared() > 0.00001f;
                }

                if (bone.HasPosition || bone.HasRotation || bone.HasScale)
                    pose.Bones[boneName] = bone;
            }

            return pose;
        }

        // Legacy CMTool (.cmp) flat JSON with hex-byte rotation & *Size scale strings
        if (isCmToolHint || TryGetPropertyIgnoreCase(root, "SpineA", out _) || TryGetPropertyIgnoreCase(root, "Abdomen", out _))
        {
            return ParseLegacyCmToolPose(root, name);
        }

        throw new FormatException("Unrecognized pose JSON format (missing 'Bones' section).");
    }

    private static BrioPoseData ParseLegacyCmToolPose(JsonElement root, string name)
    {
        var pose = new BrioPoseData
        {
            Name = name,
            FileVersion = 1,
            TypeName = "CMTool Pose",
            IsLegacyCmTool = true
        };

        int? fileRace = null;
        if (TryGetString(root, "Race") is string raceStr && int.TryParse(raceStr, out int r))
            fileRace = r;

        var rawStrings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var prop in root.EnumerateObject())
        {
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                string? val = prop.Value.GetString();
                if (!string.IsNullOrWhiteSpace(val) && !val.Equals("null", StringComparison.OrdinalIgnoreCase))
                    rawStrings[prop.Name] = val;
            }
        }

        foreach (var (key, hexVal) in rawStrings)
        {
            if (key.Equals("Race", StringComparison.OrdinalIgnoreCase) ||
                key.Equals("Type", StringComparison.OrdinalIgnoreCase) ||
                key.EndsWith("Size", StringComparison.OrdinalIgnoreCase))
                continue;

            if (key.StartsWith("Hroth", StringComparison.OrdinalIgnoreCase) && fileRace.HasValue && fileRace.Value != 7)
                continue;
            if (key.StartsWith("Viera", StringComparison.OrdinalIgnoreCase) && fileRace.HasValue && fileRace.Value != 8)
                continue;

            if (!AnamnesisToGameMap.TryGetValue(key, out string? gameBone))
                continue;

            var bone = new BrioBoneTransform();

            if (TryParseHexQuaternion(hexVal, out var q))
            {
                bone.Rotation = q;
                bone.HasRotation = true;
            }

            if (rawStrings.TryGetValue(key + "Size", out var sizeHex) && TryParseHexVector3(sizeHex, out var sc))
            {
                bone.Scale = sc;
                bone.HasScale = sc.LengthSquared() > 0.00001f;
            }

            if (bone.HasRotation || bone.HasScale)
                pose.Bones[gameBone] = bone;
        }

        return pose;
    }

    /// <summary>
    /// Serializes a dictionary of Model-Space bone transforms into a Brio v3 .pose JSON document
    /// that can be loaded directly inside FFXIV via Brio.
    /// </summary>
    public static string ExportPoseJson(
        IReadOnlyDictionary<string, BrioBoneTransform> modelSpaceBones,
        string? raceSexId = null,
        int? faceId = null)
    {
        var root = new JsonObject
        {
            ["FileExtension"] = ".pose",
            ["FileVersion"] = 3,
            ["TypeName"] = "Brio Pose",
            ["ModelId"] = 0,
            ["RaceSexId"] = raceSexId is not null ? JsonValue.Create(raceSexId) : null,
            ["FaceID"] = faceId.HasValue ? JsonValue.Create(faceId.Value) : null,
            ["ModelDifference"] = MakeBoneJson(Vector3.Zero, Quaternion.Identity, Vector3.Zero),
            ["ModelAbsoluteValues"] = MakeBoneJson(Vector3.Zero, Quaternion.Identity, Vector3.One),
            ["Position"] = FormatVec3(Vector3.Zero),
            ["Rotation"] = FormatQuat(Quaternion.Identity),
            ["Scale"] = FormatVec3(Vector3.One)
        };

        var bonesObj = new JsonObject();
        foreach (var (boneName, b) in modelSpaceBones)
        {
            bonesObj[boneName] = MakeBoneJson(b.Position, b.Rotation, b.Scale);
        }

        root["Bones"] = bonesObj;
        root["MainHand"] = new JsonObject();
        root["OffHand"] = new JsonObject();
        root["Prop"] = new JsonObject();
        root["Ornament"] = new JsonObject();

        return root.ToJsonString(WriteOpts);
    }

    public static string SavePoseFile(
        string filePath,
        IReadOnlyDictionary<string, BrioBoneTransform> modelSpaceBones,
        string? raceSexId = null,
        int? faceId = null)
    {
        if (!filePath.EndsWith(".pose", StringComparison.OrdinalIgnoreCase))
            filePath += ".pose";

        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        string json = ExportPoseJson(modelSpaceBones, raceSexId, faceId);
        File.WriteAllText(filePath, json);
        return filePath;
    }

    private static JsonObject MakeBoneJson(Vector3 pos, Quaternion rot, Vector3 scale) => new()
    {
        ["Position"] = FormatVec3(pos),
        ["Rotation"] = FormatQuat(rot),
        ["Scale"] = FormatVec3(scale)
    };

    private static string FormatVec3(Vector3 v) =>
        $"{v.X.ToString(CultureInfo.InvariantCulture)}, {v.Y.ToString(CultureInfo.InvariantCulture)}, {v.Z.ToString(CultureInfo.InvariantCulture)}";

    private static string FormatQuat(Quaternion q) =>
        $"{q.X.ToString(CultureInfo.InvariantCulture)}, {q.Y.ToString(CultureInfo.InvariantCulture)}, {q.Z.ToString(CultureInfo.InvariantCulture)}, {q.W.ToString(CultureInfo.InvariantCulture)}";

    private static bool TryParseVector3(JsonElement el, out Vector3 result)
    {
        result = Vector3.Zero;

        if (el.ValueKind == JsonValueKind.String)
        {
            string? s = el.GetString();
            if (string.IsNullOrWhiteSpace(s)) return false;
            var parts = s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 3) return false;
            if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) &&
                IsFinite(x, y, z))
            {
                result = new Vector3(x, y, z);
                return true;
            }
            return false;
        }

        if (el.ValueKind == JsonValueKind.Object)
        {
            if (TryGetFloat(el, "X", out float x) &&
                TryGetFloat(el, "Y", out float y) &&
                TryGetFloat(el, "Z", out float z) &&
                IsFinite(x, y, z))
            {
                result = new Vector3(x, y, z);
                return true;
            }
        }

        return false;
    }

    private static bool TryParseQuaternion(JsonElement el, out Quaternion result)
    {
        result = Quaternion.Identity;

        if (el.ValueKind == JsonValueKind.String)
        {
            string? s = el.GetString();
            if (string.IsNullOrWhiteSpace(s)) return false;
            var parts = s.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 4) return false;
            if (float.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) &&
                float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) &&
                float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) &&
                float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float w) &&
                IsFinite(x, y, z, w))
            {
                var q = new Quaternion(x, y, z, w);
                if (q.LengthSquared() < 1e-8f) return false;
                result = Quaternion.Normalize(q);
                return true;
            }
            return false;
        }

        if (el.ValueKind == JsonValueKind.Object)
        {
            if (TryGetFloat(el, "X", out float x) &&
                TryGetFloat(el, "Y", out float y) &&
                TryGetFloat(el, "Z", out float z) &&
                TryGetFloat(el, "W", out float w) &&
                IsFinite(x, y, z, w))
            {
                var q = new Quaternion(x, y, z, w);
                if (q.LengthSquared() < 1e-8f) return false;
                result = Quaternion.Normalize(q);
                return true;
            }
        }

        return false;
    }

    private static bool TryParseHexQuaternion(string hex, out Quaternion q)
    {
        q = Quaternion.Identity;
        if (!TryHexToBytes(hex, 16, out var bytes)) return false;
        float x = BitConverter.ToSingle(bytes, 0);
        float y = BitConverter.ToSingle(bytes, 4);
        float z = BitConverter.ToSingle(bytes, 8);
        float w = BitConverter.ToSingle(bytes, 12);
        if (!IsFinite(x, y, z, w)) return false;
        var raw = new Quaternion(x, y, z, w);
        if (raw.LengthSquared() < 1e-8f) return false;
        q = Quaternion.Normalize(raw);
        return true;
    }

    private static bool TryParseHexVector3(string hex, out Vector3 v)
    {
        v = Vector3.One;
        if (!TryHexToBytes(hex, 12, out var bytes)) return false;
        float x = BitConverter.ToSingle(bytes, 0);
        float y = BitConverter.ToSingle(bytes, 4);
        float z = BitConverter.ToSingle(bytes, 8);
        if (!IsFinite(x, y, z)) return false;
        v = new Vector3(x, y, z);
        return true;
    }

    private static bool TryHexToBytes(string hex, int expectedLen, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        var parts = hex.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length < expectedLen) return false;
        bytes = new byte[expectedLen];
        for (int i = 0; i < expectedLen; i++)
        {
            if (!byte.TryParse(parts[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out bytes[i]))
                return false;
        }
        return true;
    }

    private static bool IsFinite(float x, float y, float z) => float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(z);
    private static bool IsFinite(float x, float y, float z, float w) => IsFinite(x, y, z) && float.IsFinite(w);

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

    private static bool TryGetFloat(JsonElement obj, string name, out float v)
    {
        if (TryGetPropertyIgnoreCase(obj, name, out var el) && el.ValueKind == JsonValueKind.Number && el.TryGetSingle(out v))
            return true;
        v = 0f;
        return false;
    }
}
