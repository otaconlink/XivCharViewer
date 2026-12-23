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
            // Fallback for Dawntrail BC4 (0x6120) grayscale decal textures (e.g. decal_face/_decal_N.tex)
        }

        return DecodeRawBc4Fallback(texPath);
    }

    /// <summary>
    /// Pure-C# BC4 (ATI1 / TextureFormat 0x6120) single-channel block decompressor for Dawntrail face paint decals.
    /// </summary>
    private DecodedTexture? DecodeRawBc4Fallback(string texPath)
    {
        var raw = _data.GetFile<FileResource>(texPath);
        if (raw is null || raw.Data.Length < 80)
            return null;

        uint format = BitConverter.ToUInt32(raw.Data, 4);
        int width = BitConverter.ToUInt16(raw.Data, 8);
        int height = BitConverter.ToUInt16(raw.Data, 10);
        int mip0Off = BitConverter.ToInt32(raw.Data, 28);

        if (format != 0x6120 || width <= 0 || height <= 0 || mip0Off < 28 || mip0Off >= raw.Data.Length)
            return null;

        int blocksX = (width + 3) / 4;
        int blocksY = (height + 3) / 4;
        if (mip0Off + blocksX * blocksY * 8 > raw.Data.Length)
            return null;

        var rgba = new byte[width * height * 4];
        var lut = new byte[8];
        int src = mip0Off;

        for (int by = 0; by < blocksY; by++)
        {
            for (int bx = 0; bx < blocksX; bx++)
            {
                byte r0 = raw.Data[src];
                byte r1 = raw.Data[src + 1];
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

                ulong bits = (ulong)raw.Data[src + 2]
                           | ((ulong)raw.Data[src + 3] << 8)
                           | ((ulong)raw.Data[src + 4] << 16)
                           | ((ulong)raw.Data[src + 5] << 24)
                           | ((ulong)raw.Data[src + 6] << 32)
                           | ((ulong)raw.Data[src + 7] << 40);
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
