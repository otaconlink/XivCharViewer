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

            _emotes.Add(new EmoteInfo(row.RowId, name, row.Icon, resolvedKey, resolvedPap));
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

    public List<EmoteInfo> SearchEmotes(string? query, int maxResults = 120)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(query))
            return _emotes.Take(maxResults).ToList();

        var q = query.Trim();
        var starts = new List<EmoteInfo>();
        var contains = new List<EmoteInfo>();
        foreach (var e in _emotes)
        {
            if (e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                starts.Add(e);
            else if (e.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                contains.Add(e);
        }
        starts.AddRange(contains);
        return starts.Take(maxResults).ToList();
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
