using Lumina.Excel.Sheets;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Read-only catalog of playable FFXIV Emotes backed by the Emote & ActionTimeline Excel sheets.
/// Resolves per-race .pap files with fallback to c0101/c0201 shared animations.
/// </summary>
public sealed class EmoteCatalog
{
    private readonly GameDataService _data;
    private readonly List<EmoteInfo> _emotes = new();
    private readonly List<FacialExpressionInfo> _expressions = new();
    private bool _loaded;

    public EmoteCatalog(GameDataService data)
    {
        _data = data;
    }

    public void EnsureLoaded()
    {
        if (_loaded)
            return;

        _emotes.Clear();
        _expressions.Clear();
        var sheet = _data.GetExcelSheet<Emote>();
        if (sheet is null)
        {
            _loaded = true;
            return;
        }

        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenExprNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in sheet)
        {
            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            // Category 3 = Facial Expressions (Smile, Wink, Angry, Sad, Surprised, Kiss, etc.)
            if (row.EmoteCategory.RowId == 3)
            {
                string? exprKey = null;
                for (int t = 0; t < row.ActionTimeline.Count; t++)
                {
                    var key = row.ActionTimeline[t].ValueNullable?.Key.ToString();
                    if (!string.IsNullOrWhiteSpace(key) && key.Contains("facial/", StringComparison.OrdinalIgnoreCase))
                    {
                        exprKey = key;
                        break;
                    }
                }
                if (exprKey is not null && seenExprNames.Add(name))
                    _expressions.Add(new FacialExpressionInfo(row.RowId, name, row.Icon, exprKey));
                continue;
            }

            // Find the first valid ActionTimeline key that maps to an existing .pap file
            string? resolvedKey = null;
            string? resolvedPap = null;

            for (int t = 0; t < row.ActionTimeline.Count; t++)
            {
                var tl = row.ActionTimeline[t].ValueNullable;
                var key = tl?.Key.ToString();
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                var pap = ResolvePapPath(101, key);
                if (pap is not null)
                {
                    resolvedKey = key;
                    resolvedPap = pap;
                    break;
                }
            }

            if (resolvedKey is null || resolvedPap is null)
                continue;

            if (!seenNames.Add(name))
                continue;

            var group = ClassifyEmoteGroup(name, resolvedKey, row.EmoteCategory.RowId);
            _emotes.Add(new EmoteInfo(row.RowId, name, row.Icon, resolvedKey, resolvedPap, group, row.EmoteCategory.RowId));
        }

        _emotes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        _expressions.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        _loaded = true;
    }

    public IReadOnlyList<FacialExpressionInfo> GetFacialExpressions()
    {
        EnsureLoaded();
        return _expressions;
    }

    public int GetCountByGroup(EmoteGroup group)
    {
        EnsureLoaded();
        int count = 0;
        foreach (var e in _emotes)
            if (e.Group == group) count++;
        return count;
    }

    public List<EmoteInfo> SearchEmotes(string? query, int maxResults = 300, EmoteGroup? groupFilter = null)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(query))
        {
            if (groupFilter is null)
                return _emotes.Take(maxResults).ToList();

            var res = new List<EmoteInfo>();
            foreach (var e in _emotes)
            {
                if (e.Group == groupFilter.Value)
                {
                    res.Add(e);
                    if (res.Count >= maxResults) break;
                }
            }
            return res;
        }

        var q = query.Trim();
        var starts = new List<EmoteInfo>();
        var contains = new List<EmoteInfo>();
        foreach (var e in _emotes)
        {
            if (groupFilter.HasValue && e.Group != groupFilter.Value)
                continue;

            if (e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                starts.Add(e);
            else if (e.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                contains.Add(e);
        }
        starts.AddRange(contains);
        return starts.Take(maxResults).ToList();
    }

    private static EmoteGroup ClassifyEmoteGroup(string name, string timelineKey, uint categoryId)
    {
        string n = name.ToLowerInvariant();
        string k = timelineKey.ToLowerInvariant();

        // 1. Dances
        if (n.Contains("dance") || k.Contains("dance") ||
            n.Contains("step") || n.Contains("manderville") || n.Contains("bee's knees") ||
            n.Contains("lali-hop") || n.Contains("songbird") || n.Contains("get fantasy") ||
            n.Contains("moogle") || n.Contains("popoto") || n.Contains("twirl"))
            return EmoteGroup.Dances;

        // 2. Combat, Weapons & Victory
        if (n.Contains("battle") || n.Contains("victory") || n.Contains("stance") ||
            k.Contains("bstance") || k.Contains("vpose") || k.Contains("battle") ||
            n.Contains("box") || n.Contains("punch") || n.Contains("kick") ||
            n.Contains("ranger") || n.Contains("power up") || n.Contains("zantetsuken") ||
            n.Contains("ultima") || n.Contains("megaflare") || n.Contains("diamond dust") ||
            n.Contains("shinryu") || n.Contains("omega") || n.Contains("slash") ||
            n.Contains("charge") || n.Contains("provoke") || n.Contains("draw"))
            return EmoteGroup.Combat;

        // 3. Poses, Sitting, Resting & Exercise
        if (n.Contains("sit") || n.Contains("doze") || n.Contains("sleep") ||
            n.Contains("pose") || n.Contains("lean") || n.Contains("squat") ||
            n.Contains("push-up") || n.Contains("play dead") || n.Contains("kneel") ||
            n.Contains("pray") || n.Contains("meditate") || n.Contains("stretch") ||
            n.Contains("at ease") || n.Contains("attention") || n.Contains("guard") ||
            n.Contains("relax") || n.Contains("breath control") || n.Contains("elucidate") ||
            k.Contains("sit") || k.Contains("doze") || k.Contains("sleep") || k.Contains("pose"))
            return EmoteGroup.Poses;

        // 4. Social & Greetings
        if (n.Contains("bow") || n.Contains("wave") || n.Contains("welcome") ||
            n.Contains("goodbye") || n.Contains("hug") || n.Contains("embrace") ||
            n.Contains("dote") || n.Contains("pet") || n.Contains("poke") ||
            n.Contains("slap") || n.Contains("cheer") || n.Contains("clap") ||
            n.Contains("applaud") || n.Contains("congratulate") || n.Contains("comfort") ||
            n.Contains("encourage") || n.Contains("rally") || n.Contains("thank") ||
            n.Contains("apologize") || n.Contains("grovel") || n.Contains("beckon") ||
            n.Contains("point") || n.Contains("yes") || n.Contains("no") ||
            n.Contains("nod") || n.Contains("shrug") || n.Contains("hand over") ||
            n.Contains("fist") || n.Contains("high five") || n.Contains("toast") ||
            n.Contains("kiss") || n.Contains("heart") || n.Contains("salute") ||
            n.Contains("greet") || n.Contains("lali-ho") || n.Contains("huzzah") ||
            n.Contains("wasshoi") || n.Contains("respect") || n.Contains("converse") ||
            n.Contains("whisper") || n.Contains("beckon"))
            return EmoteGroup.Social;

        // 5. Reactions & Emotions
        if (n.Contains("laugh") || n.Contains("chuckle") || n.Contains("cry") ||
            n.Contains("weep") || n.Contains("angry") || n.Contains("furious") ||
            n.Contains("fume") || n.Contains("sulk") || n.Contains("pout") ||
            n.Contains("blush") || n.Contains("panic") || n.Contains("fluster") ||
            n.Contains("shock") || n.Contains("surpris") || n.Contains("stagger") ||
            n.Contains("faint") || n.Contains("psych") || n.Contains("joy") ||
            n.Contains("happy") || n.Contains("disappoint") || n.Contains("doubt") ||
            n.Contains("think") || n.Contains("ponder") || n.Contains("huh") ||
            n.Contains("me") || n.Contains("lookout") || n.Contains("examine") ||
            n.Contains("shiver") || n.Contains("sweat") || n.Contains("facepalm") ||
            n.Contains("vexed") || n.Contains("upset") || n.Contains("deny") ||
            n.Contains("aback") || n.Contains("amazed") || n.Contains("eureka") ||
            n.Contains("deride") || n.Contains("sneer") || n.Contains("mock") ||
            n.Contains("scoff") || n.Contains("tremble") || n.Contains("cry") ||
            n.Contains("soothe") || n.Contains("taunt") || n.Contains("mime"))
            return EmoteGroup.Reactions;

        // 6. Special / Activities (Category 2 Special emotes: eating, drinking, reading, props, seasonal, etc.)
        return categoryId == 2 ? EmoteGroup.Special : EmoteGroup.Social;
    }

    public int TotalCount
    {
        get { EnsureLoaded(); return _emotes.Count; }
    }

    public string? ResolvePapForRace(int raceCode, string timelineKey)
        => ResolvePapPath(raceCode, timelineKey);

    private string? ResolvePapPath(int targetRaceCode, string timelineKey)
    {
        string key = timelineKey.TrimStart('/');
        int[] fallbacks = targetRaceCode == 101
            ? [101, 201]
            : targetRaceCode % 200 == 1
                ? [targetRaceCode, 101, 201]
                : [targetRaceCode, 201, 101];

        foreach (int rc in fallbacks)
        {
            string p1 = $"chara/human/c{rc:D4}/animation/a0001/bt_common/{key}.pap";
            if (_data.FileExists(p1))
                return p1;

            string p2 = $"chara/human/c{rc:D4}/animation/a0001/{key}.pap";
            if (_data.FileExists(p2))
                return p2;
        }

        return null;
    }
}
