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

public sealed record WeaponVfxInfo(
    string SourcePath,
    ushort VfxId,
    Vector3 PrimaryColor,
    Vector3 SecondaryColor,
    float Intensity = 1.0f);

public sealed class DecodedPart
{
    public required string PartSlot { get; init; }
    public required string ModelPath { get; init; }
    public int SourceRaceCode { get; init; }
    public EquipmentSlot? EquipmentSlot { get; init; }
    public bool UseGearShader { get; set; }
    public bool IsWeaponPart { get; set; }
    public bool IsSheathedWeapon { get; set; }
    public bool HideWeaponWhenSheathed { get; set; }
    public bool WeaponAlwaysSheathed { get; set; }
    public WeaponVfxInfo? WeaponVfx { get; set; }
    public WeaponVfxInfo? DrawnWeaponVfx { get; set; }
    public XivSkeleton? WeaponSkeleton { get; set; }
    public ushort WeaponModelId { get; set; }
    public ushort WeaponBodyId { get; set; }
    public ushort FallbackWeaponModelId { get; set; }
    public RgbaColor? Dye1Color { get; set; }
    public RgbaColor? Dye2Color { get; set; }

    /// <summary>
    /// Optional human skeleton bone name to rigidly mount this part onto (used for Weapons and Fashion Accessories).
    /// When null, the part is skinned directly to the character's main Skeleton3D.
    /// </summary>
    public string? AttachBoneName { get; set; }
    public Vector3 AttachLocalPosition { get; set; } = Vector3.Zero;
    public Quaternion AttachLocalRotation { get; set; } = Quaternion.Identity;
    public Vector3 AttachLocalScale { get; set; } = Vector3.One;

    // Companion Drawn/Sheathed attachment transforms so draw/sheathe animations can hand off smoothly mid-clip
    public string? DrawnAttachBoneName { get; set; }
    public Vector3 DrawnAttachLocalPosition { get; set; } = Vector3.Zero;
    public Quaternion DrawnAttachLocalRotation { get; set; } = Quaternion.Identity;
    public Vector3 DrawnAttachLocalScale { get; set; } = Vector3.One;

    public string? SheathedAttachBoneName { get; set; }
    public Vector3 SheathedAttachLocalPosition { get; set; } = Vector3.Zero;
    public Quaternion SheathedAttachLocalRotation { get; set; } = Quaternion.Identity;
    public Vector3 SheathedAttachLocalScale { get; set; } = Vector3.One;

    public List<DecodedMesh> Meshes { get; init; } = new();
}
