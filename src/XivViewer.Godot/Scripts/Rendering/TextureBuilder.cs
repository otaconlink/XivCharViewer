using Godot;
using XivViewer.Core.Models;

namespace XivViewer.Godot.Rendering;

public static class TextureBuilder
{
    public static ImageTexture? CreateTexture(DecodedTexture? decoded)
    {
        if (decoded is null || decoded.Width <= 0 || decoded.Height <= 0 || decoded.RgbaData.Length == 0)
            return null;

        var img = Image.CreateFromData(
            decoded.Width,
            decoded.Height,
            useMipmaps: false,
            Image.Format.Rgba8,
            decoded.RgbaData);

        img.GenerateMipmaps();
        return ImageTexture.CreateFromImage(img);
    }
}
