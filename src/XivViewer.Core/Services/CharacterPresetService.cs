using System.Text;
using System.Text.RegularExpressions;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public sealed record CharacterPresetInfo(
    int SlotNumber,
    string FilePath,
    string FileName,
    string Comment,
    DateTimeOffset SavedAt,
    XivClan Clan,
    XivGender Gender,
    byte[] RawCustomizeData)
{
    public string DisplayTitle
    {
        get
        {
            string slotTag = SlotNumber > 0 ? $"#{SlotNumber:D2}" : "Arquivo";
            string genderTag = Gender == XivGender.Female ? "F" : "M";
            string clanShort = FormatShortRace(Clan);
            return string.IsNullOrWhiteSpace(Comment)
                ? $"{slotTag} — {clanShort} ({genderTag}) • {SavedAt:dd/MM/yyyy}"
                : $"{slotTag} — {Comment} ({clanShort} {genderTag})";
        }
    }

    private static string FormatShortRace(XivClan clan) => clan switch
    {
        XivClan.Midlander => "Hyur Midlander",
        XivClan.Highlander => "Hyur Highlander",
        XivClan.Wildwood => "Elezen Wildwood",
        XivClan.Duskwight => "Elezen Duskwight",
        XivClan.Plainsfolk => "Lalafell Plainsfolk",
        XivClan.Dunesfolk => "Lalafell Dunesfolk",
        XivClan.SeekerOfTheSun => "Miqo'te Seeker",
        XivClan.KeeperOfTheMoon => "Miqo'te Keeper",
        XivClan.SeaWolf => "Roegadyn Sea Wolf",
        XivClan.Hellsguard => "Roegadyn Hellsguard",
        XivClan.Raen => "Au Ra Raen",
        XivClan.Xaela => "Au Ra Xaela",
        XivClan.Helions => "Hrothgar Helions",
        XivClan.TheLost => "Hrothgar The Lost",
        XivClan.Rava => "Viera Rava",
        XivClan.Veena => "Viera Veena",
        _ => clan.ToString()
    };
}

/// <summary>
/// Strictly read-only locator and binary parser for official FFXIV Character Creator appearance presets
/// (FFXIV_CHARA_01.dat .. FFXIV_CHARA_40.dat saved under Documents\My Games\FINAL FANTASY XIV - A Realm Reborn).
/// </summary>
public static partial class CharacterPresetService
{
    private const uint PresetMagic = 0x2013FF14;
    private const int CustomizeOffset = 0x10;
    private const int CustomizeLength = 26;
    private const int TimestampOffset = 0x2C;
    private const int CommentOffset = 0x30;

    [GeneratedRegex(@"FFXIV_CHARA_(\d+)\.dat$", RegexOptions.IgnoreCase)]
    private static partial Regex SlotRegex();

    /// <summary>
    /// Auto-detects the FFXIV character preset folder on this PC (supports Windows localized Documents & OneDrive).
    /// </summary>
    public static string? AutoDetectPresetFolder()
    {
        var candidates = new List<string>();
        string myDocs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        string[] subFolders =
        [
            @"My Games\FINAL FANTASY XIV - A Realm Reborn",
            @"My Games\FINAL FANTASY XIV - Dawntrail Benchmark"
        ];

        string[] docRoots =
        [
            myDocs,
            Path.Combine(userProfile, "Documents"),
            Path.Combine(userProfile, "Documentos"),
            Path.Combine(userProfile, "OneDrive", "Documents"),
            Path.Combine(userProfile, "OneDrive", "Documentos")
        ];

        foreach (string sub in subFolders)
        {
            foreach (string root in docRoots)
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                string full = Path.Combine(root, sub);
                if (!candidates.Contains(full, StringComparer.OrdinalIgnoreCase))
                    candidates.Add(full);
            }
        }

        string? firstExistingDir = null;
        foreach (string dir in candidates)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                firstExistingDir ??= dir;
                if (Directory.EnumerateFiles(dir, "FFXIV_CHARA_*.dat").Any())
                    return dir;
            }
            catch
            {
                // Ignore inaccessible paths
            }
        }

        return firstExistingDir;
    }

    /// <summary>
    /// Lists and parses all valid FFXIV_CHARA_*.dat presets in a folder (read-only).
    /// </summary>
    public static List<CharacterPresetInfo> ListPresets(string? folderPath)
    {
        var result = new List<CharacterPresetInfo>();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return result;

        try
        {
            foreach (string file in Directory.EnumerateFiles(folderPath, "FFXIV_CHARA_*.dat"))
            {
                var preset = LoadPresetFile(file);
                if (preset is not null)
                    result.Add(preset);
            }
        }
        catch
        {
            // Ignore I/O errors gracefully
        }

        result.Sort((a, b) => a.SlotNumber.CompareTo(b.SlotNumber));
        return result;
    }

    /// <summary>
    /// Parses a single FFXIV_CHARA_XX.dat binary file (212 bytes, magic 0x2013FF14).
    /// </summary>
    public static CharacterPresetInfo? LoadPresetFile(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            return null;

        byte[] data;
        try
        {
            data = File.ReadAllBytes(filePath);
        }
        catch
        {
            return null;
        }

        if (data.Length < CommentOffset)
            return null;

        uint magic = BitConverter.ToUInt32(data, 0);
        if (magic != PresetMagic)
            return null;

        var cust = new byte[CustomizeLength];
        Buffer.BlockCopy(data, CustomizeOffset, cust, 0, CustomizeLength);

        byte clanByte = cust[4];
        if (clanByte < 1 || clanByte > 16)
            return null;

        var clan = (XivClan)clanByte;
        var gender = cust[1] == 0 ? XivGender.Male : XivGender.Female;

        DateTimeOffset savedAt;
        uint unixTs = BitConverter.ToUInt32(data, TimestampOffset);
        if (unixTs > 1_000_000_000)
            savedAt = DateTimeOffset.FromUnixTimeSeconds(unixTs).ToLocalTime();
        else
            savedAt = File.GetLastWriteTime(filePath);

        int cmtEnd = Array.IndexOf(data, (byte)0, CommentOffset);
        if (cmtEnd < 0) cmtEnd = data.Length;
        string comment = cmtEnd > CommentOffset
            ? Encoding.UTF8.GetString(data, CommentOffset, cmtEnd - CommentOffset).Trim()
            : string.Empty;

        string fileName = Path.GetFileName(filePath);
        int slot = 0;
        var m = SlotRegex().Match(fileName);
        if (m.Success && int.TryParse(m.Groups[1].Value, out int parsedSlot))
            slot = parsedSlot;

        return new CharacterPresetInfo(slot, filePath, fileName, comment, savedAt, clan, gender, cust);
    }

    /// <summary>
    /// Applies all 26 bytes of official FFXIV CustomizeData from a preset into CharacterState,
    /// resolving race-specific face/tail/hair IDs, shape limits, and human.cmp palette colors.
    /// </summary>
    public static void ApplyToState(
        CharacterPresetInfo preset,
        CharacterState state,
        CharacterCatalog catalog,
        CharacterPaletteService palettes)
    {
        byte[] c = preset.RawCustomizeData;
        if (c.Length < CustomizeLength)
            return;

        state.Clan = preset.Clan;
        state.Gender = preset.Gender;

        // Body proportions (0..100)
        state.Height = Math.Clamp((int)c[3], 0, 100);
        state.BustSize = Math.Clamp((int)c[23], 0, 100);
        state.TailOrEarLength = Math.Clamp((int)c[21], 0, 100);

        // Face ID (cust[5] is 1-based face choice in CharaMakeType, or direct model ID on special races)
        var faces = catalog.GetFaceOptions(state.Clan, state.Gender);
        int rawFace = c[5];
        if (faces.Any(f => f.Id == rawFace))
            state.FaceId = rawFace;
        else if (rawFace >= 1 && rawFace <= faces.Count)
            state.FaceId = faces[rawFace - 1].Id;
        else if (faces.Count > 0)
            state.FaceId = faces[0].Id;

        // Hair ID (cust[6] is exact internal CharaMakeCustomize.FeatureID!)
        int rawHair = c[6];
        var hairs = catalog.GetHairOptions(state.Clan, state.Gender);
        if (hairs.Any(h => h.Id == rawHair))
            state.HairId = rawHair;
        else if (rawHair > 0)
            state.HairId = rawHair;
        else if (hairs.Count > 0)
            state.HairId = hairs[0].Id;

        // Tail / Viera Ears (cust[22] is 1-based choice)
        var tails = catalog.GetTailOrEarOptions(state.Clan, state.Gender);
        if (tails.Count > 0)
        {
            int rawTail = c[22];
            if (rawTail >= 1 && rawTail <= tails.Count)
                state.TailOrEarId = tails[rawTail - 1].Id;
            else if (tails.Any(t => t.Id == rawTail))
                state.TailOrEarId = rawTail;
            else
                state.TailOrEarId = tails[0].Id;
        }

        // Face Shape Keys (Morph Targets)
        var limits = catalog.GetCreatorLimits(state.Clan, state.Gender);
        state.Eyebrows = Math.Clamp((int)c[14], 0, Math.Max(0, limits.EyebrowsCount - 1));
        state.EyeShape = Math.Clamp(c[16] & 0x7F, 0, Math.Max(0, limits.EyeShapeCount - 1));
        state.IrisSize = (c[16] & 0x80) != 0 ? 1 : 0; // Bit 7 = Small Iris (shp_irs_a)
        state.Nose = Math.Clamp((int)c[17], 0, Math.Max(0, limits.NoseCount - 1));
        state.Jaw = Math.Clamp((int)c[18], 0, Math.Max(0, limits.JawCount - 1));
        state.Mouth = Math.Clamp(c[19] & 0x7F, 0, Math.Max(0, limits.MouthCount - 1));

        // Facial Features bitmask (bits 0..6 -> atr_fv_a..g) & Tattoo color
        state.FacialFeatureMask = (byte)(c[12] & 0x7F);
        var tattooPal = palettes.GetTattooPalette();
        state.TattooColorIndex = Math.Clamp((int)c[13], 0, tattooPal.Length - 1);
        state.TattooColor = tattooPal[state.TattooColorIndex];

        // Skin Color
        var skinPal = palettes.GetSkinPalette(state.Clan, state.Gender);
        state.SkinColorIndex = Math.Clamp((int)c[8], 0, skinPal.Length - 1);
        state.SkinColor = skinPal[state.SkinColorIndex];

        // Hair Color & Highlights
        var hairPal = palettes.GetHairPalette(state.Clan, state.Gender);
        state.HairColorIndex = Math.Clamp((int)c[10], 0, hairPal.Length - 1);
        state.HairColor = hairPal[state.HairColorIndex];

        state.EnableHairHighlights = (c[7] & 0x80) != 0;
        var hlPal = palettes.GetHairHighlightPalette();
        state.HairHighlightColorIndex = Math.Clamp((int)c[11], 0, hlPal.Length - 1);
        state.HairHighlightColor = hlPal[state.HairHighlightColorIndex];

        // Eye Color (Left = cust[9], Right / Odd Eye = cust[15])
        var eyePal = palettes.GetEyePalette();
        state.EyeColorIndex = Math.Clamp((int)c[9], 0, eyePal.Length - 1);
        state.EyeColor = eyePal[state.EyeColorIndex];
        state.EyeRightColorIndex = Math.Clamp((int)c[15], 0, eyePal.Length - 1);
        state.EyeRightColor = eyePal[state.EyeRightColorIndex];
        state.EnableOddEyes = state.EyeColorIndex != state.EyeRightColorIndex;

        // Lip Color: bit 7 of Mouth (cust[19]) enables lips; bit 7 of cust[20] selects Light (1) vs Dark (2)
        bool lipsEnabled = (c[19] & 0x80) != 0;
        if (!lipsEnabled)
        {
            state.LipMode = 0;
        }
        else
        {
            bool lightLips = (c[20] & 0x80) != 0;
            state.LipMode = lightLips ? 1 : 2;
            var lipPal = palettes.GetLipPalette(dark: !lightLips);
            state.LipColorIndex = Math.Clamp(c[20] & 0x7F, 0, lipPal.Length - 1);
            state.LipColor = lipPal[state.LipColorIndex];
        }

        // Face Paint: bits 0..6 of cust[24] = ID, bit 7 = Flip; bit 7 of cust[25] selects Light (1) vs Dark (2)
        int rawFpId = c[24] & 0x7F;
        state.FlipFacePaint = (c[24] & 0x80) != 0;
        var fpOpts = catalog.GetFacePaintOptions(state.Clan, state.Gender);
        state.FacePaintId = fpOpts.Any(p => p.Id == rawFpId) ? rawFpId : 0;

        bool lightFp = (c[25] & 0x80) != 0;
        state.FacePaintMode = lightFp ? 1 : 2;
        var fpPal = palettes.GetFacePaintPalette(dark: !lightFp);
        state.FacePaintColorIndex = Math.Clamp(c[25] & 0x7F, 0, fpPal.Length - 1);
        state.FacePaintColor = fpPal[state.FacePaintColorIndex];
    }
}
