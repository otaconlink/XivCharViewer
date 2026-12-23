using Godot;
using XivViewer.Core.Models;

namespace XivViewer.Godot.Rendering;

public static class MeshBuilder
{
    public static ArrayMesh CreateArrayMesh(DecodedMesh decoded, XivSkeleton? skeleton = null, string partSlot = "")
    {
        var arrayMesh = new ArrayMesh();
        int vCount = decoded.Positions.Length;
        if (vCount == 0 || decoded.Indices.Length == 0)
            return arrayMesh;

        var verts = new Vector3[vCount];
        var norms = new Vector3[vCount];
        var uvs = new Vector2[vCount];
        var uvs2 = new Vector2[vCount];
        bool hasUv2 = decoded.UV1.Length == vCount;

        for (int i = 0; i < vCount; i++)
        {
            var p = decoded.Positions[i];
            verts[i] = new Vector3(p.X, p.Y, p.Z);

            var n = decoded.Normals[i];
            norms[i] = new Vector3(n.X, n.Y, n.Z);

            var uv = decoded.UV0[i];
            uvs[i] = new Vector2(uv.X, uv.Y);

            var uv2 = hasUv2 ? decoded.UV1[i] : uv;
            uvs2[i] = new Vector2(uv2.X, uv2.Y);
        }

        // Godot 4 uses clockwise front-face winding; flip triangle winding (i0, i2, i1) from FFXIV CCW.
        var indices = new int[decoded.Indices.Length];
        for (int i = 0; i + 2 < decoded.Indices.Length; i += 3)
        {
            indices[i] = decoded.Indices[i];
            indices[i + 1] = decoded.Indices[i + 2];
            indices[i + 2] = decoded.Indices[i + 1];
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.TexUV2] = uvs2;
        arrays[(int)Mesh.ArrayType.Index] = indices;

        if (decoded.Colors.Length == vCount)
        {
            var colArr = new Color[vCount];
            for (int i = 0; i < vCount; i++)
            {
                var c = decoded.Colors[i];
                colArr[i] = new Color(c.X, c.Y, c.Z, c.W);
            }
            arrays[(int)Mesh.ArrayType.Color] = colArr;
        }

        // Bind skeleton bone indices & weights for real-time Skeleton3D skinning (Poses & Emotes)
        if (skeleton is not null && skeleton.Bones.Count > 0)
        {
            int fallbackHead = Math.Max(0, skeleton.FindBone("j_kao"));
            int fallbackPelvis = Math.Max(0, skeleton.FindBone("j_kosi"));
            int fallbackRoot = Math.Max(0, skeleton.FindBone("n_hara"));

            int defaultBone = partSlot is "Face" or "Hair" or "Ear"
                ? fallbackHead
                : partSlot == "Tail"
                    ? fallbackPelvis
                    : fallbackRoot;

            var localToSkel = new int[decoded.BoneNames.Length];
            for (int b = 0; b < decoded.BoneNames.Length; b++)
            {
                string bName = decoded.BoneNames[b];
                int skelIdx = skeleton.FindBone(bName);
                if (skelIdx < 0)
                {
                    if (bName.StartsWith("j_f_", StringComparison.Ordinal) ||
                        bName.Contains("kami", StringComparison.Ordinal) ||
                        bName.Contains("mimi", StringComparison.Ordinal) ||
                        bName.StartsWith("j_ex_h", StringComparison.Ordinal))
                        skelIdx = fallbackHead;
                    else if (bName.Contains("sippo", StringComparison.Ordinal))
                        skelIdx = fallbackPelvis;
                    else
                        skelIdx = defaultBone;
                }
                localToSkel[b] = skelIdx;
            }

            var boneArr = new int[vCount * 4];
            var weightArr = new float[vCount * 4];
            bool hasWeights = decoded.BoneIndices.Length == vCount && decoded.BoneWeights.Length == vCount && localToSkel.Length > 0;

            for (int v = 0; v < vCount; v++)
            {
                int o = v * 4;
                if (!hasWeights)
                {
                    boneArr[o] = defaultBone;
                    weightArr[o] = 1f;
                    continue;
                }

                var bi = decoded.BoneIndices[v];
                var bw = decoded.BoneWeights[v];
                float sum = bw.X + bw.Y + bw.Z + bw.W;
                if (sum <= 0.0001f)
                {
                    boneArr[o] = defaultBone;
                    weightArr[o] = 1f;
                    continue;
                }

                boneArr[o + 0] = MapBone(bi.B0, localToSkel, defaultBone);
                boneArr[o + 1] = MapBone(bi.B1, localToSkel, defaultBone);
                boneArr[o + 2] = MapBone(bi.B2, localToSkel, defaultBone);
                boneArr[o + 3] = MapBone(bi.B3, localToSkel, defaultBone);

                weightArr[o + 0] = bw.X / sum;
                weightArr[o + 1] = bw.Y / sum;
                weightArr[o + 2] = bw.Z / sum;
                weightArr[o + 3] = bw.W / sum;
            }

            arrays[(int)Mesh.ArrayType.Bones] = boneArr;
            arrays[(int)Mesh.ArrayType.Weights] = weightArr;
        }

        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        // Generate MikkTSpace tangents while preserving bone weights & indices
        var st = new SurfaceTool();
        st.CreateFrom(arrayMesh, 0);
        st.GenerateTangents();
        return st.Commit();
    }

    private static int MapBone(int localIdx, int[] map, int fallback)
        => (localIdx >= 0 && localIdx < map.Length) ? map[localIdx] : fallback;
}
