using Lumina.Excel.Sheets;
using XivViewer.Core.Decoders;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public sealed record RaceInfo(uint Id, string Name);
public sealed record TribeInfo(uint Id, string Name);
public sealed record CustomizeOption(int Id, string Label, uint IconId, bool IsUnlockable = false);

public sealed record FaceCreatorLimits(
    int JawCount,
    int EyeShapeCount,
    int EyebrowsCount,
    int NoseCount,
    int MouthCount,
    bool HasBust,
    bool HasTailOrEarLength);

public sealed class CharacterCatalog
{
    private readonly GameDataService _data;
    private readonly TextureDecoder _textures;
    private readonly Dictionary<uint, DecodedTexture?> _iconCache = new();
    private readonly Dictionary<int, DecodedTexture?> _facePaintCache = new();

    public CharacterCatalog(GameDataService data)
    {
        _data = data;
        _textures = new TextureDecoder(data);
    }

    public List<RaceInfo> GetRaces()
    {
        var result = new List<RaceInfo>();
        var sheet = _data.GetExcelSheet<Race>();
        if (sheet is null)
            return result;

        foreach (var row in sheet)
        {
            var name = row.Masculine.ToString();
            if (!string.IsNullOrWhiteSpace(name))
                result.Add(new RaceInfo(row.RowId, name));
        }

        return result;
    }

    public List<TribeInfo> GetTribes()
    {
        var result = new List<TribeInfo>();
        var sheet = _data.GetExcelSheet<Tribe>();
        if (sheet is null)
            return result;

        foreach (var row in sheet)
        {
            var name = row.Masculine.ToString();
            if (!string.IsNullOrWhiteSpace(name))
                result.Add(new TribeInfo(row.RowId, name));
        }

        return result;
    }

    public List<CustomizeOption> GetFaceOptions(XivClan clan, XivGender gender)
    {
        var options = new List<CustomizeOption>();
        var row = GetCharaMakeTypeRow(clan, gender);
        if (row is null)
            return [new CustomizeOption(1, "Rosto 1", 0)];

        foreach (var s in row.Value.CharaMakeStruct)
        {
            if (s.Customize != 5) // 5 = Face
                continue;

            int count = s.SubMenuNum;
            for (int i = 0; i < count; i++)
            {
                int faceId = s.SubMenuGraphic[i] > 0 ? s.SubMenuGraphic[i] : i + 1;
                uint iconId = s.SubMenuParam[i];
                options.Add(new CustomizeOption(faceId, $"Rosto {i + 1}", iconId));
            }
            break;
        }

        if (options.Count == 0)
            options.Add(new CustomizeOption(1, "Rosto 1", 0));

        return options;
    }

    public List<CustomizeOption> GetHairOptions(XivClan clan, XivGender gender)
    {
        var options = new List<CustomizeOption>();
        var cmtRow = GetCharaMakeTypeRow(clan, gender);
        var cmcSheet = _data.GetExcelSheet<CharaMakeCustomize>();
        if (cmtRow is null || cmcSheet is null)
            return [new CustomizeOption(1, "Cabelo 1", 0)];

        uint startRowId = 0;
        foreach (var s in cmtRow.Value.CharaMakeStruct)
        {
            if (s.Customize != 6) // 6 = Hairstyle
                continue;

            startRowId = s.SubMenuParam[0];
            break;
        }

        if (startRowId == 0)
            return [new CustomizeOption(1, "Cabelo 1", 0)];

        int raceCode = PathResolver.GetRaceCode(clan, gender);
        int midlander = gender == XivGender.Male ? 101 : 201;
        var seenIds = new HashSet<int>();

        for (uint offset = 0; offset < 100; offset++)
        {
            uint rowId = startRowId + offset;
            if (!cmcSheet.TryGetRow(rowId, out var entry))
                break;

            int hairId = entry.FeatureID;
            if (hairId == 0 || entry.Icon == 0)
                break;

            if (!seenIds.Add(hairId))
                continue;

            bool hasModel = _data.FileExists(PathResolver.GetHairModelPath(raceCode, hairId))
                         || _data.FileExists(PathResolver.GetHairModelPath(midlander, hairId));
            if (!hasModel)
                continue;

            string label = entry.IsPurchasable ? $"#{hairId} ★" : $"#{hairId}";
            options.Add(new CustomizeOption(hairId, label, entry.Icon, entry.IsPurchasable));
        }

        if (options.Count == 0)
            options.Add(new CustomizeOption(1, "#1", 0));

        return options;
    }

    public List<CustomizeOption> GetTailOrEarOptions(XivClan clan, XivGender gender)
    {
        var options = new List<CustomizeOption>();
        if (!PathResolver.HasTail(clan) && !PathResolver.HasVieraEars(clan))
            return options;

        var row = GetCharaMakeTypeRow(clan, gender);
        if (row is null)
            return options;

        string prefix = PathResolver.HasVieraEars(clan) ? "Orelha" : "Cauda";

        foreach (var s in row.Value.CharaMakeStruct)
        {
            if (s.Customize != 22) // 22 = Tail Shape / Ear Shape
                continue;

            int count = s.SubMenuNum;
            for (int i = 0; i < count; i++)
            {
                int id = s.SubMenuGraphic[i] > 0 ? s.SubMenuGraphic[i] : i + 1;
                uint iconId = s.SubMenuParam[i];
                options.Add(new CustomizeOption(id, $"{prefix} {i + 1}", iconId));
            }
            break;
        }

        return options;
    }

    /// <summary>
    /// Returns the official Character Creator option counts for Jaw, Eye Shape, Eyebrows, Nose, Mouth, Bust & Tail/Ear length.
    /// </summary>
    public FaceCreatorLimits GetCreatorLimits(XivClan clan, XivGender gender)
    {
        int jaw = 4, eye = 6, brow = 5, nose = 6, mouth = 4;
        bool hasBust = gender == XivGender.Female;
        bool hasTailOrEar = PathResolver.HasTail(clan) || PathResolver.HasVieraEars(clan);

        var row = GetCharaMakeTypeRow(clan, gender);
        if (row is not null)
        {
            foreach (var s in row.Value.CharaMakeStruct)
            {
                if (s.SubMenuNum <= 0) continue;
                switch (s.Customize)
                {
                    case 18: jaw = s.SubMenuNum; break;   // Jaw
                    case 16: eye = s.SubMenuNum; break;   // Eye Shape
                    case 14: brow = s.SubMenuNum; break;  // Eyebrows
                    case 17: nose = s.SubMenuNum; break;  // Nose
                    case 19: mouth = s.SubMenuNum; break; // Mouth
                }
            }
        }

        return new FaceCreatorLimits(jaw, eye, brow, nose, mouth, hasBust, hasTailOrEar);
    }

    /// <summary>
    /// Returns the official 7 toggleable Facial Feature / Tattoo icons for a specific Face index (0-based).
    /// Maps 1-to-1 to submesh attributes atr_fv_a .. atr_fv_g.
    /// </summary>
    public List<CustomizeOption> GetFacialFeatureOptions(XivClan clan, XivGender gender, int faceListIndex)
    {
        var result = new List<CustomizeOption>(7);
        var row = GetCharaMakeTypeRow(clan, gender);
        if (row is null || row.Value.FacialFeatureOption.Count == 0)
            return result;

        int idx = Math.Clamp(faceListIndex, 0, row.Value.FacialFeatureOption.Count - 1);
        var ffo = row.Value.FacialFeatureOption[idx];
        int[] icons = [ffo.Option1, ffo.Option2, ffo.Option3, ffo.Option4, ffo.Option5, ffo.Option6, ffo.Option7];

        for (int i = 0; i < icons.Length; i++)
        {
            uint iconId = icons[i] > 0 ? (uint)icons[i] : 0u;
            result.Add(new CustomizeOption(i, $"Traço {i + 1}", iconId));
        }

        return result;
    }

    /// <summary>
    /// Returns the official Face Paint / Makeup options (with preview icons) from CharaMakeType + CharaMakeCustomize.
    /// Option 0 is always "Nenhum".
    /// </summary>
    public List<CustomizeOption> GetFacePaintOptions(XivClan clan, XivGender gender)
    {
        var options = new List<CustomizeOption> { new(0, "Nenhum", 0) };
        var cmtRow = GetCharaMakeTypeRow(clan, gender);
        var cmcSheet = _data.GetExcelSheet<CharaMakeCustomize>();
        if (cmtRow is null || cmcSheet is null)
            return options;

        uint startRowId = 0;
        int count = 0;
        foreach (var s in cmtRow.Value.CharaMakeStruct)
        {
            if (s.Customize != 24) // 24 = Face Paint
                continue;

            startRowId = s.SubMenuParam[0];
            count = s.SubMenuNum;
            break;
        }

        if (startRowId == 0 || count <= 0)
            return options;

        var seen = new HashSet<int> { 0 };
        for (uint offset = 0; offset < Math.Max(count + 10, 45); offset++)
        {
            if (!cmcSheet.TryGetRow(startRowId + offset, out var entry))
                break;

            int featId = entry.FeatureID;
            if (featId == 0)
            {
                if (offset > 0) break;
                continue;
            }
            if (!seen.Add(featId))
                continue;

            string path = $"chara/common/texture/decal_face/_decal_{featId}.tex";
            if (!_data.FileExists(path))
                continue;

            options.Add(new CustomizeOption(featId, $"Pintura {featId}", entry.Icon, entry.IsPurchasable));
        }

        return options;
    }

    /// <summary>
    /// Decodes a Dawntrail BC4 face paint decal texture (chara/common/texture/decal_face/_decal_N.tex).
    /// </summary>
    public DecodedTexture? DecodeFacePaintDecal(int featureId)
    {
        if (featureId <= 0)
            return null;

        if (_facePaintCache.TryGetValue(featureId, out var cached))
            return cached;

        string path = $"chara/common/texture/decal_face/_decal_{featureId}.tex";
        var decoded = _data.FileExists(path) ? _textures.Decode(path) : null;
        _facePaintCache[featureId] = decoded;
        return decoded;
    }

    public DecodedTexture? DecodeIcon(uint iconId)
    {
        if (iconId == 0)
            return null;

        if (_iconCache.TryGetValue(iconId, out var cached))
            return cached;

        uint folder = iconId / 1000 * 1000;
        string hrPath = $"ui/icon/{folder:D6}/{iconId:D6}_hr1.tex";
        string sdPath = $"ui/icon/{folder:D6}/{iconId:D6}.tex";

        DecodedTexture? decoded = null;
        if (_data.FileExists(hrPath))
            decoded = _textures.Decode(hrPath);
        else if (_data.FileExists(sdPath))
            decoded = _textures.Decode(sdPath);

        _iconCache[iconId] = decoded;
        return decoded;
    }

    private CharaMakeType? GetCharaMakeTypeRow(XivClan clan, XivGender gender)
    {
        var sheet = _data.GetExcelSheet<CharaMakeType>();
        if (sheet is null)
            return null;

        uint targetTribe = (uint)clan;
        sbyte targetGender = (sbyte)gender;

        foreach (var row in sheet)
        {
            if (row.Tribe.RowId == targetTribe && row.Gender == targetGender)
                return row;
        }

        return null;
    }
}
