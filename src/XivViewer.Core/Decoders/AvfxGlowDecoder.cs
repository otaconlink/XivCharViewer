using System.Numerics;
using System.Text;
using Lumina.Data;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Lightweight read-only parser for FFXIV binary .avfx (reversed 4CC chunk tree) files.
/// Extracts authentic primary & secondary glow colors from glowing weapon VFX (vwXXXX.avfx)
/// so drawn relic, primal, savage, and ultimate weapons render their real elemental/aetherial aura.
/// </summary>
public static class AvfxGlowDecoder
{
    public static WeaponVfxInfo? DecodeWeaponVfx(GameDataService data, ushort weaponId, ushort bodyId, ushort vfxId)
    {
        if (weaponId == 0 || bodyId == 0 || vfxId == 0)
            return null;

        string avfxPath = $"chara/weapon/w{weaponId:D4}/obj/body/b{bodyId:D4}/vfx/eff/vw{vfxId:D4}.avfx";
        return DecodeFromPath(data, avfxPath, vfxId);
    }

    /// <summary>
    /// Extracts primary & secondary glow colors from any FFXIV .avfx file path.
    /// </summary>
    public static WeaponVfxInfo? DecodeFromPath(GameDataService data, string avfxPath, ushort vfxId = 1)
    {
        if (string.IsNullOrWhiteSpace(avfxPath))
            return null;

        var raw = data.GetFile<FileResource>(avfxPath);
        if (raw is null || raw.Data.Length < 16)
            return null;

        var colors = new List<Vector3>();
        WalkChunks(raw.Data, 0, raw.Data.Length, colors, depth: 0);

        if (colors.Count == 0)
        {
            return new WeaponVfxInfo(
                avfxPath,
                vfxId,
                PrimaryColor: new Vector3(1.0f, 0.85f, 0.55f),
                SecondaryColor: new Vector3(0.95f, 0.65f, 0.30f),
                Intensity: 1.0f);
        }

        // Rank extracted AVFX color keyframes by chromaticity + brightness to pick the true signature glow colors
        var ranked = colors
            .Select(c =>
            {
                float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                float min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
                float chroma = max - min;
                float score = chroma * 1.4f + max * 0.6f;
                return (Color: c, Max: max, Chroma: chroma, Score: score);
            })
            .Where(x => x.Max > 0.22f)
            .OrderByDescending(x => x.Score)
            .ToList();

        Vector3 primary = ranked.Count > 0 ? ClampGlow(ranked[0].Color) : new Vector3(1.0f, 0.85f, 0.55f);

        // Pick a distinct secondary color (darker/warmer/cooler trail color) for the particle gradient
        Vector3 secondary = primary * 0.65f;
        foreach (var cand in ranked.Skip(1))
        {
            var clamped = ClampGlow(cand.Color);
            if (Vector3.Distance(clamped, primary) > 0.22f)
            {
                secondary = clamped;
                break;
            }
        }

        float intensity = Math.Clamp(0.85f + MathF.Min(colors.Count, 40) * 0.015f, 0.85f, 1.45f);
        return new WeaponVfxInfo(avfxPath, vfxId, primary, secondary, intensity);
    }

    /// <summary>
    /// Decodes a combat skill's real visual effect palette, style, and official FFXIV .atex textures
    /// by inspecting its .tmb timeline (chara/action/{TmbKey}.tmb) and Action/Cast .avfx files.
    /// </summary>
    public static SkillVfxInfo? DecodeSkillVfx(GameDataService data, EmoteInfo emote, TextureDecoder? textureDecoder = null)
    {
        if (emote.Group != EmoteGroup.CombatSkills)
            return null;

        var avfxPaths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            if (path.StartsWith("vfx/camera/", StringComparison.OrdinalIgnoreCase)) return;
            if (path.EndsWith("cmws_shoot1c.avfx", StringComparison.OrdinalIgnoreCase)) return;
            if (path.EndsWith("cmab_shoot1c.avfx", StringComparison.OrdinalIgnoreCase)) return;
            if (seen.Add(path) && data.FileExists(path))
                avfxPaths.Add(path);
        }

        // Prioritize cast/aura VFX first for spells so their authentic sigil & elemental textures lead
        if (!string.IsNullOrWhiteSpace(emote.CastVfxName))
            TryAdd($"vfx/common/eff/{emote.CastVfxName}.avfx");
        if (!string.IsNullOrWhiteSpace(emote.ActionVfxName))
            TryAdd($"vfx/common/eff/{emote.ActionVfxName}.avfx");

        if (!string.IsNullOrWhiteSpace(emote.TmbKey))
        {
            string tmbPath = $"chara/action/{emote.TmbKey}.tmb";
            var tmb = data.GetFile<FileResource>(tmbPath);
            if (tmb is not null && tmb.Data.Length > 16)
            {
                string ascii = Encoding.ASCII.GetString(tmb.Data);
                foreach (System.Text.RegularExpressions.Match m in
                    System.Text.RegularExpressions.Regex.Matches(ascii, @"vfx/[a-zA-Z0-9_/.-]+\.avfx"))
                {
                    TryAdd(m.Value);
                    if (avfxPaths.Count >= 6) break;
                }
            }
        }

        var allColors = new List<Vector3>();
        var atexPaths = new List<string>();
        var seenAtex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in avfxPaths.Take(5))
        {
            var raw = data.GetFile<FileResource>(path);
            if (raw is null || raw.Data.Length < 16) continue;

            WalkChunks(raw.Data, 0, raw.Data.Length, allColors, depth: 0);

            if (textureDecoder is not null)
            {
                string rawAscii = Encoding.ASCII.GetString(raw.Data);
                foreach (System.Text.RegularExpressions.Match m in
                    System.Text.RegularExpressions.Regex.Matches(rawAscii, @"vfx/[a-zA-Z0-9_/.-]+\.atex"))
                {
                    string texPath = m.Value;
                    string fname = Path.GetFileName(texPath).ToLowerInvariant();
                    // Skip UV distortion / refraction / normal maps
                    if (fname.Contains("dist") || fname.Contains("nrm") || fname.Contains("bump"))
                        continue;
                    if (seenAtex.Add(texPath) && data.FileExists(texPath))
                        atexPaths.Add(texPath);
                }
            }
        }

        var style = ClassifySkillVfxStyle(emote.TmbKey ?? emote.TimelineKey);

        Vector3 primary;
        Vector3 secondary;
        Vector3 accent;
        if (allColors.Count > 0)
        {
            var ranked = allColors
                .Select(c =>
                {
                    float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                    float min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
                    float chroma = max - min;
                    return (Color: c, Max: max, Score: chroma * 1.45f + max * 0.55f);
                })
                .Where(x => x.Max > 0.20f)
                .OrderByDescending(x => x.Score)
                .ToList();

            primary = ranked.Count > 0 ? ClampGlow(ranked[0].Color) : DefaultJobColor(emote.JobAbbreviation);
            secondary = primary * 0.6f;
            accent = new Vector3(1.0f, 0.96f, 0.88f);

            foreach (var cand in ranked.Skip(1))
            {
                var clamped = ClampGlow(cand.Color);
                if (Vector3.Distance(clamped, primary) > 0.25f)
                {
                    secondary = clamped;
                    break;
                }
            }
            foreach (var cand in ranked.Skip(2))
            {
                var clamped = ClampGlow(cand.Color);
                if (Vector3.Distance(clamped, primary) > 0.25f && Vector3.Distance(clamped, secondary) > 0.25f)
                {
                    accent = clamped;
                    break;
                }
            }
        }
        else
        {
            primary = DefaultJobColor(emote.JobAbbreviation);
            secondary = primary * 0.55f;
            accent = new Vector3(1.0f, 0.95f, 0.85f);
        }

        // Decode up to 3 authentic FFXIV .atex textures (magic sigil circle, swirling stream/slash, spark particle)
        DecodedTexture? circleTex = null;
        DecodedTexture? streamTex = null;
        DecodedTexture? particleTex = null;
        if (textureDecoder is not null)
        {
            string? circlePath = PickBestAtex(atexPaths, ["aura607", "cybar", "moyo", "mahou", "ring", "circle", "aura001", "snic"])
                ?? (data.FileExists("vfx/common/texture/aura607_c.atex") ? "vfx/common/texture/aura607_c.atex" : null);

            string? streamPath = PickBestAtex(atexPaths, ["fire", "uv_", "elc_", "aura002", "bl_line", "sibuki", "line_", "obi", "ora", "wave", "aura"])
                ?? (data.FileExists("vfx/common/texture/aura002am.atex") ? "vfx/common/texture/aura002am.atex" : null);

            string? particlePath = PickBestAtex(atexPaths, ["glow", "ligt", "hit_", "star", "spark", "snic"])
                ?? (data.FileExists("vfx/common/texture/glow601_c.atex") ? "vfx/common/texture/glow601_c.atex" : null);

            if (circlePath is not null) circleTex = textureDecoder.Decode(circlePath);
            if (streamPath is not null) streamTex = textureDecoder.Decode(streamPath);
            if (particlePath is not null) particleTex = textureDecoder.Decode(particlePath);
        }

        float intensity = Math.Clamp(1.0f + MathF.Min(avfxPaths.Count, 4) * 0.12f, 1.0f, 1.45f);
        return new SkillVfxInfo(style, primary, secondary, accent, intensity, avfxPaths.ToArray(), circleTex, streamTex, particleTex);
    }

    /// <summary>
    /// Decodes an emote's real embedded VFX (e.g. Divine Tiara, Divine Disk, Divine Arm, Diamond Dust,
    /// Megaflare, Power Up, Ultima, Zantetsuken, Songbird, Cheer On) including real AVFX colors,
    /// official .atex textures, and embedded 3D Modl geometry (half-float VDrw + VIdx).
    /// </summary>
    public static SkillVfxInfo? DecodeEmoteVfx(
        GameDataService data,
        IReadOnlyList<string> embeddedAvfxPaths,
        string emoteName,
        TextureDecoder? textureDecoder = null)
    {
        if (embeddedAvfxPaths is null || embeddedAvfxPaths.Count == 0)
            return null;

        var validPaths = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in embeddedAvfxPaths)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            if (p.StartsWith("vfx/camera/", StringComparison.OrdinalIgnoreCase)) continue;
            if (p.Contains("syncactiontimelineclip", StringComparison.OrdinalIgnoreCase)) continue;
            if (seen.Add(p) && data.FileExists(p))
                validPaths.Add(p);
        }

        if (validPaths.Count == 0)
            return null;

        // Prefer generic/universal c0c/0f file over race-specific overrides (e.g. emt_sp085_c0c over emt_sp085_1501c0c)
        validPaths.Sort((a, b) =>
        {
            bool aRace = System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(a), @"_\d{4}c");
            bool bRace = System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(b), @"_\d{4}c");
            return aRace.CompareTo(bRace);
        });

        var allColors = new List<Vector3>();
        var atexPaths = new List<string>();
        var seenAtex = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var models = new List<AvfxDecodedMesh>();
        var bindPoints = new List<AvfxBindPoint>();
        var seenBindIds = new HashSet<int>();

        foreach (var path in validPaths.Take(4))
        {
            var raw = data.GetFile<FileResource>(path);
            if (raw is null || raw.Data.Length < 16) continue;

            WalkChunks(raw.Data, 0, raw.Data.Length, allColors, depth: 0);
            if (models.Count < 3)
                ExtractAvfxModels(raw.Data, 0, raw.Data.Length, models, maxModels: 3, depth: 0);
            ExtractAvfxBindPoints(raw.Data, 0, raw.Data.Length, bindPoints, seenBindIds, depth: 0);

            if (textureDecoder is not null)
            {
                string rawAscii = Encoding.ASCII.GetString(raw.Data);
                foreach (System.Text.RegularExpressions.Match m in
                    System.Text.RegularExpressions.Regex.Matches(rawAscii, @"vfx/[a-zA-Z0-9_/.-]+\.atex"))
                {
                    string texPath = m.Value;
                    string fname = Path.GetFileName(texPath).ToLowerInvariant();
                    if (fname.Contains("dist") || fname.Contains("dst_") || fname.Contains("nrm") || fname.Contains("bump"))
                        continue;
                    if (seenAtex.Add(texPath) && data.FileExists(texPath))
                        atexPaths.Add(texPath);
                }
            }
        }

        Vector3 primary = new(1.0f, 0.85f, 0.45f);
        Vector3 secondary = new(0.85f, 0.55f, 0.25f);
        Vector3 accent = new(1.0f, 0.96f, 0.88f);
        if (allColors.Count > 0)
        {
            var ranked = allColors
                .Select(c =>
                {
                    float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
                    float min = MathF.Min(c.X, MathF.Min(c.Y, c.Z));
                    return (Color: c, Max: max, Score: (max - min) * 1.45f + max * 0.55f);
                })
                .Where(x => x.Max > 0.20f)
                .OrderByDescending(x => x.Score)
                .ToList();

            if (ranked.Count > 0)
                primary = ClampGlow(ranked[0].Color);
            secondary = primary * 0.62f;
            foreach (var cand in ranked.Skip(1))
            {
                var cl = ClampGlow(cand.Color);
                if (Vector3.Distance(cl, primary) > 0.22f)
                {
                    secondary = cl;
                    break;
                }
            }
            foreach (var cand in ranked.Skip(2))
            {
                var cl = ClampGlow(cand.Color);
                if (Vector3.Distance(cl, primary) > 0.22f && Vector3.Distance(cl, secondary) > 0.22f)
                {
                    accent = cl;
                    break;
                }
            }
        }

        DecodedTexture? circleTex = null;
        DecodedTexture? streamTex = null;
        DecodedTexture? particleTex = null;
        DecodedTexture? flareTex = null;
        if (textureDecoder is not null)
        {
            string? circlePath = PickBestAtex(atexPaths, ["aura637", "aura607", "aura", "cybar", "moyo", "ice", "ring"])
                ?? (data.FileExists("vfx/common/texture/aura607_c.atex") ? "vfx/common/texture/aura607_c.atex" : null);
            string? streamPath = PickBestAtex(atexPaths, ["fire", "fir_", "ice", "aura", "uv_", "flash", "glow"])
                ?? (data.FileExists("vfx/common/texture/aura002am.atex") ? "vfx/common/texture/aura002am.atex" : null);
            string? particlePath = PickBestAtex(atexPaths, ["glow001", "glow", "flash", "hinoko", "star", "ice", "fire"])
                ?? (data.FileExists("vfx/common/texture/glow601_c.atex") ? "vfx/common/texture/glow601_c.atex" : null);
            string? flarePath = PickBestAtex(atexPaths, ["flash000", "ligt040", "ligt621", "flash", "ligt", "glow001"]);

            if (circlePath is not null) circleTex = textureDecoder.Decode(circlePath);
            if (streamPath is not null) streamTex = textureDecoder.Decode(streamPath);
            if (particlePath is not null) particleTex = textureDecoder.Decode(particlePath);
            if (flarePath is not null) flareTex = textureDecoder.Decode(flarePath);
        }

        float intensity = Math.Clamp(1.1f + MathF.Min(validPaths.Count, 4) * 0.1f, 1.1f, 1.5f);
        return new SkillVfxInfo(
            SkillVfxStyle.EmoteVfx,
            primary,
            secondary,
            accent,
            intensity,
            validPaths.ToArray(),
            circleTex,
            streamTex,
            particleTex,
            models.Count > 0 ? models : null,
            bindPoints.Count > 0 ? bindPoints : null,
            flareTex);
    }

    /// <summary>
    /// Decodes embedded 3D VFX meshes from AVFX Modl chunks (36-byte half-float VDrw vertices + uint16 VIdx triangles).
    /// </summary>
    private static void ExtractAvfxModels(
        byte[] data,
        int start,
        int end,
        List<AvfxDecodedMesh> output,
        int maxModels,
        int depth)
    {
        if (depth > 4 || output.Count >= maxModels)
            return;

        int pos = start;
        while (pos + 8 <= end && output.Count < maxModels)
        {
            char[] tc = [(char)data[pos + 3], (char)data[pos + 2], (char)data[pos + 1], (char)data[pos]];
            string tag = new string(tc).Trim('\0');
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || pos + 8 + size > end)
                break;

            int bodyStart = pos + 8;
            int bodyEnd = bodyStart + size;

            if (tag == "Modl")
            {
                var mesh = TryDecodeModlChunk(data, bodyStart, bodyEnd);
                if (mesh is not null)
                    output.Add(mesh);
            }
            else if (tag == "AVFX")
            {
                ExtractAvfxModels(data, bodyStart, bodyEnd, output, maxModels, depth + 1);
            }

            pos += 8 + ((size + 3) & ~3);
        }
    }

    private static AvfxDecodedMesh? TryDecodeModlChunk(byte[] data, int start, int end)
    {
        int vdrwStart = -1, vdrwSize = 0;
        int vidxStart = -1, vidxSize = 0;

        int pos = start;
        while (pos + 8 <= end)
        {
            char[] tc = [(char)data[pos + 3], (char)data[pos + 2], (char)data[pos + 1], (char)data[pos]];
            string tag = new string(tc).Trim('\0');
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || pos + 8 + size > end)
                break;

            if (tag == "VDrw") { vdrwStart = pos + 8; vdrwSize = size; }
            else if (tag == "VIdx") { vidxStart = pos + 8; vidxSize = size; }

            pos += 8 + ((size + 3) & ~3);
        }

        if (vdrwStart < 0 || vidxStart < 0 || vdrwSize < 36 || vdrwSize % 36 != 0 || vidxSize < 6 || vidxSize % 6 != 0)
            return null;

        int vCount = vdrwSize / 36;
        int iCount = vidxSize / 2;
        if (vCount < 3 || vCount > 8192 || iCount < 3 || iCount > 32768)
            return null;

        var positions = new Vector3[vCount];
        var normals = new Vector3[vCount];
        var uvs = new Vector2[vCount];

        for (int i = 0; i < vCount; i++)
        {
            int vo = vdrwStart + i * 36;
            float px = (float)BitConverter.ToHalf(data, vo + 0);
            float py = (float)BitConverter.ToHalf(data, vo + 2);
            float pz = (float)BitConverter.ToHalf(data, vo + 4);
            if (!float.IsFinite(px) || !float.IsFinite(py) || !float.IsFinite(pz))
                return null;
            positions[i] = new Vector3(px, py, pz);

            float nx = (float)BitConverter.ToHalf(data, vo + 8);
            float ny = (float)BitConverter.ToHalf(data, vo + 10);
            float nz = (float)BitConverter.ToHalf(data, vo + 12);
            var n = new Vector3(nx, ny, nz);
            normals[i] = n.LengthSquared() > 0.0001f ? Vector3.Normalize(n) : Vector3.UnitY;

            float u = (float)BitConverter.ToHalf(data, vo + 28);
            float v = (float)BitConverter.ToHalf(data, vo + 30);
            uvs[i] = new Vector2(float.IsFinite(u) ? u : 0f, float.IsFinite(v) ? v : 0f);
        }

        var indices = new int[iCount];
        for (int i = 0; i < iCount; i++)
        {
            int idxVal = BitConverter.ToUInt16(data, vidxStart + i * 2);
            if (idxVal >= vCount)
                return null;
            indices[i] = idxVal;
        }

        return new AvfxDecodedMesh(positions, normals, uvs, indices);
    }

    /// <summary>
    /// Extracts bone-bound luminous VFX focal points from AVFX Bind -> PrpS -> BPID chunks
    /// (e.g. Divine Arm BPID=32 right hand, Divine Disk BPID=10/28/30, Divine Tiara BPID=25 crown/forehead!).
    /// </summary>
    private static void ExtractAvfxBindPoints(
        byte[] data,
        int start,
        int end,
        List<AvfxBindPoint> output,
        HashSet<int> seenIds,
        int depth)
    {
        if (depth > 4)
            return;

        int pos = start;
        while (pos + 8 <= end)
        {
            char[] tc = [(char)data[pos + 3], (char)data[pos + 2], (char)data[pos + 1], (char)data[pos]];
            string tag = new string(tc).Trim('\0');
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || pos + 8 + size > end)
                break;

            int bodyStart = pos + 8;
            int bodyEnd = bodyStart + size;

            if (tag == "Bind")
            {
                ExtractBindPointFromBindChunk(data, bodyStart, bodyEnd, output, seenIds);
            }
            else if (tag == "AVFX")
            {
                ExtractAvfxBindPoints(data, bodyStart, bodyEnd, output, seenIds, depth + 1);
            }

            pos += 8 + ((size + 3) & ~3);
        }
    }

    private static void ExtractBindPointFromBindChunk(
        byte[] data,
        int start,
        int end,
        List<AvfxBindPoint> output,
        HashSet<int> seenIds)
    {
        int pos = start;
        while (pos + 8 <= end)
        {
            char[] tc = [(char)data[pos + 3], (char)data[pos + 2], (char)data[pos + 1], (char)data[pos]];
            string tag = new string(tc).Trim('\0');
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || pos + 8 + size > end)
                break;

            int bs = pos + 8;
            if (tag == "PrpS")
            {
                int bpId = -1;
                int bptp = 0;
                int ip = bs;
                int ie = bs + size;
                while (ip + 8 <= ie)
                {
                    char[] itc = [(char)data[ip + 3], (char)data[ip + 2], (char)data[ip + 1], (char)data[ip]];
                    string itag = new string(itc).Trim('\0');
                    int isz = BitConverter.ToInt32(data, ip + 4);
                    if (isz < 0 || ip + 8 + isz > ie) break;
                    if (itag == "BPID" && isz == 4) bpId = BitConverter.ToInt32(data, ip + 8);
                    else if (itag == "BPTP" && isz == 4) bptp = BitConverter.ToInt32(data, ip + 8);
                    ip += 8 + ((isz + 3) & ~3);
                }

                if (bptp == 3 && bpId > 0 && seenIds.Add(bpId))
                {
                    var mapped = MapBindPointId(bpId);
                    if (mapped is not null)
                        output.Add(mapped);
                }
            }

            pos += 8 + ((size + 3) & ~3);
        }
    }

    private static AvfxBindPoint? MapBindPointId(int bpId) => bpId switch
    {
        // Official FFXIV AVFX BindPoint IDs on humanoid skeletons:
        10 => new AvfxBindPoint(10, "j_sebo_c", new Vector3(0f, 0.26f, -0.20f), 0.72f), // Halo / Disk behind shoulders
        25 => new AvfxBindPoint(25, "j_kao",    new Vector3(0f, 0.20f,  0.07f), 0.56f), // Crown / Forehead (Divine Tiara)
        28 => new AvfxBindPoint(28, "j_te_l",   new Vector3(0.06f, 0.02f, 0f),  0.44f), // Left Hand
        30 => new AvfxBindPoint(30, "j_sebo_c", new Vector3(0f, 0.10f,  0.08f), 0.52f), // Upper Chest / Core
        32 => new AvfxBindPoint(32, "j_te_r",   new Vector3(0.06f, 0.02f, 0f),  0.54f), // Right Hand / Arm (Divine Arm)
        _ => null
    };

    private static string? PickBestAtex(List<string> candidates, string[] keywords)
    {
        foreach (string kw in keywords)
        {
            foreach (string path in candidates)
            {
                string fn = Path.GetFileName(path);
                if (fn.Contains(kw, StringComparison.OrdinalIgnoreCase))
                    return path;
            }
        }
        return candidates.Count > 0 ? candidates[0] : null;
    }

    private static SkillVfxStyle ClassifySkillVfxStyle(string key)
    {
        if (key.Contains("limitbreak/", StringComparison.OrdinalIgnoreCase))
            return SkillVfxStyle.LimitBreak;
        if (key.Contains("magic/", StringComparison.OrdinalIgnoreCase))
            return SkillVfxStyle.MagicCast;
        if (key.Contains("ws/", StringComparison.OrdinalIgnoreCase))
            return SkillVfxStyle.Slash;
        return SkillVfxStyle.AbilityBurst;
    }

    private static Vector3 DefaultJobColor(string? job) => (job ?? "").ToUpperInvariant() switch
    {
        "PLD" or "GLA" or "WHM" or "CNJ" => new Vector3(1.0f, 0.90f, 0.45f),
        "WAR" or "MRD" or "BLM" or "THM" => new Vector3(1.0f, 0.35f, 0.12f),
        "DRK" or "RPR" => new Vector3(0.75f, 0.15f, 0.95f),
        "DRG" or "LNC" or "GNB" => new Vector3(0.35f, 0.65f, 1.0f),
        "SMN" or "ACN" or "SCH" or "SGE" => new Vector3(0.25f, 0.95f, 0.65f),
        "SAM" or "DNC" or "RDM" => new Vector3(1.0f, 0.30f, 0.55f),
        "AST" or "PCT" => new Vector3(0.70f, 0.55f, 1.0f),
        _ => new Vector3(0.45f, 0.82f, 1.0f)
    };

    private static void WalkChunks(byte[] data, int start, int end, List<Vector3> colors, int depth)
    {
        if (depth > 8) return;
        int pos = start;
        while (pos + 8 <= end)
        {
            // FFXIV AVFX chunk tags are 4 ASCII bytes in reversed (little-endian) order
            char[] tc = [(char)data[pos + 3], (char)data[pos + 2], (char)data[pos + 1], (char)data[pos]];
            string tag = new string(tc).Trim('\0');
            int size = BitConverter.ToInt32(data, pos + 4);
            if (size < 0 || pos + 8 + size > end)
                break;

            int bodyStart = pos + 8;

            if (tag == "Keys" && size >= 16 && size % 16 == 0)
            {
                // CurveColor RGB keyframe: ushort time + ushort type + float r + float g + float b (16 bytes)
                for (int k = 0; k < size; k += 16)
                {
                    float r = BitConverter.ToSingle(data, bodyStart + k + 4);
                    float g = BitConverter.ToSingle(data, bodyStart + k + 8);
                    float b = BitConverter.ToSingle(data, bodyStart + k + 12);
                    if (float.IsFinite(r) && float.IsFinite(g) && float.IsFinite(b) &&
                        r >= 0f && r <= 2.5f && g >= 0f && g <= 2.5f && b >= 0f && b <= 2.5f &&
                        (r + g + b) > 0.25f)
                    {
                        colors.Add(new Vector3(r, g, b));
                    }
                }
            }
            else if (tag is "AVFX" or "Ptcl" or "Data" or "Col" or "RGB" or "ColB" or "ColE" or "Emit" or "Modl" or "Bind" or "Efct" or "TmLn")
            {
                WalkChunks(data, bodyStart, bodyStart + size, colors, depth + 1);
            }

            int padded = (size + 3) & ~3;
            pos = bodyStart + padded;
        }
    }

    private static Vector3 ClampGlow(Vector3 c)
    {
        float max = MathF.Max(c.X, MathF.Max(c.Y, c.Z));
        if (max > 1.0f)
            c /= max;
        return new Vector3(Math.Clamp(c.X, 0f, 1f), Math.Clamp(c.Y, 0f, 1f), Math.Clamp(c.Z, 0f, 1f));
    }
}
