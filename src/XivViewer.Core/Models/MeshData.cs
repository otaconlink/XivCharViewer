using System.Numerics;

namespace XivViewer.Core.Models;

public readonly record struct BoneIndex4(int B0, int B1, int B2, int B3);

public enum TexturePixelFormat
{
    Rgba8 = 0,
    Bc5 = 1,
    Bc7 = 2
}

public sealed class DecodedTexture
{
    public required string SourcePath { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>
    /// Pixel buffer: RGBA8888 bytes when PixelFormat == Rgba8, or contiguous GPU block-compressed bytes (BC5 / BC7).
    /// </summary>
    public required byte[] RgbaData { get; init; }
    public TexturePixelFormat PixelFormat { get; init; } = TexturePixelFormat.Rgba8;
    public bool HasMipmaps { get; init; }
}

public sealed class DecodedMaterial
{
    public required string SourcePath { get; init; }
    public required string ShaderPackageName { get; init; }
    /// <summary>
    /// True when FFXIV MTRL ShaderFlags bit 0 (0x01 = HideBackfaces) is set (render with cull_back).
    /// </summary>
    public bool HideBackfaces { get; init; }
    /// <summary>
    /// True when FFXIV MTRL ShaderFlags bit 4 (0x10 = EnableTranslucency) is set.
    /// </summary>
    public bool EnableTranslucency { get; init; }
    public DecodedTexture? DiffuseTexture { get; init; }
    public DecodedTexture? NormalTexture { get; init; }
    public DecodedTexture? MaskTexture { get; init; }
    public DecodedTexture? IdTexture { get; init; }
    public ColorSetRow[]? ColorSetRows { get; init; }
    public List<string> TexturePaths { get; init; } = new();
}

public sealed class DecodedMesh
{
    public required int MeshIndex { get; init; }
    public required Vector3[] Positions { get; init; }
    public required Vector3[] Normals { get; init; }
    public required Vector2[] UV0 { get; init; }
    public Vector2[] UV1 { get; init; } = [];
    public Vector4[] Colors { get; init; } = [];
    public required int[] Indices { get; init; }
    public required string MaterialName { get; init; }
    public DecodedMaterial? Material { get; set; }

    /// <summary>
    /// Bone names mapped to the indices in <see cref="BoneIndices"/> for this mesh.
    /// </summary>
    public string[] BoneNames { get; init; } = [];
    public BoneIndex4[] BoneIndices { get; init; } = [];
    public Vector4[] BoneWeights { get; init; } = [];
}

public sealed class DecodedPart
{
    public required string PartSlot { get; init; }
    public required string ModelPath { get; init; }
    public int SourceRaceCode { get; init; }
    public EquipmentSlot? EquipmentSlot { get; init; }
    public RgbaColor? Dye1Color { get; set; }
    public RgbaColor? Dye2Color { get; set; }
    public List<DecodedMesh> Meshes { get; init; } = new();
}
