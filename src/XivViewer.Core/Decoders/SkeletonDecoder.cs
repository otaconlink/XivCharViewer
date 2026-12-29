using System.Numerics;
using Lumina.Data;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Loads FFXIV .sklb base body and facial skeletons via our pure-C# HavokTagfileReader (Read-Only),
/// merging racial facial rigs (j_f_*) cleanly onto j_kao for full facial expression animation.
/// </summary>
public sealed class SkeletonDecoder
{
    private readonly GameDataService _data;
    private readonly Dictionary<int, XivSkeleton?> _baseCache = new();
    private readonly Dictionary<(int Race, int Face), XivSkeleton?> _faceCache = new();
    private readonly Dictionary<(int Race, int Face), XivSkeleton?> _combinedCache = new();
    private readonly Dictionary<string, XivSkeleton?> _extraCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(ushort WeaponId, ushort BodyId), XivSkeleton?> _weaponCache = new();

    public SkeletonDecoder(GameDataService data)
    {
        _data = data;
    }

    public void ClearCaches()
    {
        _baseCache.Clear();
        _faceCache.Clear();
        _combinedCache.Clear();
        _extraCache.Clear();
        _weaponCache.Clear();
    }

    public XivSkeleton? GetBaseSkeleton(int raceCode)
    {
        if (_baseCache.TryGetValue(raceCode, out var cached))
            return cached;

        var skel = LoadSkeletonFile($"chara/human/c{raceCode:D4}/skeleton/base/b0001/skl_c{raceCode:D4}b0001.sklb", raceCode, 0);
        if (skel is null && raceCode != 101)
        {
            int fb = raceCode % 200 == 1 ? 101 : 201;
            skel = LoadSkeletonFile($"chara/human/c{fb:D4}/skeleton/base/b0001/skl_c{fb:D4}b0001.sklb", fb, 0);
        }

        _baseCache[raceCode] = skel;
        return skel;
    }

    /// <summary>
    /// Resolves and loads the racial facial skeleton (skl_cXXXXfYYYY.sklb) containing ~80 j_f_* bones.
    /// </summary>
    public XivSkeleton? GetFaceSkeleton(int raceCode, int requestedFaceId)
    {
        var key = (raceCode, requestedFaceId);
        if (_faceCache.TryGetValue(key, out var cached))
            return cached;

        XivSkeleton? skel = TryLoadFaceSkeletonForRace(raceCode, requestedFaceId);
        if (skel is null)
        {
            int fallbackRace = raceCode % 200 == 1 ? 101 : 201;
            if (fallbackRace != raceCode)
                skel = TryLoadFaceSkeletonForRace(fallbackRace, requestedFaceId);
        }

        _faceCache[key] = skel;
        return skel;
    }

    /// <summary>
    /// Returns a merged skeleton combining the 106-bone base body skeleton, the ~80-bone racial facial skeleton,
    /// and optionally an equipped headgear's extra skeleton (skl_cYYYYmXXXX.sklb with j_ex_met_va/vb/vc hinge pivots)
    /// attached directly under j_kao.
    /// </summary>
    public XivSkeleton? GetCombinedSkeleton(int raceCode, int requestedFaceId, string? extraHeadSkeletonPath = null)
    {
        var baseCombined = GetBaseAndFaceSkeleton(raceCode, requestedFaceId);
        if (baseCombined is null || string.IsNullOrEmpty(extraHeadSkeletonPath))
            return baseCombined;

        var extraSkel = GetExtraSkeleton(extraHeadSkeletonPath, raceCode);
        if (extraSkel is null || extraSkel.Bones.Count == 0)
            return baseCombined;

        var mergedBones = new List<XivBone>(baseCombined.Bones.Count + extraSkel.Bones.Count);
        var merged = new XivSkeleton
        {
            RaceCode = baseCombined.RaceCode,
            FaceSkeletonId = baseCombined.FaceSkeletonId,
            Bones = mergedBones
        };

        foreach (var b in baseCombined.Bones)
        {
            mergedBones.Add(b);
            merged.BoneIndexByName[b.Name] = b.Index;
        }

        int fallbackHeadIdx = Math.Max(0, merged.FindBone("j_kao"));
        var extraToMerged = new int[extraSkel.Bones.Count];
        for (int i = 0; i < extraSkel.Bones.Count; i++)
        {
            var eb = extraSkel.Bones[i];
            int existing = merged.FindBone(eb.Name);
            if (existing >= 0)
            {
                extraToMerged[i] = existing;
                continue;
            }

            int parentIdx = eb.ParentIndex >= 0 && eb.ParentIndex < i
                ? extraToMerged[eb.ParentIndex]
                : fallbackHeadIdx;

            int newIdx = mergedBones.Count;
            mergedBones.Add(new XivBone(newIdx, eb.Name, parentIdx, eb.LocalPos, eb.LocalRot, eb.LocalScale));
            merged.BoneIndexByName[eb.Name] = newIdx;
            extraToMerged[i] = newIdx;
        }

        return merged;
    }

    public XivSkeleton? GetExtraSkeleton(string sklbPath, int raceCode)
    {
        if (_extraCache.TryGetValue(sklbPath, out var cached))
            return cached;

        var skel = _data.FileExists(sklbPath) ? LoadSkeletonFile(sklbPath, raceCode, 0) : null;
        _extraCache[sklbPath] = skel;
        return skel;
    }

    /// <summary>
    /// Loads a weapon's dedicated .sklb skeleton (e.g. Arcanist Grimoire n_page_l/n_page_r,
    /// Bow j_body_d/j_body_u/n_gen, Astrologian n_card/n_ring, Reaper Scythe n_blade, Pictomancer j_brush).
    /// </summary>
    public XivSkeleton? GetWeaponSkeleton(ushort weaponId, ushort bodyId)
    {
        if (weaponId == 0)
            return null;

        var key = (weaponId, bodyId);
        if (_weaponCache.TryGetValue(key, out var cached))
            return cached;

        XivSkeleton? skel = null;
        if (bodyId > 0)
        {
            string bodyPath = $"chara/weapon/w{weaponId:D4}/skeleton/base/b{bodyId:D4}/skl_w{weaponId:D4}b{bodyId:D4}.sklb";
            if (_data.FileExists(bodyPath))
                skel = LoadSkeletonFile(bodyPath, weaponId, 0);
        }

        if (skel is null)
        {
            string basePath = $"chara/weapon/w{weaponId:D4}/skeleton/base/b0001/skl_w{weaponId:D4}b0001.sklb";
            if (_data.FileExists(basePath))
                skel = LoadSkeletonFile(basePath, weaponId, 0);
        }

        _weaponCache[key] = skel;
        return skel;
    }

    private XivSkeleton? GetBaseAndFaceSkeleton(int raceCode, int requestedFaceId)
    {
        var key = (raceCode, requestedFaceId);
        if (_combinedCache.TryGetValue(key, out var cached))
            return cached;

        var baseSkel = GetBaseSkeleton(raceCode);
        if (baseSkel is null)
        {
            _combinedCache[key] = null;
            return null;
        }

        var faceSkel = GetFaceSkeleton(raceCode, requestedFaceId);
        if (faceSkel is null || faceSkel.Bones.Count == 0)
        {
            _combinedCache[key] = baseSkel;
            return baseSkel;
        }

        var mergedBones = new List<XivBone>(baseSkel.Bones.Count + faceSkel.Bones.Count);
        var merged = new XivSkeleton
        {
            RaceCode = baseSkel.RaceCode,
            FaceSkeletonId = faceSkel.FaceSkeletonId,
            Bones = mergedBones
        };

        // 1. Copy all base body bones verbatim (preserving exact indices 0..N-1)
        foreach (var b in baseSkel.Bones)
        {
            mergedBones.Add(b);
            merged.BoneIndexByName[b.Name] = b.Index;
        }

        // 2. Attach facial skeleton bones under j_kao (or matching existing bone name)
        int fallbackHeadIdx = Math.Max(0, merged.FindBone("j_kao"));
        var faceToMerged = new int[faceSkel.Bones.Count];

        for (int i = 0; i < faceSkel.Bones.Count; i++)
        {
            var fb = faceSkel.Bones[i];
            int existing = merged.FindBone(fb.Name);
            if (existing >= 0)
            {
                faceToMerged[i] = existing;
                continue;
            }

            int parentIdx = fb.ParentIndex >= 0 && fb.ParentIndex < i
                ? faceToMerged[fb.ParentIndex]
                : fallbackHeadIdx;

            int newIdx = mergedBones.Count;
            mergedBones.Add(new XivBone(newIdx, fb.Name, parentIdx, fb.LocalPos, fb.LocalRot, fb.LocalScale));
            merged.BoneIndexByName[fb.Name] = newIdx;
            faceToMerged[i] = newIdx;
        }

        _combinedCache[key] = merged;
        return merged;
    }

    private XivSkeleton? TryLoadFaceSkeletonForRace(int raceCode, int requestedFaceId)
    {
        var candidates = new List<int>(16);
        if (requestedFaceId > 0) candidates.Add(requestedFaceId);
        if (requestedFaceId > 100) candidates.Add(requestedFaceId - 100);
        // Most races share f0002 as the canonical base facial skeleton
        candidates.Add(2);
        for (int f = 1; f <= 10; f++)
            candidates.Add(f);

        var tried = new HashSet<int>();
        foreach (int fId in candidates)
        {
            if (!tried.Add(fId)) continue;
            string path = $"chara/human/c{raceCode:D4}/skeleton/face/f{fId:D4}/skl_c{raceCode:D4}f{fId:D4}.sklb";
            if (!_data.FileExists(path)) continue;

            var skel = LoadSkeletonFile(path, raceCode, fId);
            if (skel is not null && skel.Bones.Count > 0 &&
                (skel.FindBone("j_f_ago") >= 0 || skel.FindBone("j_f_face") >= 0))
                return skel;
        }

        return null;
    }

    private XivSkeleton? LoadSkeletonFile(string path, int raceCode, int faceSkeletonId)
    {
        var raw = _data.GetFile<FileResource>(path);
        var skel = TryParseSkeletonBytes(raw?.Data, raceCode, faceSkeletonId);
        if (skel is not null)
            return skel;

        // Safe fallback to vanilla SqPack skeleton if a modded .sklb uses an unsupported custom Havok extension
        var vanilla = _data.GetVanillaFile<FileResource>(path);
        if (vanilla is not null && !ReferenceEquals(vanilla, raw))
            return TryParseSkeletonBytes(vanilla.Data, raceCode, faceSkeletonId);

        return null;
    }

    private static XivSkeleton? TryParseSkeletonBytes(byte[]? data, int raceCode, int faceSkeletonId)
    {
        if (data is null || data.Length < 16)
            return null;

        try
        {
            uint ver = BitConverter.ToUInt32(data, 4);
            // Both pre-7.0 ("1300" = 0x31333030) and Dawntrail ("1301" = 0x31333031) store 32-bit havokOff at offset 12
            int havokOff = (ver == 0x31333030 || ver == 0x31333031)
                ? BitConverter.ToInt32(data, 12)
                : BitConverter.ToUInt16(data, 10);

            if (havokOff <= 0 || havokOff + 8 >= data.Length)
                return null;

            var objects = new HavokTagfileReader(data, havokOff).ParseAll();

            var hkSkel = objects.FirstOrDefault(o => o.Class.Name == "hkaSkeleton");
            if (hkSkel is null)
                return null;

            var parents = hkSkel.Get<int[]>("parentIndices");
            var hkBones = hkSkel.Get<HavokTagfileReader.HkObject[]>("bones");
            var refPose = hkSkel.Get<float[][]>("referencePose");
            if (parents is null || hkBones is null || refPose is null)
                return null;

            int count = Math.Min(hkBones.Length, Math.Min(parents.Length, refPose.Length));
            var bones = new List<XivBone>(count);
            var skel = new XivSkeleton
            {
                RaceCode = raceCode,
                FaceSkeletonId = faceSkeletonId,
                Bones = bones
            };

            for (int i = 0; i < count; i++)
            {
                string name = hkBones[i].Get<string>("name") ?? $"bone_{i}";
                int parent = parents[i];
                var p = refPose[i];

                var pos = new Vector3(p[0], p[1], p[2]);
                var rot = new Quaternion(p[4], p[5], p[6], p[7]);
                if (rot.LengthSquared() > 0.0001f)
                    rot = Quaternion.Normalize(rot);
                else
                    rot = Quaternion.Identity;

                var scale = new Vector3(
                    MathF.Abs(p[8]) > 0.0001f ? p[8] : 1f,
                    MathF.Abs(p[9]) > 0.0001f ? p[9] : 1f,
                    MathF.Abs(p[10]) > 0.0001f ? p[10] : 1f);

                bones.Add(new XivBone(i, name, parent, pos, rot, scale));
                skel.BoneIndexByName[name] = i;
            }

            return skel;
        }
        catch
        {
            return null;
        }
    }
}
