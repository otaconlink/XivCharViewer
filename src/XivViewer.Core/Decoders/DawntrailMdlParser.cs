using System.Numerics;
using System.Text;
using Lumina.Data;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Clean, version-safe parser for FFXIV .mdl files (supports both Endwalker 0x01000005 and Dawntrail 0x01000006+).
/// Reads LOD 0 geometry, normals, UVs, indices, bone tables, bone weights/indices (for PBD racial deformation & skinning),
/// and resolves material references (including racial skin remapping).
/// </summary>
public sealed class DawntrailMdlParser
{
    private readonly GameDataService _data;
    private readonly MaterialDecoder _materials;

    private readonly record struct VertexElement(byte Stream, byte Offset, byte Type, byte Usage, byte UsageIndex);

    private readonly record struct MeshHeader(
        ushort VertexCount,
        uint IndexCount,
        uint StartIndex,
        uint SubMeshIndex,
        ushort SubMeshCount,
        ushort MaterialIndex,
        ushort BoneTableIndex,
        uint VertexBufferOffset0,
        uint VertexBufferOffset1,
        uint VertexBufferOffset2,
        byte VertexBufferStride0,
        byte VertexBufferStride1,
        byte VertexBufferStride2,
        byte VertexStreamCount);

    private readonly record struct SubmeshHeader(
        uint IndexOffset,
        uint IndexCount,
        uint AttributeIndexMask);

    public DawntrailMdlParser(GameDataService data, MaterialDecoder materials)
    {
        _data = data;
        _materials = materials;
    }

    public DecodedPart? DecodePart(
        string partSlot,
        string modelPath,
        int? targetRaceCode = null,
        int targetBodyId = 1,
        int materialVariant = 1,
        EquipmentSlot? equipmentSlot = null,
        IReadOnlySet<string>? hiddenAttributes = null,
        IReadOnlySet<string>? activeShapes = null)
    {
        var raw = _data.GetFile<FileResource>(modelPath);
        if (raw is null || raw.Data.Length < 68)
            return null;

        using var ms = new MemoryStream(raw.Data, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

        // 1. ModelFileHeader (68 bytes)
        uint version = br.ReadUInt32();
        uint stackSize = br.ReadUInt32();
        uint runtimeSize = br.ReadUInt32();
        ushort vertexDeclarationCount = br.ReadUInt16();
        _ = br.ReadUInt16(); // materialCountHeader

        uint[] vertexOffsets = [br.ReadUInt32(), br.ReadUInt32(), br.ReadUInt32()];
        uint[] indexOffsets = [br.ReadUInt32(), br.ReadUInt32(), br.ReadUInt32()];
        _ = br.ReadUInt32(); _ = br.ReadUInt32(); _ = br.ReadUInt32(); // vertexBufferSizes
        _ = br.ReadUInt32(); _ = br.ReadUInt32(); _ = br.ReadUInt32(); // indexBufferSizes
        _ = br.ReadByte(); // lodCount
        _ = br.ReadByte(); // EnableIndexBufferStreaming
        _ = br.ReadByte(); // EnableEdgeGeometry
        _ = br.ReadByte(); // Padding

        // 2. Stack: VertexDeclarations (17 elements * 8 bytes = 136 bytes each)
        var vertexDeclarations = new List<List<VertexElement>>(vertexDeclarationCount);
        long stackStart = 68L;
        for (int i = 0; i < vertexDeclarationCount; i++)
        {
            var elements = new List<VertexElement>();
            ms.Position = stackStart + i * 136L;
            for (int e = 0; e < 17; e++)
            {
                byte stream = br.ReadByte();
                byte offset = br.ReadByte();
                byte type = br.ReadByte();
                byte usage = br.ReadByte();
                byte usageIndex = br.ReadByte();
                br.ReadBytes(3);

                if (stream == 255)
                    break;

                elements.Add(new VertexElement(stream, offset, type, usage, usageIndex));
            }
            vertexDeclarations.Add(elements);
        }

        // 3. Runtime block
        long runtimeStart = 68L + stackSize;
        long runtimeEnd = runtimeStart + runtimeSize;
        ms.Position = runtimeStart;

        // 3a. String table
        ushort stringCount = br.ReadUInt16();
        _ = br.ReadUInt16();
        uint stringSize = br.ReadUInt32();
        byte[] stringBytes = br.ReadBytes((int)stringSize);
        var strings = ParseNullTerminatedStrings(stringBytes, stringCount);

        // 3b. ModelHeader (64 bytes)
        _ = br.ReadSingle(); // Radius
        ushort meshCount = br.ReadUInt16();
        ushort attributeCount = br.ReadUInt16();
        ushort submeshCount = br.ReadUInt16();
        ushort materialCount = br.ReadUInt16();
        ushort boneCount = br.ReadUInt16();
        ushort boneTableCount = br.ReadUInt16();
        ushort shapeCount = br.ReadUInt16();
        ushort shapeMeshCount = br.ReadUInt16();
        ushort shapeValueCount = br.ReadUInt16();
        _ = br.ReadByte();   // modelLodCount
        _ = br.ReadByte();   // flags1
        ushort elementIdCount = br.ReadUInt16();
        byte terrainShadowMeshCount = br.ReadByte();
        byte flags2 = br.ReadByte();
        _ = br.ReadSingle(); // ModelClipOutDistance
        _ = br.ReadSingle(); // ShadowClipOutDistance
        _ = br.ReadUInt16(); // Unknown4
        ushort terrainShadowSubmeshCount = br.ReadUInt16();
        ms.Position += 16;   // remaining 16 bytes of ModelHeader

        int boneStringOffset = attributeCount;
        int materialStringOffset = attributeCount + boneCount;

        // 3c. ElementIdStruct[elementIdCount] (32 bytes each: ElementId + ParentBoneName + Translate(12) + Rotate(12))
        ms.Position += elementIdCount * 32L;

        // 3d. LodStruct[3] (60 bytes each) — read LOD 0 mesh range
        ushort lod0MeshIndex = br.ReadUInt16();
        ushort lod0MeshCount = br.ReadUInt16();
        ms.Position += (60 - 4) + 60 * 2;

        // 3e. ExtraLodStruct[3] (40 bytes each) if ExtraLodEnabled (Flags2 bit 4 = 0x10)
        if ((flags2 & 0x10) != 0)
            ms.Position += 3 * 40L;

        // 3f. MeshStruct[meshCount] (36 bytes each)
        var meshHeaders = new MeshHeader[meshCount];
        for (int i = 0; i < meshCount; i++)
        {
            ushort vCount = br.ReadUInt16();
            _ = br.ReadUInt16();
            uint idxCount = br.ReadUInt32();
            ushort matIdx = br.ReadUInt16();
            ushort subIdx = br.ReadUInt16();
            ushort subCnt = br.ReadUInt16();
            ushort boneTblIdx = br.ReadUInt16();
            uint startIdx = br.ReadUInt32();
            uint vbo0 = br.ReadUInt32();
            uint vbo1 = br.ReadUInt32();
            uint vbo2 = br.ReadUInt32();
            byte stride0 = br.ReadByte();
            byte stride1 = br.ReadByte();
            byte stride2 = br.ReadByte();
            byte streamCnt = br.ReadByte();

            meshHeaders[i] = new MeshHeader(
                vCount, idxCount, startIdx, subIdx, subCnt, matIdx, boneTblIdx,
                vbo0, vbo1, vbo2, stride0, stride1, stride2, streamCnt);
        }

        // 3g. Read Submeshes (for atr_* attribute hiding), and skip AttributeNameOffsets / TerrainShadow / Material & Bone Offsets
        ms.Position += attributeCount * 4L + terrainShadowMeshCount * 20L;

        var submeshes = new SubmeshHeader[submeshCount];
        for (int s = 0; s < submeshCount; s++)
        {
            uint sIdxOff = br.ReadUInt32();
            uint sIdxCnt = br.ReadUInt32();
            uint sAttrMask = br.ReadUInt32();
            _ = br.ReadUInt16(); // BoneStartIndex
            _ = br.ReadUInt16(); // BoneCount
            submeshes[s] = new SubmeshHeader(sIdxOff, sIdxCnt, sAttrMask);
        }

        ms.Position += terrainShadowSubmeshCount * 16L
                     + materialCount * 4L
                     + boneCount * 4L;

        // Precompute bitmask of attributes to hide for this model
        uint hiddenAttrMask = 0u;
        if (hiddenAttributes is { Count: > 0 })
        {
            for (int a = 0; a < attributeCount && a < 32 && a < strings.Count; a++)
            {
                if (hiddenAttributes.Contains(strings[a]))
                    hiddenAttrMask |= 1u << a;
            }
        }

        // 3h. Parse BoneTables (supports both Dawntrail 0x01000006 and pre-7.0 0x01000005)
        var boneTables = ReadBoneTables(ms, br, version, boneTableCount, boneCount, boneStringOffset, strings, runtimeEnd, out long afterBoneTablesPos);

        // 3i. Parse Shape Keys (Morph Targets: Jaw, Eye Shape, Iris Size, Eyebrows, Nose, Mouth)
        // Maps MeshHeader.StartIndex -> list of (BaseIndicesIndex, ReplacingVertexIndex) remaps for active shapes
        Dictionary<uint, List<(ushort BaseIdx, ushort ReplVert)>>? shapeRemapsByMeshStart = null;
        if (activeShapes is { Count: > 0 } && shapeCount > 0 && shapeMeshCount > 0 && shapeValueCount > 0 && afterBoneTablesPos > 0)
        {
            shapeRemapsByMeshStart = ReadActiveShapeRemaps(
                ms, br, afterBoneTablesPos, runtimeEnd, stringBytes,
                shapeCount, shapeMeshCount, shapeValueCount, activeShapes);
        }

        // 4. Decode LOD 0 meshes
        var part = new DecodedPart
        {
            PartSlot = partSlot,
            ModelPath = modelPath,
            SourceRaceCode = PathResolver.ExtractRaceCodeFromModelPath(modelPath),
            EquipmentSlot = equipmentSlot
        };

        var materialCache = new Dictionary<string, DecodedMaterial?>(StringComparer.OrdinalIgnoreCase);
        uint lod0VertBase = vertexOffsets[0];
        uint lod0IdxBase = indexOffsets[0];

        int endMesh = Math.Min(meshCount, lod0MeshIndex + lod0MeshCount);
        for (int m = lod0MeshIndex; m < endMesh; m++)
        {
            var mh = meshHeaders[m];
            if (mh.VertexCount == 0 || mh.IndexCount == 0 || m >= vertexDeclarations.Count)
                continue;

            var decl = vertexDeclarations[m];
            var positions = new Vector3[mh.VertexCount];
            var normals = new Vector3[mh.VertexCount];
            var uv0 = new Vector2[mh.VertexCount];
            var uv1 = new Vector2[mh.VertexCount];
            var colors = new Vector4[mh.VertexCount];
            Array.Fill(colors, Vector4.One);
            bool hasUv1 = false;
            bool hasColors = false;
            var boneIndices = new BoneIndex4[mh.VertexCount];
            var boneWeights = new Vector4[mh.VertexCount];
            byte[]? rawBoneIndices8 = null;
            byte[]? rawBoneWeights8 = null;

            Array.Fill(normals, Vector3.UnitY);

            uint[] vboOffsets = [mh.VertexBufferOffset0, mh.VertexBufferOffset1, mh.VertexBufferOffset2];
            byte[] strides = [mh.VertexBufferStride0, mh.VertexBufferStride1, mh.VertexBufferStride2];

            foreach (var el in decl)
            {
                if (el.Stream > 2 || strides[el.Stream] == 0)
                    continue;

                // Usage: 0=Position, 1=BlendWeights, 2=BlendIndices, 3=Normal, 4=UV, 7=Color (baked AO)
                if (el.Usage is not (0 or 1 or 2 or 3 or 4 or 7))
                    continue;
                if (el.Usage == 4 && el.UsageIndex != 0)
                    continue;

                long streamBase = lod0VertBase + vboOffsets[el.Stream];
                int stride = strides[el.Stream];

                // Dawntrail 7.x 8-bone skinning packs 8x UByte indices/weights into Type 17 (8 bytes)
                if (el.Usage == 2 && el.Type == 17)
                {
                    rawBoneIndices8 = new byte[mh.VertexCount * 8];
                    for (int v = 0; v < mh.VertexCount; v++)
                    {
                        long pos = streamBase + (long)v * stride + el.Offset;
                        if (pos + 8 > raw.Data.Length) break;
                        Buffer.BlockCopy(raw.Data, (int)pos, rawBoneIndices8, v * 8, 8);
                    }
                    continue;
                }
                if (el.Usage == 1 && el.Type == 17)
                {
                    rawBoneWeights8 = new byte[mh.VertexCount * 8];
                    for (int v = 0; v < mh.VertexCount; v++)
                    {
                        long pos = streamBase + (long)v * stride + el.Offset;
                        if (pos + 8 > raw.Data.Length) break;
                        Buffer.BlockCopy(raw.Data, (int)pos, rawBoneWeights8, v * 8, 8);
                    }
                    continue;
                }

                for (int v = 0; v < mh.VertexCount; v++)
                {
                    long pos = streamBase + (long)v * stride + el.Offset;
                    if (pos + 4 > raw.Data.Length)
                        break;

                    ms.Position = pos;

                    if (el.Usage == 2) // BlendIndices (integer bone indices, NOT normalized floats!)
                    {
                        boneIndices[v] = ReadBoneIndices(br, el.Type);
                        continue;
                    }

                    var val = ReadVertexElement(br, el.Type);

                    if (el.Usage == 0)
                        positions[v] = new Vector3(val.X, val.Y, val.Z);
                    else if (el.Usage == 1)
                        boneWeights[v] = val;
                    else if (el.Usage == 3)
                    {
                        var n = new Vector3(val.X, val.Y, val.Z);
                        normals[v] = n.LengthSquared() > 0.0001f ? Vector3.Normalize(n) : Vector3.UnitY;
                    }
                    else if (el.Usage == 4)
                    {
                        uv0[v] = new Vector2(val.X, val.Y);
                        if (el.Type is 3 or 14 or 17)
                        {
                            uv1[v] = new Vector2(val.Z, val.W);
                            hasUv1 = true;
                        }
                        else
                        {
                            uv1[v] = uv0[v];
                        }
                    }
                    else if (el.Usage == 7 && el.UsageIndex == 0)
                    {
                        colors[v] = val;
                        hasColors = true;
                    }
                }
            }

            // Reduce Dawntrail 8-bone influences to top 4 strongest weights for Godot 4-bone skinning
            if (rawBoneIndices8 is not null && rawBoneWeights8 is not null)
            {
                for (int v = 0; v < mh.VertexCount; v++)
                {
                    int o = v * 8;
                    int i0 = 0, i1 = 0, i2 = 0, i3 = 0;
                    int w0 = -1, w1 = -1, w2 = -1, w3 = -1;
                    for (int k = 0; k < 8; k++)
                    {
                        int w = rawBoneWeights8[o + k];
                        int b = rawBoneIndices8[o + k];
                        if (w > w0) { w3 = w2; i3 = i2; w2 = w1; i2 = i1; w1 = w0; i1 = i0; w0 = w; i0 = b; }
                        else if (w > w1) { w3 = w2; i3 = i2; w2 = w1; i2 = i1; w1 = w; i1 = b; }
                        else if (w > w2) { w3 = w2; i3 = i2; w2 = w; i2 = b; }
                        else if (w > w3) { w3 = w; i3 = b; }
                    }
                    boneIndices[v] = new BoneIndex4(i0, i1, i2, i3);
                    boneWeights[v] = new Vector4(
                        Math.Max(0, w0) / 255f,
                        Math.Max(0, w1) / 255f,
                        Math.Max(0, w2) / 255f,
                        Math.Max(0, w3) / 255f);
                }
            }

            // Read full mesh index buffer (16-bit unsigned) so Shape Key remaps apply at exact BaseIndicesIndex offsets
            var fullIndices = new int[mh.IndexCount];
            long idxStart = lod0IdxBase + (long)mh.StartIndex * 2L;
            if (idxStart + mh.IndexCount * 2L <= raw.Data.Length)
            {
                ms.Position = idxStart;
                for (int idx = 0; idx < mh.IndexCount; idx++)
                    fullIndices[idx] = br.ReadUInt16();
            }

            // Apply active Face Shape Keys (morph target vertex index remaps)
            if (shapeRemapsByMeshStart is not null && shapeRemapsByMeshStart.TryGetValue(mh.StartIndex, out var remaps))
            {
                foreach (var (baseIdx, replVert) in remaps)
                {
                    if (baseIdx < fullIndices.Length && replVert < mh.VertexCount)
                        fullIndices[baseIdx] = replVert;
                }
            }

            // Filter out any submeshes whose attributes are hidden by EQP or Facial Feature toggles
            int[] indices;
            if (hiddenAttrMask != 0u && mh.SubMeshCount > 0 && mh.SubMeshIndex < submeshes.Length)
            {
                var visibleIndices = new List<int>((int)mh.IndexCount);
                int subEnd = Math.Min(submeshes.Length, (int)mh.SubMeshIndex + mh.SubMeshCount);
                for (int s = (int)mh.SubMeshIndex; s < subEnd; s++)
                {
                    var sm = submeshes[s];
                    if ((sm.AttributeIndexMask & hiddenAttrMask) != 0u)
                        continue;

                    int relOff = (int)(sm.IndexOffset - mh.StartIndex);
                    if (relOff < 0 || relOff + sm.IndexCount > fullIndices.Length)
                        continue;

                    for (uint k = 0; k < sm.IndexCount; k++)
                        visibleIndices.Add(fullIndices[relOff + (int)k]);
                }

                if (visibleIndices.Count == 0)
                    continue;

                indices = visibleIndices.ToArray();
            }
            else
            {
                indices = fullIndices;
            }

            // Resolve material (with racial skin remapping when targetRaceCode is provided)
            string matName = string.Empty;
            int matStrIdx = materialStringOffset + mh.MaterialIndex;
            if (matStrIdx >= 0 && matStrIdx < strings.Count)
                matName = strings[matStrIdx];

            DecodedMaterial? decodedMat = null;
            if (!string.IsNullOrEmpty(matName))
            {
                if (!materialCache.TryGetValue(matName, out decodedMat))
                {
                    var resolvedMatPath = PathResolver.ResolveMaterialPath(
                        _data, modelPath, matName, variant: materialVariant, targetRaceCode, targetBodyId);
                    if (resolvedMatPath is null && materialVariant != 1)
                        resolvedMatPath = PathResolver.ResolveMaterialPath(
                            _data, modelPath, matName, variant: 1, targetRaceCode, targetBodyId);
                    decodedMat = resolvedMatPath is not null ? _materials.Decode(resolvedMatPath) : null;

                    // If a modded body-framework skin material (e.g. _bibo.mtrl / _tbse.mtrl / _gen3.mtrl) exists
                    // but its external texture dependency pack is not installed (0 textures resolved), fall back cleanly
                    // to the character's vanilla racial skin material (_a.mtrl) instead of rendering flat untextured skin!
                    if (decodedMat is not null &&
                        decodedMat.ShaderPackageName.Contains("skin", StringComparison.OrdinalIgnoreCase) &&
                        decodedMat.DiffuseTexture is null &&
                        decodedMat.NormalTexture is null &&
                        decodedMat.MaskTexture is null &&
                        targetRaceCode.HasValue &&
                        !matName.EndsWith("_a.mtrl", StringComparison.OrdinalIgnoreCase))
                    {
                        var vanillaSkinPath = PathResolver.ResolveMaterialPath(
                            _data, modelPath, $"/mt_c{targetRaceCode.Value:D4}b{targetBodyId:D4}_a.mtrl",
                            variant: 1, targetRaceCode, targetBodyId);
                        var vanillaMat = vanillaSkinPath is not null ? _materials.Decode(vanillaSkinPath) : null;
                        if (vanillaMat is not null)
                            decodedMat = vanillaMat;
                    }

                    materialCache[matName] = decodedMat;
                }
            }

            string[] meshBoneNames = mh.BoneTableIndex < boneTables.Length
                ? boneTables[mh.BoneTableIndex]
                : [];

            part.Meshes.Add(new DecodedMesh
            {
                MeshIndex = m,
                Positions = positions,
                Normals = normals,
                UV0 = uv0,
                UV1 = hasUv1 ? uv1 : uv0,
                Colors = hasColors ? colors : [],
                Indices = indices,
                MaterialName = matName,
                Material = decodedMat,
                BoneNames = meshBoneNames,
                BoneIndices = boneIndices,
                BoneWeights = boneWeights
            });
        }

        return part;
    }

    private static string[][] ReadBoneTables(
        MemoryStream ms,
        BinaryReader br,
        uint version,
        ushort boneTableCount,
        ushort boneCount,
        int boneStringOffset,
        List<string> strings,
        long runtimeEnd,
        out long afterBoneTablesPos)
    {
        afterBoneTablesPos = ms.Position;
        if (boneTableCount == 0 || ms.Position >= runtimeEnd)
            return [];

        var tables = new string[boneTableCount][];
        long btStart = ms.Position;

        if (version >= 0x01000006)
        {
            // Dawntrail 0x01000006: boneTableCount headers of (u16 relOffsetInU32s, u16 count)
            var headers = new (long EntryPos, ushort RelU32, ushort Count)[boneTableCount];
            long maxEnd = btStart + boneTableCount * 4L;
            for (int t = 0; t < boneTableCount; t++)
            {
                long entryPos = btStart + t * 4L;
                if (entryPos + 4 > runtimeEnd)
                    break;
                ms.Position = entryPos;
                headers[t] = (entryPos, br.ReadUInt16(), br.ReadUInt16());
            }

            for (int t = 0; t < boneTableCount; t++)
            {
                var (entryPos, relU32, cnt) = headers[t];
                long dataPos = entryPos + relU32 * 4L;
                if (cnt == 0 || dataPos + cnt * 2L > runtimeEnd)
                {
                    tables[t] = [];
                    continue;
                }

                if (dataPos + cnt * 2L > maxEnd)
                    maxEnd = dataPos + cnt * 2L;

                ms.Position = dataPos;
                var names = new string[cnt];
                for (int b = 0; b < cnt; b++)
                {
                    ushort boneIdx = br.ReadUInt16();
                    int strIdx = boneStringOffset + boneIdx;
                    names[b] = (boneIdx < boneCount && strIdx < strings.Count) ? strings[strIdx] : string.Empty;
                }
                tables[t] = names;
            }
            afterBoneTablesPos = (maxEnd + 3L) & ~3L;
        }
        else
        {
            // Pre-7.0 (0x01000005): fixed 132 bytes per table (u16[64] + u8 count + 3 pad)
            for (int t = 0; t < boneTableCount; t++)
            {
                long entryPos = btStart + t * 132L;
                if (entryPos + 132 > runtimeEnd)
                {
                    tables[t] = [];
                    continue;
                }

                ms.Position = entryPos;
                var indices = new ushort[64];
                for (int b = 0; b < 64; b++)
                    indices[b] = br.ReadUInt16();
                byte cnt = br.ReadByte();
                int actual = Math.Min((int)cnt, 64);

                var names = new string[actual];
                for (int b = 0; b < actual; b++)
                {
                    ushort boneIdx = indices[b];
                    int strIdx = boneStringOffset + boneIdx;
                    names[b] = (boneIdx < boneCount && strIdx < strings.Count) ? strings[strIdx] : string.Empty;
                }
                tables[t] = names;
            }
            afterBoneTablesPos = btStart + boneTableCount * 132L;
        }

        return tables;
    }

    private static Dictionary<uint, List<(ushort BaseIdx, ushort ReplVert)>>? ReadActiveShapeRemaps(
        MemoryStream ms,
        BinaryReader br,
        long startPos,
        long runtimeEnd,
        byte[] stringBytes,
        ushort shapeCount,
        ushort shapeMeshCount,
        ushort shapeValueCount,
        IReadOnlySet<string> activeShapes)
    {
        long totalNeeded = shapeCount * 16L + shapeMeshCount * 12L + shapeValueCount * 4L;
        if (startPos + totalNeeded > runtimeEnd)
            return null;

        ms.Position = startPos;
        var matchedShapes = new List<(ushort Lod0Start, ushort Lod0Cnt)>();
        for (int i = 0; i < shapeCount; i++)
        {
            uint nameOff = br.ReadUInt32();
            ushort s0 = br.ReadUInt16(); _ = br.ReadUInt16(); _ = br.ReadUInt16();
            ushort c0 = br.ReadUInt16(); _ = br.ReadUInt16(); _ = br.ReadUInt16();

            if (nameOff < (uint)stringBytes.Length)
            {
                int end = (int)nameOff;
                while (end < stringBytes.Length && stringBytes[end] != 0) end++;
                string shapeName = Encoding.UTF8.GetString(stringBytes, (int)nameOff, end - (int)nameOff);
                if (activeShapes.Contains(shapeName))
                    matchedShapes.Add((s0, c0));
            }
        }

        if (matchedShapes.Count == 0)
            return null;

        long shapeMeshStart = startPos + shapeCount * 16L;
        long shapeValStart = shapeMeshStart + shapeMeshCount * 12L;
        var result = new Dictionary<uint, List<(ushort BaseIdx, ushort ReplVert)>>();

        foreach (var (lod0Start, lod0Cnt) in matchedShapes)
        {
            for (int k = 0; k < lod0Cnt; k++)
            {
                int smIdx = lod0Start + k;
                if (smIdx >= shapeMeshCount) break;
                ms.Position = shapeMeshStart + smIdx * 12L;
                uint meshIdxOff = br.ReadUInt32();
                uint valCnt = br.ReadUInt32();
                uint valOff = br.ReadUInt32();

                if (valCnt == 0 || valOff + valCnt > shapeValueCount) continue;

                if (!result.TryGetValue(meshIdxOff, out var list))
                    result[meshIdxOff] = list = new List<(ushort, ushort)>((int)valCnt);

                ms.Position = shapeValStart + valOff * 4L;
                for (uint v = 0; v < valCnt; v++)
                    list.Add((br.ReadUInt16(), br.ReadUInt16()));
            }
        }

        return result;
    }

    private static BoneIndex4 ReadBoneIndices(BinaryReader br, byte type)
    {
        return type switch
        {
            // UByte4 (4 raw byte indices)
            5 or 8 => new BoneIndex4(br.ReadByte(), br.ReadByte(), br.ReadByte(), br.ReadByte()),
            // UShort4 (4 raw ushort indices — Dawntrail 8-bone/high-count face meshes)
            17 or 7 => new BoneIndex4(br.ReadUInt16(), br.ReadUInt16(), br.ReadUInt16(), br.ReadUInt16()),
            _ => new BoneIndex4(0, 0, 0, 0)
        };
    }

    private static Vector4 ReadVertexElement(BinaryReader br, byte type)
    {
        return type switch
        {
            2 => new Vector4(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), 1f),
            3 => new Vector4(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle()),
            1 => new Vector4(br.ReadSingle(), br.ReadSingle(), 0f, 1f),
            0 => new Vector4(br.ReadSingle(), 0f, 0f, 1f),
            5 or 8 => new Vector4(br.ReadByte() / 255f, br.ReadByte() / 255f, br.ReadByte() / 255f, br.ReadByte() / 255f),
            13 => new Vector4((float)br.ReadHalf(), (float)br.ReadHalf(), 0f, 1f),
            14 => new Vector4((float)br.ReadHalf(), (float)br.ReadHalf(), (float)br.ReadHalf(), (float)br.ReadHalf()),
            16 => new Vector4(br.ReadUInt16() / 65535f, br.ReadUInt16() / 65535f, 0f, 1f),
            17 => new Vector4(br.ReadUInt16() / 65535f, br.ReadUInt16() / 65535f, br.ReadUInt16() / 65535f, br.ReadUInt16() / 65535f),
            _ => Vector4.Zero
        };
    }

    private static List<string> ParseNullTerminatedStrings(byte[] data, int expectedCount)
    {
        var list = new List<string>(expectedCount);
        int start = 0;
        for (int i = 0; i < data.Length && list.Count < expectedCount; i++)
        {
            if (data[i] == 0)
            {
                list.Add(Encoding.UTF8.GetString(data, start, i - start));
                start = i + 1;
            }
        }
        return list;
    }
}
