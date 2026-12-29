using System.Numerics;
using System.Text;
using Lumina.Data;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

/// <summary>
/// Read-only parser for FFXIV's official per-race weapon attachment offset tables
/// (chara/xls/attachoffset/cXXXX.atch) plus weapon category → battle folder / job mappings.
/// </summary>
public sealed class AtchService
{
    public readonly record struct AtchTransform(
        string BoneName,
        Vector3 Position,
        Quaternion Rotation,
        Vector3 Scale);

    public readonly record struct WeaponProfile(
        string MainAtchTag,
        string SubAtchTag,
        string BattleFolder,
        ushort FallbackAnimModelId,
        bool HideWhenSheathed,
        bool SubAlwaysSheathed,
        string[] CompatibleJobs);

    private sealed class ParsedAtch
    {
        public Dictionary<string, AtchTransform[]> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private readonly GameDataService _data;
    private readonly Dictionary<int, ParsedAtch?> _cache = new();

    public AtchService(GameDataService data)
    {
        _data = data;
    }

    public void ClearCache() => _cache.Clear();

    /// <summary>
    /// Looks up the official per-race bone, position, Euler rotation, and scale from cXXXX.atch.
    /// State 0 = Drawn (in hand / active), State 1 = Sheathed (on back / hip).
    /// </summary>
    public AtchTransform? GetTransform(int raceCode, string atchTag, bool sheathed)
    {
        if (string.IsNullOrWhiteSpace(atchTag))
            return null;

        var parsed = GetOrParse(raceCode) ?? GetOrParse(101);
        if (parsed is null)
            return null;

        if (!parsed.Entries.TryGetValue(atchTag, out var states) || states.Length == 0)
            return null;

        int stateIdx = sheathed && states.Length > 1 ? 1 : 0;
        return states[stateIdx];
    }

    public static WeaponProfile GetWeaponProfile(WeaponItem weapon)
    {
        string cat = weapon.CategoryName ?? string.Empty;

        if (cat.Contains("Pugilist", StringComparison.OrdinalIgnoreCase))
            return new("clw", "clw", "bt_clw_clw", 301, HideWhenSheathed: true, SubAlwaysSheathed: false, ["PGL", "MNK"]);
        if (cat.Contains("Gladiator", StringComparison.OrdinalIgnoreCase))
            return new("swd", "sld", "bt_swd_sld", 201, false, false, ["GLA", "PLD"]);
        if (cat.Contains("Marauder", StringComparison.OrdinalIgnoreCase))
            return new("2ax", "", "bt_2ax_emp", 401, false, false, ["MRD", "WAR"]);
        if (cat.Contains("Archer", StringComparison.OrdinalIgnoreCase))
            return new("2bw", "qvr", "bt_2bw_emp", 601, false, SubAlwaysSheathed: true, ["ARC", "BRD"]);
        if (cat.Contains("Lancer", StringComparison.OrdinalIgnoreCase))
            return new("2sp", "", "bt_2sp_emp", 501, false, false, ["LNC", "DRG"]);
        if (cat.Contains("Thaumaturge", StringComparison.OrdinalIgnoreCase))
            return new(weapon.IsTwoHanded || cat.Contains("Two-handed", StringComparison.OrdinalIgnoreCase) ? "2st" : "rod", "", "bt_stf_sld", 1001, false, false, ["THM", "BLM"]);
        if (cat.Contains("Conjurer", StringComparison.OrdinalIgnoreCase))
            return new(weapon.IsTwoHanded || cat.Contains("Two-handed", StringComparison.OrdinalIgnoreCase) ? "2st" : "stf", "", "bt_stf_sld", 801, false, false, ["CNJ", "WHM"]);
        if (cat.Contains("Arcanist", StringComparison.OrdinalIgnoreCase) || cat.Contains("Grimoire", StringComparison.OrdinalIgnoreCase))
            return new("2bk", "", "bt_2bk_emp", 1701, false, false, ["ACN", "SMN", "SCH"]);
        if (weapon.IsShield || cat.Equals("Shield", StringComparison.OrdinalIgnoreCase))
            return new("sld", "", "bt_swd_sld", 101, false, false, ["GLA", "PLD", "CNJ", "WHM", "THM", "BLM", "BST"]);
        if (cat.Contains("Rogue", StringComparison.OrdinalIgnoreCase))
            return new("dgr", "dgr", "bt_dgr_dgr", 1801, false, false, ["ROG", "NIN"]);
        if (cat.Contains("Dark Knight", StringComparison.OrdinalIgnoreCase))
            return new("2sw", "", "bt_2sw_emp", 1501, false, false, ["DRK"]);
        if (cat.Contains("Machinist", StringComparison.OrdinalIgnoreCase))
            return new("2gn", "bag", "bt_2gn_emp", 2001, false, SubAlwaysSheathed: true, ["MCH"]);
        if (cat.Contains("Astrologian", StringComparison.OrdinalIgnoreCase))
            return new("2gl", "crd", "bt_2gl_emp", 2101, false, SubAlwaysSheathed: true, ["AST"]);
        if (cat.Contains("Samurai", StringComparison.OrdinalIgnoreCase))
            return new("2kt", "2kt", "bt_2kt_emp", 2201, false, SubAlwaysSheathed: true, ["SAM"]);
        if (cat.Contains("Red Mage", StringComparison.OrdinalIgnoreCase))
            return new("2rp", "orb", "bt_2rp_emp", 2301, false, false, ["RDM"]);
        if (cat.Contains("Scholar", StringComparison.OrdinalIgnoreCase))
            return new("2bk", "", "bt_2bk_emp", 1701, false, false, ["SCH", "ACN"]);
        if (cat.Contains("Blue Mage", StringComparison.OrdinalIgnoreCase))
            return new("rod", "", "bt_rod_emp", 2401, false, false, ["BLU"]);
        if (cat.Contains("Gunbreaker", StringComparison.OrdinalIgnoreCase))
            return new("2gb", "", "bt_2gb_emp", 2501, false, false, ["GNB"]);
        if (cat.Contains("Dancer", StringComparison.OrdinalIgnoreCase))
            return new("chk", "chk", "bt_chk_chk", 2601, false, false, ["DNC"]);
        if (cat.Contains("Reaper", StringComparison.OrdinalIgnoreCase))
            return new("2km", "", "bt_2km_emp", 2801, false, false, ["RPR"]);
        if (cat.Contains("Sage", StringComparison.OrdinalIgnoreCase))
            return new("2ff", "", "bt_2ff_emp", 2701, false, false, ["SGE"]);
        if (cat.Contains("Viper", StringComparison.OrdinalIgnoreCase))
            return new("bld", "bll", "bt_bld_bld", 3101, false, false, ["VPR"]);
        if (cat.Contains("Pictomancer", StringComparison.OrdinalIgnoreCase))
            return new("brs", "plt", "bt_brs_plt", 2901, false, false, ["PCT"]);
        if (cat.Contains("Beastmaster", StringComparison.OrdinalIgnoreCase))
            return new("axe", "sld", "bt_axe_sld", 3401, false, false, ["BST"]);

        return new("swd", "", "bt_swd_sld", 201, false, false, []);
    }

    public static string GetBattleAnimFolder(WeaponItem? weapon)
        => weapon is null ? "bt_common" : GetWeaponProfile(weapon).BattleFolder;

    public static HashSet<string> GetCompatibleJobs(WeaponItem? weapon)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (weapon is null)
            return set;

        var profile = GetWeaponProfile(weapon);
        foreach (var j in profile.CompatibleJobs)
            set.Add(j);

        return set;
    }

    private ParsedAtch? GetOrParse(int raceCode)
    {
        if (_cache.TryGetValue(raceCode, out var cached))
            return cached;

        string path = $"chara/xls/attachoffset/c{raceCode:D4}.atch";
        var raw = _data.GetFile<FileResource>(path);
        if (raw is null || raw.Data.Length < 64)
        {
            _cache[raceCode] = null;
            return null;
        }

        var d = raw.Data;
        ushort numEntries = BitConverter.ToUInt16(d, 0);
        ushort numStates = BitConverter.ToUInt16(d, 2);
        if (numEntries == 0 || numStates == 0)
        {
            _cache[raceCode] = null;
            return null;
        }

        // Layout verified directly from FFXIV cXXXX.atch:
        //   0x00: u16 numEntries, u16 numStates
        //   0x04: numEntries * 4 bytes = reversed 3-char ASCII tag + NUL
        //   After tag table: bitfield ceil(numEntries/8) padded to 32-byte boundary (offset = 4 + numEntries*4 + pad)
        //   Actually: let's locate the start of the 32-byte state array cleanly via exact size arithmetic or string offset check.
        int tagEnd = 4 + numEntries * 4;
        int bitfieldBytes = ((numEntries + 31) / 32) * 4;
        // Pad to 32-byte section (c0801: numEntries=142 -> tagEnd=572 -> stateStart=604 -> delta=32 bytes!)
        int stateStart = tagEnd + ((bitfieldBytes + 31) / 32) * 32;
        if (stateStart + numEntries * numStates * 32 > d.Length)
            stateStart = tagEnd + bitfieldBytes;

        var parsed = new ParsedAtch();
        for (int i = 0; i < numEntries; i++)
        {
            int to = 4 + i * 4;
            if (to + 4 > d.Length) break;
            // Tags are stored in little-endian reversed order (e.g. "xa2\0" -> "2ax")
            char c0 = (char)d[to + 2];
            char c1 = (char)d[to + 1];
            char c2 = (char)d[to + 0];
            string tag = new string([c0, c1, c2]).Trim('\0');
            if (string.IsNullOrWhiteSpace(tag))
                continue;

            var states = new AtchTransform[numStates];
            for (int s = 0; s < numStates; s++)
            {
                int o = stateStart + (i * numStates + s) * 32;
                if (o + 32 > d.Length) break;

                int strOff = BitConverter.ToInt32(d, o);
                string bone = ReadNullTerminatedAscii(d, strOff);
                float scale = BitConverter.ToSingle(d, o + 4);
                float tx = BitConverter.ToSingle(d, o + 8);
                float ty = BitConverter.ToSingle(d, o + 12);
                float tz = BitConverter.ToSingle(d, o + 16);
                float rx = BitConverter.ToSingle(d, o + 20);
                float ry = BitConverter.ToSingle(d, o + 24);
                float rz = BitConverter.ToSingle(d, o + 28);

                // FFXIV .atch Euler angles use intrinsic XYZ (row-vector Rx * Ry * Rz)
                var rotMat = Matrix4x4.CreateRotationX(rx)
                           * Matrix4x4.CreateRotationY(ry)
                           * Matrix4x4.CreateRotationZ(rz);
                var q = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(rotMat));

                states[s] = new AtchTransform(
                    bone,
                    new Vector3(tx, ty, tz),
                    q,
                    new Vector3(scale, scale, scale));
            }

            parsed.Entries[tag] = states;
        }

        _cache[raceCode] = parsed;
        return parsed;
    }

    private static string ReadNullTerminatedAscii(byte[] buf, int offset)
    {
        if (offset < 0 || offset >= buf.Length)
            return string.Empty;
        int end = offset;
        while (end < buf.Length && buf[end] != 0)
            end++;
        return Encoding.ASCII.GetString(buf, offset, end - offset);
    }
}
