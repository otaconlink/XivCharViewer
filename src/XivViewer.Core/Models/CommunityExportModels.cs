using System.Text;
using XivViewer.Core.Services;

namespace XivViewer.Core.Models;

public enum GlamourCardLayout
{
    Landscape16x9 = 0, // 1920x1080
    Portrait4x5 = 1    // 1080x1350
}

public enum GlamourCardTheme
{
    AetherGoldDark = 0,
    ParchmentLight = 1,
    MidnightMinimal = 2
}

public enum TurnaroundBgMode
{
    StudioGrey = 0,
    CleanLight = 1,
    CleanDark = 2,
    Transparent = 3
}

public enum TurnaroundSideView
{
    RightProfile = 0, // +90 deg
    LeftProfile = 1   // -90 deg
}

public enum TurntableCaptureMode
{
    Turntable360 = 0,
    EmoteClip = 1
}

public enum TurntableOutputFormat
{
    AnimatedGif = 0,
    PngSequence = 1,
    WebmVideo = 2,
    Mp4Video = 3
}

public enum TurntableResolution
{
    R480p = 0,      // 854x480
    R720p = 1,      // 1280x720
    R1080p = 2,     // 1920x1080
    Square720 = 3   // 720x720
}

public sealed record GlamourCardItemEntry(
    string SlotLabel,
    string ItemName,
    uint IconId,
    byte EquipLevel,
    string ClassJobLabel,
    StainInfo? Dye1,
    StainInfo? Dye2,
    string ExtraTag = "",
    bool IsEmpty = false);

public sealed record CharacterColorSwatch(
    string Label,
    RgbaColor Color,
    string HexCode);

public sealed class GlamourCardSummary
{
    public string Title { get; set; } = string.Empty;
    public string CharacterName { get; set; } = string.Empty;
    public string ServerOrFc { get; set; } = string.Empty;
    public string RaceClanLabel { get; set; } = string.Empty;
    public int MinLevel { get; set; } = 1;
    public string CompatibleJobsLabel { get; set; } = "All Classes";
    public List<GlamourCardItemEntry> Items { get; } = new();
    public List<CharacterColorSwatch> ColorSwatches { get; } = new();
}

/// <summary>
/// Builds structured metadata, Discord/Reddit Markdown summaries, and artist color palettes
/// for the Community Export suite (Glamour Card, Artist Turnaround Sheet, and Turntable/GIF).
/// </summary>
public static class CommunityExportBuilder
{
    private static readonly EquipmentSlot[] MainArmorSlots =
    [
        EquipmentSlot.Head,
        EquipmentSlot.Body,
        EquipmentSlot.Hands,
        EquipmentSlot.Legs,
        EquipmentSlot.Feet
    ];

    private static readonly AccessorySlot[] MainAccessorySlots =
    [
        AccessorySlot.Ears,
        AccessorySlot.Neck,
        AccessorySlot.Wrists,
        AccessorySlot.RingRight,
        AccessorySlot.RingLeft
    ];

    public static string FormatRgbaHex(RgbaColor c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static string FormatRaceClan(XivClan clan, XivGender gender)
    {
        string clanText = clan switch
        {
            XivClan.Midlander => "Hyur • Midlander",
            XivClan.Highlander => "Hyur • Highlander",
            XivClan.Wildwood => "Elezen • Wildwood",
            XivClan.Duskwight => "Elezen • Duskwight",
            XivClan.Plainsfolk => "Lalafell • Plainsfolk",
            XivClan.Dunesfolk => "Lalafell • Dunesfolk",
            XivClan.SeekerOfTheSun => "Miqo'te • Seeker of the Sun",
            XivClan.KeeperOfTheMoon => "Miqo'te • Keeper of the Moon",
            XivClan.SeaWolf => "Roegadyn • Sea Wolf",
            XivClan.Hellsguard => "Roegadyn • Hellsguard",
            XivClan.Raen => "Au Ra • Raen",
            XivClan.Xaela => "Au Ra • Xaela",
            XivClan.Helions => "Hrothgar • Helions",
            XivClan.TheLost => "Hrothgar • The Lost",
            XivClan.Rava => "Viera • Rava",
            XivClan.Veena => "Viera • Veena",
            _ => clan.ToString()
        };
        string genderText = gender == XivGender.Female ? L.T("char.gender.female") : L.T("char.gender.male");
        return $"{clanText} ({genderText})";
    }

    public static GlamourCardSummary BuildGlamourSummary(
        CharacterState state,
        EquipmentCatalog? equipment,
        string? title = null,
        string? characterName = null,
        string? serverOrFc = null,
        bool includeEmptyMainSlots = true)
    {
        var summary = new GlamourCardSummary
        {
            Title = string.IsNullOrWhiteSpace(title) ? L.T("exp.card.default_title") : title.Trim(),
            CharacterName = characterName?.Trim() ?? string.Empty,
            ServerOrFc = serverOrFc?.Trim() ?? string.Empty,
            RaceClanLabel = FormatRaceClan(state.Clan, state.Gender)
        };

        StainInfo? ResolveDye(uint dyeId)
        {
            if (dyeId == 0 || equipment is null) return null;
            var d = equipment.GetDyeById(dyeId);
            return d is { Id: > 0 } ? d : null;
        }

        int maxLevel = 1;
        var jobConstraints = new List<string>();

        void RegisterItemMeta(byte level, string classJob)
        {
            if (level > maxLevel) maxLevel = level;
            if (!string.IsNullOrWhiteSpace(classJob))
                jobConstraints.Add(classJob.Trim());
        }

        // 1. Weapons (Main Hand & Off Hand)
        if (state.MainHand.Item is { } mh)
        {
            RegisterItemMeta(mh.EquipLevel, mh.ClassJobLabel);
            summary.Items.Add(new GlamourCardItemEntry(
                L.T("slot.mainhand"),
                mh.Name,
                mh.IconId,
                mh.EquipLevel,
                mh.ClassJobLabel,
                ResolveDye(state.MainHand.Dye1Id),
                ResolveDye(state.MainHand.Dye2Id)));
        }

        if (state.OffHand.Item is { } oh)
        {
            RegisterItemMeta(oh.EquipLevel, oh.ClassJobLabel);
            summary.Items.Add(new GlamourCardItemEntry(
                L.T("slot.offhand"),
                oh.Name,
                oh.IconId,
                oh.EquipLevel,
                oh.ClassJobLabel,
                ResolveDye(state.OffHand.Dye1Id),
                ResolveDye(state.OffHand.Dye2Id)));
        }

        // 2. Main 5 Armor Slots
        foreach (var slot in MainArmorSlots)
        {
            if (state.Equipment.TryGetValue(slot, out var eq) && eq.Item is { } item)
            {
                RegisterItemMeta(item.EquipLevel, item.ClassJobLabel);
                string extra = (slot == EquipmentSlot.Head && state.VisorOpen) ? "/visor" : string.Empty;
                summary.Items.Add(new GlamourCardItemEntry(
                    slot.ToLocalizedName(),
                    item.Name,
                    item.IconId,
                    item.EquipLevel,
                    item.ClassJobLabel,
                    ResolveDye(eq.Dye1Id),
                    ResolveDye(eq.Dye2Id),
                    extra));
            }
            else if (includeEmptyMainSlots)
            {
                summary.Items.Add(new GlamourCardItemEntry(
                    slot.ToLocalizedName(),
                    L.T("exp.card.empty_slot"),
                    0,
                    0,
                    string.Empty,
                    null,
                    null,
                    IsEmpty: true));
            }
        }

        // 3. Dawntrail Facewear (Glasses)
        if (state.Facewear is { } fw)
        {
            summary.Items.Add(new GlamourCardItemEntry(
                L.T("glam.facewear"),
                fw.Name,
                fw.IconId,
                1,
                "All Classes",
                null,
                null));
        }

        // 4. Equipped Accessories
        foreach (var accSlot in MainAccessorySlots)
        {
            if (state.Accessories.TryGetValue(accSlot, out var acc) && acc.Item is { } item)
            {
                RegisterItemMeta(item.EquipLevel, item.ClassJobLabel);
                summary.Items.Add(new GlamourCardItemEntry(
                    accSlot.ToLocalizedName(),
                    item.Name,
                    item.IconId,
                    item.EquipLevel,
                    item.ClassJobLabel,
                    ResolveDye(acc.Dye1Id),
                    ResolveDye(acc.Dye2Id)));
            }
        }

        // 5. Fashion Accessory / Ornament
        if (state.FashionAccessory is { } fa)
        {
            summary.Items.Add(new GlamourCardItemEntry(
                L.T("slot.fashion"),
                fa.Name,
                fa.IconId,
                1,
                "All Classes",
                null,
                null));
        }

        summary.MinLevel = maxLevel;
        summary.CompatibleJobsLabel = ComputeCompatibleJobsLabel(jobConstraints);
        summary.ColorSwatches.AddRange(ExtractCharacterSwatches(state, equipment));
        return summary;
    }

    public static string ComputeCompatibleJobsLabel(IReadOnlyList<string> rawClassJobs)
    {
        if (rawClassJobs.Count == 0)
            return L.T("exp.card.all_classes");

        // Filter out generic "All Classes" / "Any" to find the most specific shared job/role restriction
        var specific = rawClassJobs
            .Where(s => !string.IsNullOrWhiteSpace(s) &&
                        !s.Equals("All Classes", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (specific.Count == 0)
            return L.T("exp.card.all_classes");

        // Intersect token sets (e.g. ["PLD WAR DRK GNB", "GLA PLD"] -> "PLD")
        HashSet<string>? intersection = null;
        foreach (var entry in specific)
        {
            var tokens = entry.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            // Keep descriptive category strings like "Disciple of War" if not space-delimited 3-letter codes
            bool looksLikeJobCodes = tokens.All(t => t.Length is >= 2 and <= 4 && t.All(char.IsUpper));
            if (!looksLikeJobCodes)
                continue;

            if (intersection is null)
                intersection = new HashSet<string>(tokens, StringComparer.OrdinalIgnoreCase);
            else
                intersection.IntersectWith(tokens);
        }

        if (intersection is { Count: > 0 })
            return string.Join(" ", intersection.OrderBy(x => x, StringComparer.OrdinalIgnoreCase));

        // If conflicting jobs were mixed freely in Glamourer/viewer, pick the most specific (shortest) label
        return specific.OrderBy(s => s.Length).First();
    }

    public static List<CharacterColorSwatch> ExtractCharacterSwatches(CharacterState state, EquipmentCatalog? equipment)
    {
        var list = new List<CharacterColorSwatch>
        {
            new(L.T("exp.pal.skin"), state.SkinColor, FormatRgbaHex(state.SkinColor)),
            new(L.T("exp.pal.hair"), state.HairColor, FormatRgbaHex(state.HairColor))
        };

        if (state.EnableHairHighlights)
            list.Add(new(L.T("exp.pal.highlights"), state.HairHighlightColor, FormatRgbaHex(state.HairHighlightColor)));

        list.Add(new(
            state.EnableOddEyes ? L.T("exp.pal.eye_l") : L.T("exp.pal.eyes"),
            state.EyeColor,
            FormatRgbaHex(state.EyeColor)));

        if (state.EnableOddEyes)
            list.Add(new(L.T("exp.pal.eye_r"), state.EyeRightColor, FormatRgbaHex(state.EyeRightColor)));

        if (state.LipMode > 0)
            list.Add(new(L.T("exp.pal.lips"), state.LipColor, FormatRgbaHex(state.LipColor)));

        if (state.FacialFeatureMask != 0)
            list.Add(new(L.T("exp.pal.tattoo"), state.TattooColor, FormatRgbaHex(state.TattooColor)));

        if (state.FacePaintId > 0)
            list.Add(new(L.T("exp.pal.facepaint"), state.FacePaintColor, FormatRgbaHex(state.FacePaintColor)));

        // Include unique active glamour dyes (up to 4) so artists have outfit accent colors too
        if (equipment is not null)
        {
            var seenDyes = new HashSet<uint>();
            int addedDyes = 0;

            void TryAddDye(uint dyeId)
            {
                if (dyeId == 0 || addedDyes >= 4 || !seenDyes.Add(dyeId))
                    return;
                var st = equipment.GetDyeById(dyeId);
                if (st is { Id: > 0 })
                {
                    list.Add(new(st.Name, st.Color, FormatRgbaHex(st.Color)));
                    addedDyes++;
                }
            }

            TryAddDye(state.MainHand.Dye1Id);
            TryAddDye(state.MainHand.Dye2Id);
            foreach (var slot in MainArmorSlots)
            {
                if (state.Equipment.TryGetValue(slot, out var eq) && eq.Item is not null)
                {
                    TryAddDye(eq.Dye1Id);
                    TryAddDye(eq.Dye2Id);
                }
            }
        }

        return list;
    }

    public static string BuildDiscordMarkdown(GlamourCardSummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"### ✨ {summary.Title}");
        if (!string.IsNullOrWhiteSpace(summary.CharacterName))
        {
            sb.Append($"**{summary.CharacterName}**");
            if (!string.IsNullOrWhiteSpace(summary.ServerOrFc))
                sb.Append($" — {summary.ServerOrFc}");
            sb.AppendLine();
        }
        sb.AppendLine($"*{summary.RaceClanLabel} • Lv. {summary.MinLevel} • {summary.CompatibleJobsLabel}*");
        sb.AppendLine();

        foreach (var item in summary.Items)
        {
            if (item.IsEmpty) continue;
            sb.Append($"- **{item.SlotLabel}:** {item.ItemName}");
            if (!string.IsNullOrWhiteSpace(item.ExtraTag))
                sb.Append($" `[{item.ExtraTag}]`");

            if (item.Dye1 is not null && item.Dye2 is not null)
                sb.Append($" *(🎨 {item.Dye1.Name} / {item.Dye2.Name})*");
            else if (item.Dye1 is not null)
                sb.Append($" *(🎨 {item.Dye1.Name})*");
            else if (item.Dye2 is not null)
                sb.Append($" *(🎨 2: {item.Dye2.Name})*");

            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    public static (int Width, int Height) GetTurntableDimensions(TurntableResolution res) => res switch
    {
        TurntableResolution.R480p => (854, 480),
        TurntableResolution.R720p => (1280, 720),
        TurntableResolution.R1080p => (1920, 1080),
        TurntableResolution.Square720 => (720, 720),
        _ => (1280, 720)
    };
}
