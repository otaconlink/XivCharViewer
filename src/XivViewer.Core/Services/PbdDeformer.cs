using System.Numerics;
using System.Text;
using Lumina.Data;

namespace XivViewer.Core.Services;

/// <summary>
/// Parses FFXIV's chara/xls/boneDeformer/human.pbd (Pre-Bone Deformer) in read-only mode.
/// Transforms shared body/hair/equipment meshes (e.g. Midlander c0201) onto any target race's
/// exact proportions and head/neck alignment (Elezen, Miqo'te, Au Ra, Viera, Roegadyn, etc.).
/// </summary>
public sealed class PbdDeformer
{
    private sealed class PbdNode
    {
        public ushort RaceCode { get; init; }
        public ushort DeformerIndex { get; init; }
        public short ParentDeformerIndex { get; set; } = -1;
        public Dictionary<string, Matrix4x4> BoneMatrices { get; } = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<int, PbdNode> _byRace = new();
    private readonly Dictionary<int, PbdNode> _byDeformerIndex = new();

    public PbdDeformer(GameDataService data)
    {
        var raw = data.GetFile<FileResource>("chara/xls/boneDeformer/human.pbd");
        if (raw is null || raw.Data.Length < 4)
            return;

        Parse(raw.Data);
    }

    private void Parse(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

        uint count = br.ReadUInt32();
        var entries = new (ushort RaceCode, ushort DeformerIndex, uint Offset, float Scale)[count];
        for (int i = 0; i < count; i++)
        {
            entries[i] = (br.ReadUInt16(), br.ReadUInt16(), br.ReadUInt32(), br.ReadSingle());
        }

        // Tree array is indexed by DeformerIndex (8 bytes per node: parent, firstChild, nextSibling, pad)
        var parents = new short[count];
        for (int i = 0; i < count; i++)
        {
            parents[i] = br.ReadInt16();
            _ = br.ReadInt16(); // firstChild
            _ = br.ReadInt16(); // nextSibling
            _ = br.ReadInt16(); // padding
        }

        for (int i = 0; i < count; i++)
        {
            var e = entries[i];
            var node = new PbdNode
            {
                RaceCode = e.RaceCode,
                DeformerIndex = e.DeformerIndex,
                ParentDeformerIndex = e.DeformerIndex < count ? parents[e.DeformerIndex] : (short)-1
            };

            if (e.Offset > 0 && e.Offset + 4 < bytes.Length)
            {
                ReadDeformerMatrices(bytes, ms, br, e.Offset, node.BoneMatrices);
            }

            _byRace[e.RaceCode] = node;
            _byDeformerIndex[e.DeformerIndex] = node;
        }
    }

    private static void ReadDeformerMatrices(
        byte[] bytes,
        MemoryStream ms,
        BinaryReader br,
        uint baseOffset,
        Dictionary<string, Matrix4x4> output)
    {
        ms.Position = baseOffset;
        int boneCount = br.ReadInt32();
        if (boneCount <= 0 || boneCount > 1024)
            return;

        var nameOffsets = new ushort[boneCount];
        for (int b = 0; b < boneCount; b++)
            nameOffsets[b] = br.ReadUInt16();

        // 4-byte alignment padding after ushort array if boneCount is odd
        if ((boneCount & 1) != 0)
            ms.Position += 2;

        long matBase = ms.Position;
        if (matBase + boneCount * 48L > bytes.Length)
            return;

        for (int b = 0; b < boneCount; b++)
        {
            int strPos = (int)baseOffset + nameOffsets[b];
            if (strPos < 0 || strPos >= bytes.Length)
                continue;

            int end = strPos;
            while (end < bytes.Length && bytes[end] != 0)
                end++;

            string boneName = Encoding.UTF8.GetString(bytes, strPos, end - strPos);

            // PBD stores row-major 3x4 affine matrices (translation in column 3: m[3], m[7], m[11]).
            // Store transposed in System.Numerics.Matrix4x4 (row-vector convention: v * M has translation in M41, M42, M43).
            ms.Position = matBase + b * 48L;
            float r00 = br.ReadSingle(), r01 = br.ReadSingle(), r02 = br.ReadSingle(), r03 = br.ReadSingle();
            float r10 = br.ReadSingle(), r11 = br.ReadSingle(), r12 = br.ReadSingle(), r13 = br.ReadSingle();
            float r20 = br.ReadSingle(), r21 = br.ReadSingle(), r22 = br.ReadSingle(), r23 = br.ReadSingle();

            var mat = new Matrix4x4(
                r00, r10, r20, 0f,
                r01, r11, r21, 0f,
                r02, r12, r22, 0f,
                r03, r13, r23, 1f
            );

            output[boneName] = mat;
        }
    }

    /// <summary>
    /// Computes the combined affine Matrix4x4 (row-vector convention: Vector3.Transform(v, M))
    /// that transforms a vertex weighted to <paramref name="boneName"/> from <paramref name="sourceRace"/>
    /// into <paramref name="targetRace"/> space.
    /// </summary>
    public Matrix4x4 GetBoneTransform(int sourceRace, int targetRace, string boneName)
    {
        if (sourceRace == targetRace)
            return Matrix4x4.Identity;

        if (!_byRace.TryGetValue(sourceRace, out var srcNode) ||
            !_byRace.TryGetValue(targetRace, out var dstNode))
            return Matrix4x4.Identity;

        // Build paths to root (c0101)
        var srcChain = GetAncestors(srcNode); // [src, parent, ..., root]
        var dstChain = GetAncestors(dstNode); // [dst, parent, ..., root]

        // Find lowest common ancestor
        int lcaSrcIdx = srcChain.Count - 1;
        int lcaDstIdx = dstChain.Count - 1;
        while (lcaSrcIdx > 0 && lcaDstIdx > 0 &&
               srcChain[lcaSrcIdx - 1].DeformerIndex == dstChain[lcaDstIdx - 1].DeformerIndex)
        {
            lcaSrcIdx--;
            lcaDstIdx--;
        }

        // Note: In FFXIV human.pbd, each node's matrix transforms FROM parent -> child (Wait: let's verify direction!).
        // Walk UP from source -> LCA using inverse, then DOWN from LCA -> target using forward matrix.
        Matrix4x4 result = Matrix4x4.Identity;

        // Up from src to LCA (excluding LCA itself)
        for (int i = 0; i < lcaSrcIdx; i++)
        {
            if (srcChain[i].BoneMatrices.TryGetValue(boneName, out var m) &&
                Matrix4x4.Invert(m, out var inv))
            {
                result *= inv;
            }
        }

        // Down from LCA to dst (excluding LCA itself)
        for (int i = lcaDstIdx - 1; i >= 0; i--)
        {
            if (dstChain[i].BoneMatrices.TryGetValue(boneName, out var m))
            {
                result *= m;
            }
        }

        return result;
    }

    /// <summary>
    /// Applies weighted PBD bone deformation to a decoded mesh in-place.
    /// </summary>
    public void DeformMesh(Models.DecodedMesh mesh, int sourceRace, int targetRace)
    {
        if (sourceRace == targetRace ||
            mesh.BoneNames.Length == 0 ||
            mesh.BoneIndices.Length != mesh.Positions.Length ||
            mesh.BoneWeights.Length != mesh.Positions.Length)
            return;

        // Precompute transform matrix for every bone used by this mesh
        var boneMats = new Matrix4x4[mesh.BoneNames.Length];
        bool anyNonIdentity = false;
        for (int b = 0; b < mesh.BoneNames.Length; b++)
        {
            string bName = mesh.BoneNames[b];
            var m = GetBoneTransform(sourceRace, targetRace, bName);
            if (m == Matrix4x4.Identity)
            {
                string? fallbackBone = ResolveExtraBoneParent(bName);
                if (fallbackBone is not null)
                    m = GetBoneTransform(sourceRace, targetRace, fallbackBone);
            }
            boneMats[b] = m;
            if (m != Matrix4x4.Identity)
                anyNonIdentity = true;
        }

        if (!anyNonIdentity)
            return;

        for (int v = 0; v < mesh.Positions.Length; v++)
        {
            var bi = mesh.BoneIndices[v];
            var bw = mesh.BoneWeights[v];
            float totalW = bw.X + bw.Y + bw.Z + bw.W;
            if (totalW <= 0.0001f)
                continue;

            var pos = mesh.Positions[v];
            var nrm = mesh.Normals[v];
            var outPos = Vector3.Zero;
            var outNrm = Vector3.Zero;

            Accumulate(bi.B0, bw.X / totalW, boneMats, pos, nrm, ref outPos, ref outNrm);
            Accumulate(bi.B1, bw.Y / totalW, boneMats, pos, nrm, ref outPos, ref outNrm);
            Accumulate(bi.B2, bw.Z / totalW, boneMats, pos, nrm, ref outPos, ref outNrm);
            Accumulate(bi.B3, bw.W / totalW, boneMats, pos, nrm, ref outPos, ref outNrm);

            mesh.Positions[v] = outPos;
            mesh.Normals[v] = outNrm.LengthSquared() > 0.0001f ? Vector3.Normalize(outNrm) : Vector3.UnitY;
        }
    }

    private static void Accumulate(
        int boneIdx,
        float weight,
        Matrix4x4[] boneMats,
        Vector3 pos,
        Vector3 nrm,
        ref Vector3 outPos,
        ref Vector3 outNrm)
    {
        if (weight <= 0.0001f)
            return;

        Matrix4x4 m = (boneIdx >= 0 && boneIdx < boneMats.Length) ? boneMats[boneIdx] : Matrix4x4.Identity;
        outPos += Vector3.Transform(pos, m) * weight;
        outNrm += Vector3.TransformNormal(nrm, m) * weight;
    }

    public static string? ResolveExtraBoneParent(string boneName)
    {
        if (string.IsNullOrEmpty(boneName))
            return null;

        bool isLeft = boneName.EndsWith("_l", StringComparison.OrdinalIgnoreCase) ||
                      boneName.Contains("_l_", StringComparison.OrdinalIgnoreCase);
        bool isRight = boneName.EndsWith("_r", StringComparison.OrdinalIgnoreCase) ||
                       boneName.Contains("_r_", StringComparison.OrdinalIgnoreCase);

        if (boneName.StartsWith("j_ex_met", StringComparison.Ordinal) ||
            boneName.StartsWith("n_met", StringComparison.Ordinal) ||
            boneName.StartsWith("n_ear", StringComparison.Ordinal) ||
            boneName.StartsWith("j_f_", StringComparison.Ordinal) ||
            boneName.StartsWith("j_ex_h", StringComparison.Ordinal) ||
            boneName.Contains("kami", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("mimi", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("kao", StringComparison.OrdinalIgnoreCase))
            return "j_kao";

        if (boneName.Contains("kubi", StringComparison.OrdinalIgnoreCase))
            return "j_kubi";

        // Community custom skeleton bones (IVCS / YaS / YaB / Bibo+ / TBSE): map to exact vanilla anatomical parent
        if (boneName.Contains("mune", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("chichi", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_mune_l";
            if (isRight) return "j_mune_r";
            return "j_sebo_c";
        }

        if (boneName.Contains("daitai", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("momo", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("thigh", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_asi_a_l";
            if (isRight) return "j_asi_a_r";
            return "j_kosi";
        }

        if (boneName.Contains("hiza", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("sune", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("calf", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_asi_b_l";
            if (isRight) return "j_asi_b_r";
            return "j_kosi";
        }

        if (boneName.Contains("shiri", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("kokan", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("pelvis", StringComparison.OrdinalIgnoreCase) ||
            boneName.StartsWith("j_ex_dwn", StringComparison.Ordinal) ||
            boneName.Contains("sippo", StringComparison.OrdinalIgnoreCase) ||
            boneName.StartsWith("j_sk_", StringComparison.Ordinal))
            return "j_kosi";

        if (boneName.Contains("sako", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("kata", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_sako_l";
            if (isRight) return "j_sako_r";
            return "j_sebo_c";
        }

        if (boneName.StartsWith("j_ex_top", StringComparison.Ordinal))
        {
            if (boneName.Contains("sako_l", StringComparison.OrdinalIgnoreCase)) return "j_sako_l";
            if (boneName.Contains("sako_r", StringComparison.OrdinalIgnoreCase)) return "j_sako_r";
            return "j_sebo_c";
        }

        if (boneName.StartsWith("j_ex_glv", StringComparison.Ordinal) ||
            boneName.Contains("yubi", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("te_", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_te_l";
            if (isRight) return "j_te_r";
            return "j_sebo_c";
        }

        if (boneName.StartsWith("j_ex_sho", StringComparison.Ordinal) ||
            boneName.Contains("ashikubi", StringComparison.OrdinalIgnoreCase) ||
            boneName.Contains("asi_c", StringComparison.OrdinalIgnoreCase))
        {
            if (isLeft) return "j_asi_c_l";
            if (isRight) return "j_asi_c_r";
            return "j_kosi";
        }

        if (boneName.StartsWith("iv_", StringComparison.OrdinalIgnoreCase) ||
            boneName.StartsWith("ya_", StringComparison.OrdinalIgnoreCase))
        {
            if (boneName.Contains("hara", StringComparison.OrdinalIgnoreCase) ||
                boneName.Contains("kosi", StringComparison.OrdinalIgnoreCase))
                return "j_kosi";
            if (boneName.Contains("sebo", StringComparison.OrdinalIgnoreCase))
                return "j_sebo_c";
        }

        return null;
    }

    private List<PbdNode> GetAncestors(PbdNode start)
    {
        var list = new List<PbdNode>(8);
        var curr = start;
        int guard = 0;
        while (curr is not null && guard++ < 32)
        {
            list.Add(curr);
            if (curr.ParentDeformerIndex < 0 || !_byDeformerIndex.TryGetValue(curr.ParentDeformerIndex, out curr))
                break;
        }
        return list;
    }
}
