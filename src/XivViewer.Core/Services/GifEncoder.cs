using System.Diagnostics;
using System.Text;

namespace XivViewer.Core.Services;

public sealed record GifFrameRgba(int Width, int Height, byte[] RgbaPixels);

/// <summary>
/// Pure C#, zero-dependency GIF89a animated encoder with fast Median-Cut 255-color quantization,
/// optional alpha transparency (index 255 + Disposal=2), NETSCAPE2.0 infinite looping,
/// and optional auto-detected ffmpeg bridge for WebM / MP4 video export.
/// </summary>
public static class GifEncoder
{
    private const int TransparentIndex = 255;

    public static byte[] EncodeToBytes(
        IReadOnlyList<GifFrameRgba> frames,
        int fps,
        bool transparent,
        Action<float>? progressCallback = null)
    {
        if (frames.Count == 0)
            throw new ArgumentException("At least one frame is required.", nameof(frames));

        int width = frames[0].Width;
        int height = frames[0].Height;
        if (width <= 0 || height <= 0 || width > 65535 || height > 65535)
            throw new ArgumentOutOfRangeException(nameof(frames), "Invalid GIF dimensions.");

        int safeFps = Math.Clamp(fps, 1, 50);
        ushort delayCs = (ushort)Math.Max(2, (int)Math.Round(100.0 / safeFps));

        // Build one rich global 255-color palette sampled across all frames (plus index 255 for transparency)
        int maxOpaqueColors = transparent ? 255 : 256;
        byte[] paletteRgb = BuildMedianCutPalette(frames, maxOpaqueColors, transparent);
        byte[] rgb555Lut = BuildRgb555LookupTable(paletteRgb, maxOpaqueColors);

        using var ms = new MemoryStream(Math.Max(65536, width * height * frames.Count / 6));

        // 1. GIF89a Header
        ms.Write(Encoding.ASCII.GetBytes("GIF89a"));

        // 2. Logical Screen Descriptor (Global Color Table present, 8-bit color, 256 entries -> 0xF7)
        WriteUInt16(ms, (ushort)width);
        WriteUInt16(ms, (ushort)height);
        ms.WriteByte(0xF7); // GCT flag (1), color res (7), sort (0), GCT size (7 -> 2^(7+1)=256)
        ms.WriteByte(transparent ? (byte)TransparentIndex : (byte)0);
        ms.WriteByte(0x00); // Pixel aspect ratio

        // 3. Global Color Table (256 * 3 = 768 bytes)
        ms.Write(paletteRgb, 0, 768);

        // 4. NETSCAPE2.0 Infinite Loop Application Extension
        ms.WriteByte(0x21); // Extension Introducer
        ms.WriteByte(0xFF); // Application Extension Label
        ms.WriteByte(0x0B); // Block Size (11)
        ms.Write(Encoding.ASCII.GetBytes("NETSCAPE2.0"));
        ms.WriteByte(0x03); // Sub-block size
        ms.WriteByte(0x01); // Loop sub-block ID
        WriteUInt16(ms, 0); // 0 = loop forever
        ms.WriteByte(0x00); // Block terminator

        // 5. Encode each frame with Graphic Control Extension + Image Descriptor + LZW stream
        byte[] indices = new byte[width * height];
        for (int f = 0; f < frames.Count; f++)
        {
            var frame = frames[f];
            if (frame.Width != width || frame.Height != height)
                throw new ArgumentException($"Frame {f} dimensions ({frame.Width}x{frame.Height}) do not match ({width}x{height}).");

            MapFrameToPalette(frame.RgbaPixels, indices, rgb555Lut, transparent);

            // Graphic Control Extension
            ms.WriteByte(0x21);
            ms.WriteByte(0xF9);
            ms.WriteByte(0x04);
            // Disposal method 2 (restore to background) when transparent prevents trails/ghosting; 1 (do not dispose) when opaque
            byte packedGce = transparent ? (byte)0x09 : (byte)0x04;
            ms.WriteByte(packedGce);
            WriteUInt16(ms, delayCs);
            ms.WriteByte(transparent ? (byte)TransparentIndex : (byte)0);
            ms.WriteByte(0x00);

            // Image Descriptor
            ms.WriteByte(0x2C);
            WriteUInt16(ms, 0); // Left
            WriteUInt16(ms, 0); // Top
            WriteUInt16(ms, (ushort)width);
            WriteUInt16(ms, (ushort)height);
            ms.WriteByte(0x00); // No Local Color Table, non-interlaced

            // LZW Minimum Code Size = 8 (for 256-entry palette)
            ms.WriteByte(8);
            WriteLzwCompressedData(ms, indices, minCodeSize: 8);
            ms.WriteByte(0x00); // End of LZW sub-blocks

            progressCallback?.Invoke((f + 1f) / frames.Count);
        }

        // 6. GIF Trailer
        ms.WriteByte(0x3B);
        return ms.ToArray();
    }

    public static void SaveToFile(
        string filePath,
        IReadOnlyList<GifFrameRgba> frames,
        int fps,
        bool transparent,
        Action<float>? progressCallback = null)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        byte[] bytes = EncodeToBytes(frames, fps, transparent, progressCallback);
        File.WriteAllBytes(filePath, bytes);
    }

    /// <summary>
    /// Locates ffmpeg on the system PATH if installed (for optional WebM / MP4 video export).
    /// </summary>
    public static string? FindFfmpegPath()
    {
        try
        {
            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrWhiteSpace(pathEnv))
                return null;

            string exeName = OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg";
            foreach (string rawDir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string dir = rawDir.Trim().Trim('"');
                if (string.IsNullOrEmpty(dir)) continue;
                string candidate = Path.Combine(dir, exeName);
                if (File.Exists(candidate))
                    return candidate;
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// Encodes a numbered PNG sequence directory (frame_0000.png ...) into WebM (VP9 + optional alpha) or MP4 (H.264) using ffmpeg.
    /// </summary>
    public static async Task<(bool Success, string Message)> EncodePngSequenceWithFfmpegAsync(
        string ffmpegPath,
        string pngDir,
        string outputPath,
        int fps,
        bool webm,
        bool transparent)
    {
        string inputPattern = Path.Combine(pngDir, "frame_%04d.png");
        var psi = new ProcessStartInfo
        {
            FileName = ffmpegPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        psi.ArgumentList.Add("-y");
        psi.ArgumentList.Add("-framerate");
        psi.ArgumentList.Add(Math.Clamp(fps, 1, 60).ToString());
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(inputPattern);

        if (webm)
        {
            psi.ArgumentList.Add("-c:v");
            psi.ArgumentList.Add("libvpx-vp9");
            psi.ArgumentList.Add("-pix_fmt");
            psi.ArgumentList.Add(transparent ? "yuva420p" : "yuv420p");
            psi.ArgumentList.Add("-b:v");
            psi.ArgumentList.Add("0");
            psi.ArgumentList.Add("-crf");
            psi.ArgumentList.Add("24");
            psi.ArgumentList.Add("-auto-alt-ref");
            psi.ArgumentList.Add("0");
        }
        else
        {
            // H.264 requires even width/height
            psi.ArgumentList.Add("-vf");
            psi.ArgumentList.Add("pad=ceil(iw/2)*2:ceil(ih/2)*2");
            psi.ArgumentList.Add("-c:v");
            psi.ArgumentList.Add("libx264");
            psi.ArgumentList.Add("-pix_fmt");
            psi.ArgumentList.Add("yuv420p");
            psi.ArgumentList.Add("-crf");
            psi.ArgumentList.Add("18");
            psi.ArgumentList.Add("-movflags");
            psi.ArgumentList.Add("+faststart");
        }

        psi.ArgumentList.Add(outputPath);

        try
        {
            using var proc = Process.Start(psi);
            if (proc is null)
                return (false, "Failed to launch ffmpeg.");

            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            if (proc.ExitCode != 0)
                return (false, $"ffmpeg exited with code {proc.ExitCode}: {stderr.Split('\n').LastOrDefault()}");

            return (true, outputPath);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static byte[] BuildMedianCutPalette(IReadOnlyList<GifFrameRgba> frames, int maxColors, bool transparent)
    {
        // Build 32x32x32 RGB555 histogram across all frames (sampled cleanly for speed)
        int[] hist = new int[32768];
        int frameStep = Math.Max(1, frames.Count / 16);

        for (int f = 0; f < frames.Count; f += frameStep)
        {
            byte[] px = frames[f].RgbaPixels;
            int pixelCount = px.Length / 4;
            int stride = Math.Max(1, pixelCount / 16000);
            for (int p = 0; p < pixelCount; p += stride)
            {
                int o = p * 4;
                if (transparent && px[o + 3] < 128)
                    continue;
                int key = ((px[o] >> 3) << 10) | ((px[o + 1] >> 3) << 5) | (px[o + 2] >> 3);
                hist[key]++;
            }
        }

        var entries = new List<(int Key, int Count)>(4096);
        for (int k = 0; k < 32768; k++)
        {
            if (hist[k] > 0)
                entries.Add((k, hist[k]));
        }

        byte[] palette = new byte[768];
        if (entries.Count == 0)
        {
            // Fallback grayscale ramp if all pixels are transparent
            for (int i = 0; i < 256; i++)
            {
                palette[i * 3] = (byte)i;
                palette[i * 3 + 1] = (byte)i;
                palette[i * 3 + 2] = (byte)i;
            }
            return palette;
        }

        var boxes = new List<ColorBox> { CreateBox(entries, 0, entries.Count) };

        while (boxes.Count < maxColors)
        {
            // Pick the box with the largest weighted color range (count > 1)
            int bestIdx = -1;
            long bestScore = -1;
            for (int i = 0; i < boxes.Count; i++)
            {
                var b = boxes[i];
                if (b.Count <= 1) continue;
                int maxRange = Math.Max(b.RMax - b.RMin, Math.Max(b.GMax - b.GMin, b.BMax - b.BMin));
                if (maxRange <= 0) continue;
                long score = (long)maxRange * b.PixelSum;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
                break;

            var box = boxes[bestIdx];
            int rRange = box.RMax - box.RMin;
            int gRange = box.GMax - box.GMin;
            int bRange = box.BMax - box.BMin;

            int axis = (gRange >= rRange && gRange >= bRange) ? 1 : (rRange >= bRange ? 0 : 2);
            entries.Sort(box.Start, box.Count, Comparer<(int Key, int Count)>.Create((a, b) =>
            {
                int va = axis == 0 ? ((a.Key >> 10) & 31) : axis == 1 ? ((a.Key >> 5) & 31) : (a.Key & 31);
                int vb = axis == 0 ? ((b.Key >> 10) & 31) : axis == 1 ? ((b.Key >> 5) & 31) : (b.Key & 31);
                return va.CompareTo(vb);
            }));

            long half = box.PixelSum / 2;
            long acc = 0;
            int split = box.Start + 1;
            for (int i = box.Start; i < box.Start + box.Count - 1; i++)
            {
                acc += entries[i].Count;
                if (acc >= half)
                {
                    split = i + 1;
                    break;
                }
            }

            var left = CreateBox(entries, box.Start, split - box.Start);
            var right = CreateBox(entries, split, box.Start + box.Count - split);
            boxes[bestIdx] = left;
            boxes.Add(right);
        }

        int palCount = Math.Min(boxes.Count, maxColors);
        for (int i = 0; i < palCount; i++)
        {
            var box = boxes[i];
            long rSum = 0, gSum = 0, bSum = 0, wSum = 0;
            for (int j = box.Start; j < box.Start + box.Count; j++)
            {
                int key = entries[j].Key;
                int w = entries[j].Count;
                int r = ((key >> 10) & 31) * 255 / 31;
                int g = ((key >> 5) & 31) * 255 / 31;
                int b = (key & 31) * 255 / 31;
                rSum += (long)r * w;
                gSum += (long)g * w;
                bSum += (long)b * w;
                wSum += w;
            }
            if (wSum > 0)
            {
                palette[i * 3] = (byte)Math.Clamp(rSum / wSum, 0, 255);
                palette[i * 3 + 1] = (byte)Math.Clamp(gSum / wSum, 0, 255);
                palette[i * 3 + 2] = (byte)Math.Clamp(bSum / wSum, 0, 255);
            }
        }

        return palette;
    }

    private readonly record struct ColorBox(
        int Start, int Count, long PixelSum,
        int RMin, int RMax, int GMin, int GMax, int BMin, int BMax);

    private static ColorBox CreateBox(List<(int Key, int Count)> entries, int start, int count)
    {
        int rMin = 31, rMax = 0, gMin = 31, gMax = 0, bMin = 31, bMax = 0;
        long sum = 0;
        for (int i = start; i < start + count; i++)
        {
            int k = entries[i].Key;
            int r = (k >> 10) & 31;
            int g = (k >> 5) & 31;
            int b = k & 31;
            if (r < rMin) rMin = r; if (r > rMax) rMax = r;
            if (g < gMin) gMin = g; if (g > gMax) gMax = g;
            if (b < bMin) bMin = b; if (b > bMax) bMax = b;
            sum += entries[i].Count;
        }
        return new ColorBox(start, count, sum, rMin, rMax, gMin, gMax, bMin, bMax);
    }

    private static byte[] BuildRgb555LookupTable(byte[] paletteRgb, int palCount)
    {
        // Fast O(1) lookup for every 5-bit RGB bucket across all frames
        byte[] lut = new byte[32768];
        int[] pr = new int[palCount];
        int[] pg = new int[palCount];
        int[] pb = new int[palCount];
        for (int i = 0; i < palCount; i++)
        {
            pr[i] = paletteRgb[i * 3];
            pg[i] = paletteRgb[i * 3 + 1];
            pb[i] = paletteRgb[i * 3 + 2];
        }

        for (int r5 = 0; r5 < 32; r5++)
        {
            int r = (r5 << 3) | (r5 >> 2);
            for (int g5 = 0; g5 < 32; g5++)
            {
                int g = (g5 << 3) | (g5 >> 2);
                int baseIdx = (r5 << 10) | (g5 << 5);
                for (int b5 = 0; b5 < 32; b5++)
                {
                    int b = (b5 << 3) | (b5 >> 2);
                    int best = 0;
                    int bestDist = int.MaxValue;
                    for (int i = 0; i < palCount; i++)
                    {
                        int dr = r - pr[i];
                        int dg = g - pg[i];
                        int db = b - pb[i];
                        // Perceptually weighted squared distance (green weighted slightly higher)
                        int d = dr * dr * 3 + dg * dg * 4 + db * db * 2;
                        if (d < bestDist)
                        {
                            bestDist = d;
                            best = i;
                            if (d == 0) break;
                        }
                    }
                    lut[baseIdx | b5] = (byte)best;
                }
            }
        }
        return lut;
    }

    private static void MapFrameToPalette(byte[] rgba, byte[] outIndices, byte[] rgb555Lut, bool transparent)
    {
        int count = outIndices.Length;
        for (int i = 0; i < count; i++)
        {
            int o = i * 4;
            if (transparent && rgba[o + 3] < 128)
            {
                outIndices[i] = TransparentIndex;
                continue;
            }
            int key = ((rgba[o] >> 3) << 10) | ((rgba[o + 1] >> 3) << 5) | (rgba[o + 2] >> 3);
            outIndices[i] = rgb555Lut[key];
        }
    }

    private static void WriteLzwCompressedData(Stream output, byte[] indices, int minCodeSize)
    {
        int clearCode = 1 << minCodeSize;
        int eoiCode = clearCode + 1;
        int nextCode = eoiCode + 1;
        int codeSize = minCodeSize + 1;
        int maxCodeForWidth = (1 << codeSize) - 1;

        // Open-addressed hash table (size 8192) for blazing-fast LZW string lookup with zero GC allocations per frame
        const int HashSize = 8192;
        const int HashMask = HashSize - 1;
        int[] hashKeys = new int[HashSize];
        short[] hashVals = new short[HashSize];
        Array.Fill(hashKeys, -1);

        byte[] blockBuf = new byte[255];
        int blockLen = 0;
        int bitBuf = 0;
        int bitCount = 0;

        void FlushBlock()
        {
            if (blockLen > 0)
            {
                output.WriteByte((byte)blockLen);
                output.Write(blockBuf, 0, blockLen);
                blockLen = 0;
            }
        }

        void EmitCode(int code)
        {
            bitBuf |= code << bitCount;
            bitCount += codeSize;
            while (bitCount >= 8)
            {
                blockBuf[blockLen++] = (byte)(bitBuf & 0xFF);
                bitBuf >>= 8;
                bitCount -= 8;
                if (blockLen == 255)
                    FlushBlock();
            }
        }

        EmitCode(clearCode);

        if (indices.Length > 0)
        {
            int prefix = indices[0];
            for (int i = 1; i < indices.Length; i++)
            {
                int k = indices[i];
                int key = (prefix << 8) | k;
                int slot = ((prefix << 5) ^ k) & HashMask;

                bool found = false;
                while (hashKeys[slot] != -1)
                {
                    if (hashKeys[slot] == key)
                    {
                        prefix = hashVals[slot];
                        found = true;
                        break;
                    }
                    slot = (slot + 1) & HashMask;
                }

                if (!found)
                {
                    EmitCode(prefix);

                    if (nextCode < 4096)
                    {
                        hashKeys[slot] = key;
                        hashVals[slot] = (short)nextCode;
                        nextCode++;
                        if (nextCode > maxCodeForWidth + 1 && codeSize < 12)
                        {
                            codeSize++;
                            maxCodeForWidth = (1 << codeSize) - 1;
                        }
                    }
                    else
                    {
                        EmitCode(clearCode);
                        Array.Fill(hashKeys, -1);
                        nextCode = eoiCode + 1;
                        codeSize = minCodeSize + 1;
                        maxCodeForWidth = (1 << codeSize) - 1;
                    }

                    prefix = k;
                }
            }

            EmitCode(prefix);
        }

        EmitCode(eoiCode);
        if (bitCount > 0)
        {
            blockBuf[blockLen++] = (byte)(bitBuf & 0xFF);
            bitCount = 0;
        }
        FlushBlock();
    }

    private static void WriteUInt16(Stream s, ushort val)
    {
        s.WriteByte((byte)(val & 0xFF));
        s.WriteByte((byte)((val >> 8) & 0xFF));
    }
}
