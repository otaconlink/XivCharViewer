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
            bool usesWeaponFolder = false;
            uint wepTlId = 0;

            for (int t = 0; t < row.ActionTimeline.Count; t++)
            {
                var tl = row.ActionTimeline[t].ValueNullable;
                var key = tl?.Key.ToString();
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                var pap = ResolvePapPath(101, key, weaponBtFolder: null);
                if (pap is not null)
                {
                    resolvedKey = key;
                    resolvedPap = pap;
                    wepTlId = tl?.WeaponTimeline.RowId ?? 0;
                    break;
                }

                // Per-weapon-class emotes (Battle Stance = emote/battle02, Victory = emote/battle03, Draw/Sheathe)
                // live inside each job's bt_* folder rather than bt_common!
                var wepPap = ResolvePapPath(101, key, weaponBtFolder: "bt_swd_sld");
                if (wepPap is not null)
                {
                    resolvedKey = key;
                    resolvedPap = wepPap;
                    usesWeaponFolder = true;
                    wepTlId = tl?.WeaponTimeline.RowId ?? 0;
                    break;
                }
            }

            if (resolvedKey is null || resolvedPap is null)
                continue;

            if (!seenNames.Add(name))
                continue;

            // Detect paired intro (*_start) timeline in ActionTimeline[1] for two-stage emotes
            // (e.g. /bouquet sp62_start kneeling -> sp62_loop, /devourtaco sp91_start -> sp91_loop,
            //  /gridaniangulp sp72_start -> sp72_loop, dances, sit, sleep, play dead, cheers!)
            string? startKey = null;
            string? startPap = null;
            if (!usesWeaponFolder && row.ActionTimeline.Count > 1)
            {
                var tl1Key = row.ActionTimeline[1].ValueNullable?.Key.ToString();
                if (!string.IsNullOrWhiteSpace(tl1Key) &&
                    !string.Equals(tl1Key, resolvedKey, StringComparison.OrdinalIgnoreCase) &&
                    tl1Key.EndsWith("_start", StringComparison.OrdinalIgnoreCase))
                {
                    var sp = ResolvePapPath(101, tl1Key, weaponBtFolder: null);
                    if (sp is not null)
                    {
                        startKey = tl1Key;
                        startPap = sp;
                    }
                }
            }

            var group = ClassifyEmoteGroup(name, resolvedKey, row.EmoteCategory.RowId);
            bool requiresWeapon = usesWeaponFolder || row.DrawsWeapon;
            // Only emotes that actually draw/wield weapons in FFXIV (Emote.DrawsWeapon or per-job bt_* emotes)
            // keep weapons visible; unarmed emotes in Combat (Box, Ranger Poses, Power Up, Megaflare, etc.) hide weapons!
            bool keepWeapons = requiresWeapon;

            // Extract official slash commands (/dance, /vpose, /devourtaco, /divinetiara, etc.) from TextCommand
            string? primaryCmd = null;
            string? allCmds = null;
            var tc = row.TextCommand.ValueNullable;
            if (tc is not null)
            {
                var cmdList = new List<string>(4);
                void AddCmd(string? s)
                {
                    if (!string.IsNullOrWhiteSpace(s) && !cmdList.Contains(s, StringComparer.OrdinalIgnoreCase))
                        cmdList.Add(s.Trim());
                }
                AddCmd(tc.Value.Command.ToString());
                AddCmd(tc.Value.ShortCommand.ToString());
                AddCmd(tc.Value.Alias.ToString());
                AddCmd(tc.Value.ShortAlias.ToString());
                if (cmdList.Count > 0)
                {
                    primaryCmd = cmdList[0];
                    allCmds = string.Join(" ", cmdList);
                }
            }

            _emotes.Add(new EmoteInfo(
                row.RowId,
                name,
                row.Icon,
                resolvedKey,
                resolvedPap,
                group,
                row.EmoteCategory.RowId,
                KeepWeaponsVisible: keepWeapons,
                RequiresWeapon: requiresWeapon,
                UsesWeaponFolder: usesWeaponFolder,
                WeaponTimelineId: wepTlId,
                TmbKey: resolvedKey,
                SlashCommand: primaryCmd,
                SearchCommands: allCmds,
                StartTimelineKey: startKey,
                StartPapPath: startPap));
        }

        LoadCombatSkillAnimations();

        _emotes.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        _expressions.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        _loaded = true;
    }

    private static readonly string[] CombatAnimFolders =
    [
        "bt_common", "bt_swd_sld", "bt_2sw_emp", "bt_2ax_emp", "bt_2sp_emp", "bt_2bw_emp",
        "bt_stf_sld", "bt_2st_emp", "bt_rod_emp", "bt_2bk_emp", "bt_clw_clw", "bt_dgr_dgr",
        "bt_2kt_emp", "bt_2gb_emp", "bt_2km_emp", "bt_2ff_emp", "bt_2gn_emp", "bt_2gl_emp",
        "bt_2rp_emp", "bt_chk_chk", "bt_bld_bld", "bt_brs_plt", "bt_axe_sld"
    ];

    private void LoadCombatSkillAnimations()
    {
        var actSheet = _data.GetExcelSheet<Lumina.Excel.Sheets.Action>();
        if (actSheet is null)
            return;

        var seenSkills = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenTimelines = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in actSheet)
        {
            if (!row.IsPlayerAction)
                continue;

            var name = row.Name.ToString();
            if (string.IsNullOrWhiteSpace(name))
                continue;

            var tl = row.AnimationEnd.ValueNullable;
            var key = tl?.Key.ToString();
            if (string.IsNullOrWhiteSpace(key))
                continue;

            // Keep only real combat weapon skills, abilities, and spells (Limit Breaks excluded per user preference)
            if (!key.StartsWith("ws/", StringComparison.OrdinalIgnoreCase) &&
                !key.StartsWith("ability/", StringComparison.OrdinalIgnoreCase) &&
                !key.StartsWith("magic/", StringComparison.OrdinalIgnoreCase))
                continue;

            string? resolvedSubPath = null;
            string? resolvedPap = null;

            foreach (string folder in CombatAnimFolders)
            {
                string candidate = $"chara/human/c0101/animation/a0001/{folder}/{key}.pap";
                if (_data.FileExists(candidate))
                {
                    resolvedSubPath = $"{folder}/{key}";
                    resolvedPap = candidate;
                    break;
                }
            }

            if (resolvedSubPath is null || resolvedPap is null)
                continue;

            string jobAbbr = row.ClassJob.ValueNullable?.Abbreviation.ToString() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(jobAbbr))
                jobAbbr = InferJobFromActionKey(key);
            if (string.IsNullOrWhiteSpace(jobAbbr))
                continue;

            string displayName = $"[{jobAbbr}] {name}";
            if (!seenSkills.Add(displayName))
                continue;
            // Avoid flooding the list with identical animations across upgraded traits/PvP clones
            if (!seenTimelines.Add($"{jobAbbr}:{resolvedSubPath}"))
                continue;

            string? actVfx = row.VFX.ValueNullable?.VFX.ValueNullable?.Location.ToString();
            string? castVfx = row.AnimationStart.ValueNullable?.VFX.ValueNullable?.Location.ToString();
            uint wepTlId = tl?.WeaponTimeline.RowId ?? 0;

            _emotes.Add(new EmoteInfo(
                100000u + row.RowId,
                displayName,
                row.Icon,
                resolvedSubPath,
                resolvedPap,
                EmoteGroup.CombatSkills,
                RawCategoryId: 99,
                KeepWeaponsVisible: true,
                RequiresWeapon: true,
                UsesWeaponFolder: false,
                JobAbbreviation: jobAbbr,
                WeaponTimelineId: wepTlId,
                TmbKey: key,
                ActionVfxName: string.IsNullOrWhiteSpace(actVfx) ? null : actVfx,
                CastVfxName: string.IsNullOrWhiteSpace(castVfx) ? null : castVfx));
        }
    }

    private static string InferJobFromActionKey(string key)
    {
        if (key.Contains("swd_sld") || key.Contains("swd_knight")) return "PLD";
        if (key.Contains("2ax_emp") || key.Contains("2ax_warrior")) return "WAR";
        if (key.Contains("2sw_emp") || key.Contains("2sw_dark")) return "DRK";
        if (key.Contains("2gb_emp") || key.Contains("2gb_bgb")) return "GNB";
        if (key.Contains("2sp_emp") || key.Contains("2sp_dragoon")) return "DRG";
        if (key.Contains("clw_clw") || key.Contains("clw_monk")) return "MNK";
        if (key.Contains("dgr_dgr") || key.Contains("dgr_ninja")) return "NIN";
        if (key.Contains("2kt_emp") || key.Contains("2kt_samrai")) return "SAM";
        if (key.Contains("2km_emp") || key.Contains("2km_reaper")) return "RPR";
        if (key.Contains("bld_bld") || key.Contains("bld_viper")) return "VPR";
        if (key.Contains("2bw_emp") || key.Contains("2bw_bard")) return "BRD";
        if (key.Contains("2gn_emp") || key.Contains("2gn_machin")) return "MCH";
        if (key.Contains("chk_chk") || key.Contains("chk_dancer")) return "DNC";
        if (key.Contains("thm_black")) return "BLM";
        if (key.Contains("swl_summon")) return "SMN";
        if (key.Contains("2rp_emp") || key.Contains("2rp_redmage")) return "RDM";
        if (key.Contains("brs_pictomancer")) return "PCT";
        if (key.Contains("rod_aoz")) return "BLU";
        if (key.Contains("cnj_white")) return "WHM";
        if (key.Contains("2gl_astro")) return "AST";
        if (key.Contains("2ff_sage")) return "SGE";
        if (key.Contains("axe_sld") || key.Contains("bst_beastmaster")) return "BST";
        return string.Empty;
    }

    public IReadOnlyList<FacialExpressionInfo> GetFacialExpressions()
    {
        EnsureLoaded();
        return _expressions;
    }

    public int GetCountByGroup(EmoteGroup group, WeaponItem? equippedWeapon = null, bool filterCombatByWeapon = false)
    {
        EnsureLoaded();
        HashSet<string>? allowedJobs = filterCombatByWeapon && group == EmoteGroup.CombatSkills
            ? AtchService.GetCompatibleJobs(equippedWeapon)
            : null;

        int count = 0;
        foreach (var e in _emotes)
        {
            if (e.Group != group) continue;
            if (allowedJobs is not null && !IsSkillCompatible(e, allowedJobs)) continue;
            count++;
        }
        return count;
    }

    public List<EmoteInfo> SearchEmotes(
        string? query,
        int maxResults = 2000,
        EmoteGroup? groupFilter = null,
        WeaponItem? equippedWeapon = null,
        bool filterCombatByWeapon = false,
        bool includeCombatSkills = true)
    {
        EnsureLoaded();
        HashSet<string>? allowedJobs = filterCombatByWeapon
            ? AtchService.GetCompatibleJobs(equippedWeapon)
            : null;

        bool Matches(EmoteInfo e)
        {
            if (groupFilter.HasValue)
            {
                if (e.Group != groupFilter.Value)
                    return false;
            }
            else if (!includeCombatSkills && e.Group == EmoteGroup.CombatSkills)
            {
                return false;
            }
            if (allowedJobs is not null && e.Group == EmoteGroup.CombatSkills && !IsSkillCompatible(e, allowedJobs))
                return false;
            return true;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            var res = new List<EmoteInfo>();
            foreach (var e in _emotes)
            {
                if (!Matches(e)) continue;
                res.Add(e);
                if (res.Count >= maxResults) break;
            }
            return res;
        }

        var q = query.Trim();
        var qNoSlash = q.StartsWith('/') ? q[1..] : q;
        var starts = new List<EmoteInfo>();
        var contains = new List<EmoteInfo>();
        foreach (var e in _emotes)
        {
            if (!Matches(e)) continue;

            bool cmdStarts = MatchesCommand(e.SearchCommands, q, qNoSlash, startsWithOnly: true);
            bool cmdContains = !cmdStarts && MatchesCommand(e.SearchCommands, q, qNoSlash, startsWithOnly: false);

            if (e.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase) || cmdStarts)
                starts.Add(e);
            else if (e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || cmdContains)
                contains.Add(e);
        }
        starts.AddRange(contains);
        return starts.Take(maxResults).ToList();
    }

    private static bool MatchesCommand(string? searchCommands, string q, string qNoSlash, bool startsWithOnly)
    {
        if (string.IsNullOrEmpty(searchCommands) || string.IsNullOrEmpty(qNoSlash))
            return false;

        foreach (var token in searchCommands.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            string tokNoSlash = token.StartsWith('/') ? token[1..] : token;
            if (startsWithOnly)
            {
                if (token.StartsWith(q, StringComparison.OrdinalIgnoreCase) ||
                    tokNoSlash.StartsWith(qNoSlash, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            else
            {
                if (token.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    tokNoSlash.Contains(qNoSlash, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static bool IsSkillCompatible(EmoteInfo emote, HashSet<string> allowedJobs)
    {
        if (allowedJobs.Count == 0)
            return false;
        return !string.IsNullOrEmpty(emote.JobAbbreviation) && allowedJobs.Contains(emote.JobAbbreviation);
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

    public string? ResolvePapForRace(int raceCode, string timelineKey, string? weaponBtFolder = null)
        => ResolvePapPath(raceCode, timelineKey, weaponBtFolder);

    private string? ResolvePapPath(int targetRaceCode, string timelineKey, string? weaponBtFolder = null)
    {
        string key = timelineKey.TrimStart('/');
        int[] fallbacks = targetRaceCode == 101
            ? [101, 201]
            : targetRaceCode % 200 == 1
                ? [targetRaceCode, 101, 201]
                : [targetRaceCode, 201, 101];

        foreach (int rc in fallbacks)
        {
            if (!string.IsNullOrWhiteSpace(weaponBtFolder))
            {
                string pWep = $"chara/human/c{rc:D4}/animation/a0001/{weaponBtFolder}/{key}.pap";
                if (_data.FileExists(pWep))
                    return pWep;
            }

            // Direct subfolder key (e.g. "bt_2sw_emp/ws/bt_2sw_emp/ws_s01" or "bt_common/ability/...")
            string pDirect = $"chara/human/c{rc:D4}/animation/a0001/{key}.pap";
            if (_data.FileExists(pDirect))
                return pDirect;

            string pCommon = $"chara/human/c{rc:D4}/animation/a0001/bt_common/{key}.pap";
            if (_data.FileExists(pCommon))
                return pCommon;
        }

        return null;
    }
}
