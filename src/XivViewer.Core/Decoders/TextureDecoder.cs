using Lumina.Data;
using Lumina.Data.Files;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

public sealed class TextureDecoder
{
    private readonly GameDataService _data;

    public TextureDecoder(GameDataService data)
    {
        _data = data;
    }

    public DecodedTexture? Decode(string texPath)
    {
        if (string.IsNullOrWhiteSpace(texPath))
            return null;

        // Fast GPU passthrough for Dawntrail & modern Penumbra BC7 (0x6432) and BC5 (0x6230) textures.
        // Lumina's TexFile.ImageData does not decode BC7/BC5, and passing raw GPU blocks straight to Godot
        // is instant even for 4096x4096 mod textures with zero CPU decompression overhead!
        var raw = _data.GetFile<FileResource>(texPath);
        if (raw is not null && raw.Data.Length >= 80)
        {
            uint fmt = BitConverter.ToUInt32(raw.Data, 4);
            if (fmt == 0x6432 || fmt == 0x6230)
            {
                var gpuTex = ExtractBlockCompressedTexture(
                    texPath,
                    raw.Data,
                    fmt == 0x6432 ? TexturePixelFormat.Bc7 : TexturePixelFormat.Bc5);
                if (gpuTex is not null)
                    return gpuTex;
            }
            else if (fmt == 0x6120)
            {
                var bc4Tex = DecodeRawBc4(texPath, raw.Data);
                if (bc4Tex is not null)
                    return bc4Tex;
            }
        }

        try
        {
            var tex = _data.GetFile<TexFile>(texPath);
            if (tex is not null)
            {
                int width = tex.Header.Width;
                int height = tex.Header.Height;
                var bgra = tex.ImageData;
                int expectedLength = width * height * 4;
                if (width > 0 && height > 0 && bgra is not null && bgra.Length >= expectedLength)
                {
                    var rgba = new byte[expectedLength];
                    for (int i = 0; i < expectedLength; i += 4)
                    {
                        rgba[i] = bgra[i + 2];     // R
                        rgba[i + 1] = bgra[i + 1]; // G
                        rgba[i + 2] = bgra[i];     // B
                        rgba[i + 3] = bgra[i + 3]; // A
                    }

                    return new DecodedTexture
                    {
                        SourcePath = texPath,
                        Width = width,
                        Height = height,
                        RgbaData = rgba
                    };
                }
            }
        }
        catch (NotImplementedException)
        {
            // Fallback handled below
        }

        return raw is not null ? DecodeRawBc4(texPath, raw.Data) : null;
    }

    /// <summary>
    /// Extracts GPU-ready BC7 (0x6432) or BC5 (0x6230) block data from an FFXIV .tex file,
    /// assembling a complete Godot-compatible mipmap chain when multiple mips are present.
    /// </summary>
    private static DecodedTexture? ExtractBlockCompressedTexture(string texPath, byte[] data, TexturePixelFormat pixelFormat)
    {
        if (data.Length < 80)
            return null;

        int width = BitConverter.ToUInt16(data, 8);
        int height = BitConverter.ToUInt16(data, 10);
        int fileMipCount = data[14] & 0x7F;
        if (width <= 0 || height <= 0)
            return null;

        int mip0Off = BitConverter.ToInt32(data, 28);
        int mip0Size = ComputeBlockMipSize(width, height, blockBytes: 16);
        if (mip0Off < 28 || mip0Off + mip0Size > data.Length)
            return null;

        // Index/ID textures (_id.tex / _index.tex) use nearest-neighbor sampling and benefit from sharp mip0 only
        string lower = texPath.ToLowerInvariant();
        bool wantsMipmaps = fileMipCount > 1 && !lower.EndsWith("_id.tex") && !lower.EndsWith("_index.tex");

        if (!wantsMipmaps)
        {
            var mip0 = new byte[mip0Size];
            Buffer.BlockCopy(data, mip0Off, mip0, 0, mip0Size);
            return new DecodedTexture
            {
                SourcePath = texPath,
                Width = width,
                Height = height,
                RgbaData = mip0,
                PixelFormat = pixelFormat,
                HasMipmaps = false
            };
        }

        // Godot Image.CreateFromData(..., useMipmaps: true, BptcRgba/RgtcRg) requires the full chain down to 1x1.
        int totalSize = 0;
        int mw = width, mh = height;
        while (true)
        {
            totalSize += ComputeBlockMipSize(mw, mh, blockBytes: 16);
            if (mw == 1 && mh == 1) break;
            mw = Math.Max(1, mw >> 1);
            mh = Math.Max(1, mh >> 1);
        }

        var buffer = new byte[totalSize];
        int dstOff = 0;
        int sequentialOff = mip0Off;
        int lastValidSrcOff = mip0Off;
        mw = width;
        mh = height;

        for (int level = 0; ; level++)
        {
            int levelSize = ComputeBlockMipSize(mw, mh, blockBytes: 16);
            int headerOff = level < 13 && level < fileMipCount
                ? BitConverter.ToInt32(data, 28 + level * 4)
                : 0;

            // Many community TexTools/Penumbra BC7 .tex files write 4-Bpp offsets into OffsetToSurface[1..12]
            // (exceeding file length), while the actual compressed mipmaps are packed contiguously right after mip0.
            // Use headerOff when valid & in-bounds, otherwise read contiguously at sequentialOff (matching FFXIV's D3D11 loader).
            int srcOff = (headerOff >= sequentialOff && headerOff + levelSize <= data.Length)
                ? headerOff
                : (level < fileMipCount && sequentialOff + levelSize <= data.Length ? sequentialOff : -1);

            if (srcOff >= 0)
            {
                Buffer.BlockCopy(data, srcOff, buffer, dstOff, levelSize);
                lastValidSrcOff = srcOff;
                sequentialOff = srcOff + levelSize;
            }
            else
            {
                // Pad missing 2x2 / 1x1 tail mips with the smallest available 4x4 block (16 bytes)
                int copyLen = Math.Min(levelSize, data.Length - lastValidSrcOff);
                for (int off = 0; off < levelSize; off += 16)
                    Buffer.BlockCopy(data, lastValidSrcOff, buffer, dstOff + off, Math.Min(16, copyLen));
            }

            dstOff += levelSize;
            if (mw == 1 && mh == 1) break;
            mw = Math.Max(1, mw >> 1);
            mh = Math.Max(1, mh >> 1);
        }

        return new DecodedTexture
        {
            SourcePath = texPath,
            Width = width,
            Height = height,
            RgbaData = buffer,
            PixelFormat = pixelFormat,
            HasMipmaps = true
        };
    }

    private static int ComputeBlockMipSize(int width, int height, int blockBytes)
        => ((width + 3) / 4) * ((height + 3) / 4) * blockBytes;

    /// <summary>
    /// Pure-C# BC4 (ATI1 / TextureFormat 0x6120) single-channel block decompressor for Dawntrail face paint decals.
    /// </summary>
    private static DecodedTexture? DecodeRawBc4(string texPath, byte[] rawData)
    {
        if (rawData.Length < 80)
            return null;

        uint format = BitConverter.ToUInt32(rawData, 4);
        int width = BitConverter.ToUInt16(rawData, 8);
        int height = BitConverter.ToUInt16(rawData, 10);
        int mip0Off = BitConverter.ToInt32(rawData, 28);

        if (format != 0x6120 || width <= 0 || height <= 0 || mip0Off < 28 || mip0Off >= rawData.Length)
            return null;

        int blocksX = (width + 3) / 4;
        int blocksY = (height + 3) / 4;
        if (mip0Off + blocksX * blocksY * 8 > rawData.Length)
            return null;

        var rgba = new byte[width * height * 4];
        var lut = new byte[8];
        int src = mip0Off;

        for (int by = 0; by < blocksY; by++)
        {
            for (int bx = 0; bx < blocksX; bx++)
            {
                byte r0 = rawData[src];
                byte r1 = rawData[src + 1];
                lut[0] = r0;
                lut[1] = r1;

                if (r0 > r1)
                {
                    lut[2] = (byte)((6 * r0 + 1 * r1 + 3) / 7);
                    lut[3] = (byte)((5 * r0 + 2 * r1 + 3) / 7);
                    lut[4] = (byte)((4 * r0 + 3 * r1 + 3) / 7);
                    lut[5] = (byte)((3 * r0 + 4 * r1 + 3) / 7);
                    lut[6] = (byte)((2 * r0 + 5 * r1 + 3) / 7);
                    lut[7] = (byte)((1 * r0 + 6 * r1 + 3) / 7);
                }
                else
                {
                    lut[2] = (byte)((4 * r0 + 1 * r1 + 2) / 5);
                    lut[3] = (byte)((3 * r0 + 2 * r1 + 2) / 5);
                    lut[4] = (byte)((2 * r0 + 3 * r1 + 2) / 5);
                    lut[5] = (byte)((1 * r0 + 4 * r1 + 2) / 5);
                    lut[6] = 0;
                    lut[7] = 255;
                }

                ulong bits = (ulong)rawData[src + 2]
                           | ((ulong)rawData[src + 3] << 8)
                           | ((ulong)rawData[src + 4] << 16)
                           | ((ulong)rawData[src + 5] << 24)
                           | ((ulong)rawData[src + 6] << 32)
                           | ((ulong)rawData[src + 7] << 40);
                src += 8;

                for (int py = 0; py < 4; py++)
                {
                    int y = by * 4 + py;
                    for (int px = 0; px < 4; px++)
                    {
                        int x = bx * 4 + px;
                        byte v = lut[(int)(bits & 7UL)];
                        bits >>= 3;
                        if (x < width && y < height)
                        {
                            int dst = (y * width + x) * 4;
                            rgba[dst] = v;
                            rgba[dst + 1] = v;
                            rgba[dst + 2] = v;
                            rgba[dst + 3] = 255;
                        }
                    }
                }
            }
        }

        return new DecodedTexture
        {
            SourcePath = texPath,
            Width = width,
            Height = height,
            RgbaData = rgba
        };
    }
}
