using Godot;
using XivViewer.Core.Models;

namespace XivViewer.Godot.Rendering;

public static class TextureBuilder
{
    public static ImageTexture? CreateTexture(DecodedTexture? decoded)
    {
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0 || decoded.RgbaData.Length == 0)
            return null;

        Image.Format format = decoded.PixelFormat switch
        {
            TexturePixelFormat.Bc7 => Image.Format.BptcRgba,
            TexturePixelFormat.Bc5 => Image.Format.RgtcRg,
            _ => Image.Format.Rgba8
        };

        var img = Image.CreateFromData(
            decoded.Width,
            decoded.Height,
            useMipmaps: decoded.HasMipmaps,
            format,
            decoded.RgbaData);

        if (img is null)
            return null;

        if (decoded.PixelFormat == TexturePixelFormat.Rgba8)
            img.GenerateMipmaps();

        return ImageTexture.CreateFromImage(img);
    }
}
