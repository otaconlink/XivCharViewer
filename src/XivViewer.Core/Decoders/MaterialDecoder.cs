using System.Numerics;
using System.Text;
using Lumina.Data;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

/// <summary>
/// Version-safe FFXIV .mtrl decoder (supports both pre-7.0 and Dawntrail 7.0+ materials).
/// Extracts shader package name, textures (_base/_d, _norm/_n, _mask/_m/_s, _id),
/// and ColorSet + 2-Channel DyeTable rows for equipment rendering and dyeing.
/// </summary>
public sealed class MaterialDecoder
{
    private readonly GameDataService _data;
    private readonly TextureDecoder _textures;

    public MaterialDecoder(GameDataService data, TextureDecoder textures)
    {
        _data = data;
        _textures = textures;
    }

    public DecodedMaterial? Decode(string mtrlPath)
    {
        var raw = _data.GetFile<FileResource>(mtrlPath);
        if (raw is null || raw.Data.Length < 16)
            return null;

        using var ms = new MemoryStream(raw.Data, writable: false);
        using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: false);

        _ = br.ReadUInt32(); // Version
        _ = br.ReadUInt16(); // FileSize
        ushort dataSetSize = br.ReadUInt16();
        ushort stringTableSize = br.ReadUInt16();
        ushort shaderNameOffset = br.ReadUInt16();
        byte textureCount = br.ReadByte();
        byte uvSetCount = br.ReadByte();
        byte colorSetCount = br.ReadByte();
        byte additionalDataSize = br.ReadByte();

        long stringTableStart = 16L + (textureCount + uvSetCount + colorSetCount) * 4L;
        if (stringTableStart + stringTableSize > raw.Data.Length)
            return null;

        var stringTable = raw.Data.AsSpan((int)stringTableStart, stringTableSize);
        string shaderName = ReadNullTerminated(stringTable, shaderNameOffset);

        var texPaths = new List<string>(textureCount);
        DecodedTexture? diffuse = null;
        DecodedTexture? normal = null;
        DecodedTexture? mask = null;
        DecodedTexture? idTex = null;

        ms.Position = 16L;
        for (int i = 0; i < textureCount; i++)
        {
            ushort offset = br.ReadUInt16();
            _ = br.ReadUInt16(); // flags

            string path = ReadNullTerminated(stringTable, offset);
            if (string.IsNullOrWhiteSpace(path))
                continue;
            if (path.Contains("dummy", StringComparison.OrdinalIgnoreCase))
                continue;

            if (!_data.FileExists(path))
                continue;

            texPaths.Add(path);
            var lower = path.ToLowerInvariant();

            if (idTex is null && (lower.EndsWith("_id.tex") || lower.Contains("_id.")))
            {
                idTex = _textures.Decode(path);
            }
            else if (diffuse is null && (lower.EndsWith("_d.tex") || lower.EndsWith("_base.tex") || lower.Contains("_d.")))
            {
                diffuse = _textures.Decode(path);
            }
            else if (normal is null && (lower.EndsWith("_n.tex") || lower.EndsWith("_norm.tex") || lower.Contains("_n.")))
            {
                normal = _textures.Decode(path);
            }
            else if (mask is null && (lower.EndsWith("_m.tex") || lower.EndsWith("_mask.tex") || lower.EndsWith("_s.tex") || lower.EndsWith("_index.tex")))
            {
                mask = _textures.Decode(path);
            }
        }

        // Parse ColorSet + DyeTable if present
        ColorSetRow[]? colorSetRows = null;
        long dataSetStart = stringTableStart + stringTableSize + additionalDataSize;
        if (dataSetSize >= 512 && dataSetStart + dataSetSize <= raw.Data.Length)
        {
            colorSetRows = ParseColorSet(ms, br, dataSetStart, dataSetSize, shaderName);
        }

        // Read Material ShaderFlags (located 8 bytes after the ColorSet/DataSet block:
        // u16 shaderConstDataSize, u16 shaderKeyCount, u16 shaderConstCount, u16 samplerCount, u32 flags).
        // Bit 0 (0x01) = HideBackfaces (cull_back) — critical for hair meshes with duplicated opposite-winding cards!
        bool hideBackfaces = false;
        long flagsOffset = dataSetStart + dataSetSize + 8L;
        if (flagsOffset + 4L <= raw.Data.Length)
        {
            ms.Position = flagsOffset;
            uint shaderFlags = br.ReadUInt32();
            hideBackfaces = (shaderFlags & 0x01) != 0;
        }

        return new DecodedMaterial
        {
            SourcePath = mtrlPath,
            ShaderPackageName = shaderName,
            HideBackfaces = hideBackfaces,
            DiffuseTexture = diffuse,
            NormalTexture = normal,
            MaskTexture = mask,
            IdTexture = idTex,
            ColorSetRows = colorSetRows,
            TexturePaths = texPaths
        };
    }

    private static ColorSetRow[] ParseColorSet(MemoryStream ms, BinaryReader br, long dataSetStart, ushort dataSetSize, string shaderName)
    {
        if (dataSetSize >= 2048)
        {
            // Dawntrail 7.0+ format: 32 rows x 64 bytes (+ optional 32 x u32 = 128-byte DyeTable)
            // character.shpk / characterstockings.shpk store real PBR Roughness (half[16]) & Metalness (half[18]).
            // characterlegacy.shpk uses 32 rows with Blinn-Phong Diffuse + Specular + Gloss (half[16..23] are 0).
            const int rows = 32;
            const int stride = 64;
            var result = new ColorSetRow[rows];
            bool hasDyeTable = dataSetSize >= 2048 + rows * 4;
            bool isPbrShader = !shaderName.Contains("legacy", StringComparison.OrdinalIgnoreCase);

            for (int r = 0; r < rows; r++)
            {
                long rowStart = dataSetStart + r * stride;
                ms.Position = rowStart;
                float dR = ReadFiniteHalf(br, 1f);
                float dG = ReadFiniteHalf(br, 1f);
                float dB = ReadFiniteHalf(br, 1f);
                float gloss = ReadFiniteHalf(br, 4f);
                float sR = ReadFiniteHalf(br, 0.1f);
                float sG = ReadFiniteHalf(br, 0.1f);
                float sB = ReadFiniteHalf(br, 0.1f);
                _ = br.ReadHalf();
                float eR = ReadFiniteHalf(br, 0f);
                float eG = ReadFiniteHalf(br, 0f);
                float eB = ReadFiniteHalf(br, 0f);

                float roughness = -1f;
                float metalness = -1f;
                if (isPbrShader)
                {
                    ms.Position = rowStart + 32; // half[16] = Roughness, half[18] = Metalness
                    float rVal = ReadFiniteHalf(br, 0.55f);
                    _ = br.ReadHalf();
                    float mVal = ReadFiniteHalf(br, 0.0f);
                    roughness = Math.Clamp(rVal, 0.08f, 0.96f);
                    metalness = Math.Clamp(mVal, 0.0f, 1.0f);
                }

                bool applyDiff = false;
                bool applySpec = false;
                int channel = 0;

                if (hasDyeTable)
                {
                    ms.Position = dataSetStart + 2048 + r * 4L;
                    uint dyeBits = br.ReadUInt32();
                    applyDiff = (dyeBits & 0x01) != 0;
                    applySpec = (dyeBits & 0x02) != 0;
                    channel = (int)((dyeBits >> 27) & 0x3);
                }

                result[r] = new ColorSetRow(
                    new Vector3(dR, dG, dB),
                    new Vector3(sR, sG, sB),
                    new Vector3(eR, eG, eB),
                    gloss,
                    applyDiff,
                    applySpec,
                    channel,
                    roughness,
                    metalness);
            }

            return result;
        }
        else
        {
            // Legacy format: 16 rows x 32 bytes (+ optional 16 x u16 = 32-byte DyeTable)
            const int rows = 16;
            const int stride = 32;
            var result = new ColorSetRow[rows];
            bool hasDyeTable = dataSetSize >= 512 + rows * 2;

            for (int r = 0; r < rows; r++)
            {
                ms.Position = dataSetStart + r * stride;
                float dR = ReadFiniteHalf(br, 1f);
                float dG = ReadFiniteHalf(br, 1f);
                float dB = ReadFiniteHalf(br, 1f);
                float gloss = ReadFiniteHalf(br, 4f);
                float sR = ReadFiniteHalf(br, 0.1f);
                float sG = ReadFiniteHalf(br, 0.1f);
                float sB = ReadFiniteHalf(br, 0.1f);
                _ = br.ReadHalf();
                float eR = ReadFiniteHalf(br, 0f);
                float eG = ReadFiniteHalf(br, 0f);
                float eB = ReadFiniteHalf(br, 0f);

                bool applyDiff = false;
                bool applySpec = false;
                if (hasDyeTable)
                {
                    ms.Position = dataSetStart + 512 + r * 2L;
                    ushort dyeBits = br.ReadUInt16();
                    applyDiff = (dyeBits & 0x01) != 0;
                    applySpec = (dyeBits & 0x02) != 0;
                }

                result[r] = new ColorSetRow(
                    new Vector3(dR, dG, dB),
                    new Vector3(sR, sG, sB),
                    new Vector3(eR, eG, eB),
                    gloss,
                    applyDiff,
                    applySpec,
                    DyeChannel: 0);
            }

            return result;
        }
    }

    private static float ReadFiniteHalf(BinaryReader br, float fallback)
    {
        float v = (float)br.ReadHalf();
        return float.IsFinite(v) ? v : fallback;
    }

    private static string ReadNullTerminated(ReadOnlySpan<byte> buffer, int offset)
    {
        if (offset < 0 || offset >= buffer.Length)
            return string.Empty;

        int end = offset;
        while (end < buffer.Length && buffer[end] != 0)
            end++;

        return Encoding.UTF8.GetString(buffer.Slice(offset, end - offset));
    }
}
