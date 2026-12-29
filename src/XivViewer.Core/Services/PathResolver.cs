using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Resolves FFXIV internal SqPack paths for character body parts, faces, hairs, tails/ears and materials.
/// </summary>
public static class PathResolver
{
    public static int GetRaceCode(XivClan clan, XivGender gender)
    {
        return (clan, gender) switch
        {
            (XivClan.Midlander, XivGender.Male) => 101,
            (XivClan.Midlander, XivGender.Female) => 201,
            (XivClan.Highlander, XivGender.Male) => 301,
            (XivClan.Highlander, XivGender.Female) => 401,
            (XivClan.Wildwood or XivClan.Duskwight, XivGender.Male) => 501,
            (XivClan.Wildwood or XivClan.Duskwight, XivGender.Female) => 601,
            (XivClan.SeekerOfTheSun or XivClan.KeeperOfTheMoon, XivGender.Male) => 701,
            (XivClan.SeekerOfTheSun or XivClan.KeeperOfTheMoon, XivGender.Female) => 801,
            (XivClan.SeaWolf or XivClan.Hellsguard, XivGender.Male) => 901,
            (XivClan.SeaWolf or XivClan.Hellsguard, XivGender.Female) => 1001,
            (XivClan.Plainsfolk or XivClan.Dunesfolk, XivGender.Male) => 1101,
            (XivClan.Plainsfolk or XivClan.Dunesfolk, XivGender.Female) => 1201,
            (XivClan.Raen or XivClan.Xaela, XivGender.Male) => 1301,
            (XivClan.Raen or XivClan.Xaela, XivGender.Female) => 1401,
            (XivClan.Helions or XivClan.TheLost, XivGender.Male) => 1501,
            (XivClan.Helions or XivClan.TheLost, XivGender.Female) => 1601,
            (XivClan.Rava or XivClan.Veena, XivGender.Male) => 1701,
            (XivClan.Rava or XivClan.Veena, XivGender.Female) => 1801,
            _ => 101
        };
    }

    public static bool IsSecondClan(XivClan clan) => clan is
        XivClan.Highlander or
        XivClan.Duskwight or
        XivClan.Dunesfolk or
        XivClan.KeeperOfTheMoon or
        XivClan.Hellsguard or
        XivClan.Xaela or
        XivClan.TheLost or
        XivClan.Veena;

    public static bool HasTail(XivClan clan) => clan is
        XivClan.SeekerOfTheSun or XivClan.KeeperOfTheMoon or
        XivClan.Raen or XivClan.Xaela or
        XivClan.Helions or XivClan.TheLost;

    public static bool HasVieraEars(XivClan clan) => clan is XivClan.Rava or XivClan.Veena;

    public static string GetBodyModelPath(int raceCode, int bodyId, string slotSuffix)
        => $"chara/human/c{raceCode:D4}/obj/body/b{bodyId:D4}/model/c{raceCode:D4}b{bodyId:D4}_{slotSuffix}.mdl";

    public static string GetFaceModelPath(int raceCode, int faceId)
        => $"chara/human/c{raceCode:D4}/obj/face/f{faceId:D4}/model/c{raceCode:D4}f{faceId:D4}_fac.mdl";

    public static string GetHairModelPath(int raceCode, int hairId)
        => $"chara/human/c{raceCode:D4}/obj/hair/h{hairId:D4}/model/c{raceCode:D4}h{hairId:D4}_hir.mdl";

    public static string GetTailModelPath(int raceCode, int tailId)
        => $"chara/human/c{raceCode:D4}/obj/tail/t{tailId:D4}/model/c{raceCode:D4}t{tailId:D4}_til.mdl";

    public static string GetEarModelPath(int raceCode, int earId)
        => $"chara/human/c{raceCode:D4}/obj/zear/z{earId:D4}/model/c{raceCode:D4}z{earId:D4}_zer.mdl";

    public static string GetSmallclothesModelPath(int raceCode, string slotSuffix)
        => $"chara/equipment/e0000/model/c{raceCode:D4}e0000_{slotSuffix}.mdl";

    public static string GetEquipmentModelPath(int raceCode, ushort modelId, EquipmentSlot slot)
        => $"chara/equipment/e{modelId:D4}/model/c{raceCode:D4}e{modelId:D4}_{slot.ToModelSuffix()}.mdl";

    public static string GetAccessoryModelPath(int raceCode, ushort modelId, AccessorySlot slot)
        => $"chara/accessory/a{modelId:D4}/model/c{raceCode:D4}a{modelId:D4}_{slot.ToModelSuffix()}.mdl";

    public static string? ResolveAccessoryModelPath(GameDataService data, int targetRaceCode, ushort modelId, AccessorySlot slot)
    {
        foreach (int rc in GetEquipmentRaceFallbacks(targetRaceCode))
        {
            var path = GetAccessoryModelPath(rc, modelId, slot);
            if (data.FileExists(path))
                return path;
        }
        return null;
    }

    public static string GetWeaponModelPath(ushort weaponId, ushort bodyId)
        => $"chara/weapon/w{weaponId:D4}/obj/body/b{bodyId:D4}/model/w{weaponId:D4}b{bodyId:D4}.mdl";

    public static string GetOrnamentModelPath(ushort modelId, ushort bodyId)
        => $"chara/monster/m{modelId:D4}/obj/body/b{bodyId:D4}/model/m{modelId:D4}b{bodyId:D4}.mdl";

    /// <summary>
    /// Returns FFXIV's official racial equipment model fallback chain for the given race code.
    /// Shared meshes (e.g. c0201 worn by Viera c1801) are subsequently deformed onto the target race via PbdDeformer.
    /// </summary>
    public static int[] GetEquipmentRaceFallbacks(int raceCode) => raceCode switch
    {
        101 => [101, 201],
        201 => [201, 101],
        301 => [301, 101, 201],
        401 => [401, 201, 101],
        501 => [501, 101, 201],
        601 => [601, 201, 101],
        701 => [701, 101, 201],
        801 => [801, 201, 101],
        901 => [901, 101, 201],
        1001 => [1001, 201, 101],
        1101 => [1101, 101, 201],
        1201 => [1201, 1101, 201, 101],
        1301 => [1301, 101, 201],
        1401 => [1401, 201, 101],
        1501 => [1501, 901, 101, 201],
        1601 => [1601, 1001, 201, 101],
        1701 => [1701, 101, 201],
        1801 => [1801, 201, 101],
        _ => [raceCode, 101, 201]
    };

    /// <summary>
    /// Official FFXIV body material racial fallback chain (e.g. Miqo'te F c0801, Elezen F c0601, Roegadyn F c1001
    /// share Midlander F c0201 body skin/Bibo+/mod materials; Elezen M / Miqo'te M / Viera M share c0101).
    /// </summary>
    public static int[] GetBodyMaterialRaceFallbacks(int raceCode) => raceCode switch
    {
        101 => [101],
        201 => [201],
        301 => [301, 101],
        401 => [401, 201],
        501 => [501, 101],
        601 => [601, 201],
        701 => [701, 101],
        801 => [801, 201],
        901 => [901, 101],
        1001 => [1001, 201],
        1101 => [1101, 101],
        1201 => [1201, 1101, 201],
        1301 => [1301, 101],
        1401 => [1401, 201],
        1501 => [1501, 901, 101],
        1601 => [1601, 201],
        1701 => [1701, 101],
        1801 => [1801, 201],
        _ => [raceCode, raceCode % 200 == 1 ? 101 : 201]
    };

    public static string? ResolveEquipmentModelPath(GameDataService data, int targetRaceCode, ushort modelId, EquipmentSlot slot)
    {
        foreach (int rc in GetEquipmentRaceFallbacks(targetRaceCode))
        {
            // Honor Penumbra EQDP manipulation overrides (Entry bit 1 == 0 disables racial model to force c0201/c0101 fallback)
            if (data.TryGetEqdpOverride(rc, modelId, slot, out bool hasModel) && !hasModel)
                continue;

            var path = GetEquipmentModelPath(rc, modelId, slot);
            if (data.FileExists(path))
                return path;
        }
        return null;
    }

    /// <summary>
    /// Resolves the best existing model paths for a full base character (body parts, face, hair, tail/ears).
    /// </summary>
    public static Dictionary<string, string> ResolveCharacterModelPaths(GameDataService data, CharacterState state)
    {
        var result = new Dictionary<string, string>();
        int raceCode = GetRaceCode(state.Clan, state.Gender);
        int fallbackRace = state.Gender == XivGender.Male ? 101 : 201;

        // Base body (smallclothes e0000): top, glv (hands), dwn (legs), sho (feet)
        // Race-specific fallback chain (e.g. Lalafell F c1201 -> Lalafell M c1101 before Midlander)
        int[] bodyFallbacks = raceCode switch
        {
            1201 => [1201, 1101, 201], // Lalafell F shares hands/feet with Lalafell M
            1101 => [1101, 101],
            1601 => [1601, 201],
            1501 => [1501, 901, 101],
            _ => [raceCode, fallbackRace]
        };

        foreach (var suffix in new[] { "top", "glv", "dwn", "sho" })
        {
            foreach (int rc in bodyFallbacks)
            {
                var bodyPath = GetSmallclothesModelPath(rc, suffix);
                if (data.FileExists(bodyPath))
                {
                    result[$"Body_{suffix}"] = bodyPath;
                    break;
                }
            }
        }

        // Face (clan 2 of races — including Highlander — uses 101..104)
        int effectiveFaceId = state.FaceId;
        if (IsSecondClan(state.Clan) && effectiveFaceId < 100)
        {
            var clan2Face = GetFaceModelPath(raceCode, effectiveFaceId + 100);
            if (data.FileExists(clan2Face))
                effectiveFaceId += 100;
        }

        var facePath = GetFaceModelPath(raceCode, effectiveFaceId);
        if (!data.FileExists(facePath))
        {
            var fallback101 = GetFaceModelPath(raceCode, 101);
            facePath = data.FileExists(fallback101) ? fallback101 : GetFaceModelPath(raceCode, 1);
        }
        if (data.FileExists(facePath))
            result["Face"] = facePath;

        // Hair (with fallback to Midlander for shared hairstyles)
        var hairPath = GetHairModelPath(raceCode, state.HairId);
        if (!data.FileExists(hairPath))
        {
            int midlander = state.Gender == XivGender.Male ? 101 : 201;
            var sharedHair = GetHairModelPath(midlander, state.HairId);
            if (data.FileExists(sharedHair))
                hairPath = sharedHair;
            else
                hairPath = GetHairModelPath(raceCode, 1);
        }
        if (data.FileExists(hairPath))
            result["Hair"] = hairPath;

        // Tail or Viera Ears
        if (HasTail(state.Clan))
        {
            var tailPath = GetTailModelPath(raceCode, state.TailOrEarId);
            if (!data.FileExists(tailPath))
                tailPath = GetTailModelPath(raceCode, 1);
            if (data.FileExists(tailPath))
                result["Tail"] = tailPath;
        }
        else if (HasVieraEars(state.Clan))
        {
            var earPath = GetEarModelPath(raceCode, state.TailOrEarId);
            if (!data.FileExists(earPath))
                earPath = GetEarModelPath(raceCode, 1);
            if (data.FileExists(earPath))
                result["Ear"] = earPath;
        }

        return result;
    }

    /// <summary>
    /// Extracts the 4-digit race code (e.g. 201 from ".../c0201e0000_top.mdl") from an FFXIV model path.
    /// </summary>
    public static int ExtractRaceCodeFromModelPath(string modelPath)
    {
        if (string.IsNullOrEmpty(modelPath))
            return 101;

        var fileName = Path.GetFileName(modelPath);
        if (fileName.Length >= 5 && (fileName[0] == 'c' || fileName[0] == 'C') &&
            int.TryParse(fileName.AsSpan(1, 4), out int code))
        {
            return code;
        }

        return 101;
    }

    /// <summary>
    /// Returns the body material ID for racial skin (e.g. b0101 for Au Ra Xaela dark scales, b0001 for others).
    /// </summary>
    public static int GetBodySkinMaterialId(XivClan clan) => clan switch
    {
        XivClan.Xaela => 101,
        _ => 1
    };

    /// <summary>
    /// Resolves a material reference from inside an .mdl file (e.g. "/mt_c0801f0001_fac_a.mtrl")
    /// into its full SqPack path. When <paramref name="targetRaceCode"/> is provided, shared body skin materials
    /// (e.g. mt_c0201b0001_a.mtrl) are remapped to the character's actual racial skin material (e.g. Au Ra scales).
    /// </summary>
    public static string? ResolveMaterialPath(
        GameDataService data,
        string modelPath,
        string materialName,
        int variant = 1,
        int? targetRaceCode = null,
        int targetBodyId = 1)
    {
        if (string.IsNullOrWhiteSpace(materialName))
            return null;

        var clean = materialName.TrimStart('/');
        if (clean.Contains('/') && data.FileExists(clean))
            return clean;

        // Remap shared body skin/mod material (mt_cXXXXb0001_a.mtrl, custom body framework materials, etc.)
        // along the character's official racial body material fallback chain (e.g. Miqo'te F 801 -> 201, Au Ra Xaela 1401 b0101 -> b0001 -> 201)
        if (targetRaceCode.HasValue &&
            clean.StartsWith("mt_c", StringComparison.OrdinalIgnoreCase) &&
            clean.Length >= 13 &&
            clean[8] == 'b')
        {
            var suffix = clean[13..]; // e.g. "_a.mtrl", "_bibo.mtrl"
            int[] bodyVariants = variant != 1 ? [variant, 1] : [1];
            string? TryResolveBodySuffix(string matSuffix)
            {
                foreach (int rc in GetBodyMaterialRaceFallbacks(targetRaceCode.Value))
                {
                    int[] bodyIds = (rc == targetRaceCode.Value && targetBodyId != 1) ? [targetBodyId, 1] : [1];
                    foreach (int bid in bodyIds)
                    {
                        var racialName = $"mt_c{rc:D4}b{bid:D4}{matSuffix}";
                        foreach (int v in bodyVariants)
                        {
                            var racialPathV = $"chara/human/c{rc:D4}/obj/body/b{bid:D4}/material/v{v:D4}/{racialName}";
                            if (data.FileExists(racialPathV))
                                return racialPathV;
                        }

                        var racialPath = $"chara/human/c{rc:D4}/obj/body/b{bid:D4}/material/{racialName}";
                        if (data.FileExists(racialPath))
                            return racialPath;
                    }
                }
                return null;
            }

            var resolvedBody = TryResolveBodySuffix(suffix);
            if (resolvedBody is not null)
                return resolvedBody;

            // Graceful fallback when a clothing mod references a body-framework skin material without a body mod enabled underneath:
            // fall back to vanilla racial skin (_a.mtrl) instead of rendering an invisible torso.
            // (Optional non-skin addon materials without an installed .mtrl still return null and stay cleanly hidden.)
            if (suffix.Equals("_bibo.mtrl", StringComparison.OrdinalIgnoreCase) ||
                suffix.Equals("_tbse.mtrl", StringComparison.OrdinalIgnoreCase) ||
                suffix.Equals("_gen3.mtrl", StringComparison.OrdinalIgnoreCase) ||
                suffix.Equals("_b.mtrl", StringComparison.OrdinalIgnoreCase))
            {
                var vanillaSkin = TryResolveBodySuffix("_a.mtrl");
                if (vanillaSkin is not null)
                    return vanillaSkin;
            }
        }

        // Derive material directory from model path:
        // e.g. chara/human/c0801/obj/face/f0001/model/c0801f0001_fac.mdl
        //   -> chara/human/c0801/obj/face/f0001/material/v0001/<clean>
        int modelIdx = modelPath.LastIndexOf("/model/", StringComparison.OrdinalIgnoreCase);
        if (modelIdx > 0)
        {
            var baseDir = modelPath[..modelIdx];
            var candidateV = $"{baseDir}/material/v{variant:D4}/{clean}";
            if (data.FileExists(candidateV))
                return candidateV;

            var candidateNoV = $"{baseDir}/material/{clean}";
            if (data.FileExists(candidateNoV))
                return candidateNoV;
        }

        // Body/skin material referenced from another part (e.g. mt_c0801b0001_a.mtrl)
        if (clean.StartsWith("mt_c", StringComparison.OrdinalIgnoreCase) && clean.Length >= 13)
        {
            var rCode = clean.Substring(4, 4);
            var partType = clean[8];
            var partId = clean.Substring(9, 4);

            string? folder = partType switch
            {
                'b' => $"chara/human/c{rCode}/obj/body/b{partId}/material/v{variant:D4}/{clean}",
                'f' => $"chara/human/c{rCode}/obj/face/f{partId}/material/v{variant:D4}/{clean}",
                'h' => $"chara/human/c{rCode}/obj/hair/h{partId}/material/v{variant:D4}/{clean}",
                't' => $"chara/human/c{rCode}/obj/tail/t{partId}/material/v{variant:D4}/{clean}",
                'z' => $"chara/human/c{rCode}/obj/zear/z{partId}/material/v{variant:D4}/{clean}",
                _ => null
            };

            if (folder is not null && data.FileExists(folder))
                return folder;

            // Also try without v0001
            if (folder is not null)
            {
                var noVariant = folder.Replace($"/v{variant:D4}/", "/");
                if (data.FileExists(noVariant))
                    return noVariant;
            }
        }

        return null;
    }
}
