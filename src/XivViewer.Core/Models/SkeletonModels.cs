using System.Numerics;

namespace XivViewer.Core.Models;

public sealed record XivBone(
    int Index,
    string Name,
    int ParentIndex,
    Vector3 LocalPos,
    Quaternion LocalRot,
    Vector3 LocalScale);

public sealed class XivSkeleton
{
    public required int RaceCode { get; init; }
    public int FaceSkeletonId { get; init; }
    public required List<XivBone> Bones { get; init; }
    public Dictionary<string, int> BoneIndexByName { get; } = new(StringComparer.Ordinal);

    public int FindBone(string name)
        => BoneIndexByName.TryGetValue(name, out int idx) ? idx : -1;

    /// <summary>
    /// Computes model-space bind pose matrices (global rest transforms) for every bone.
    /// </summary>
    public Matrix4x4[] ComputeGlobalRestMatrices()
    {
        var globals = new Matrix4x4[Bones.Count];
        for (int i = 0; i < Bones.Count; i++)
        {
            var b = Bones[i];
            var local = Matrix4x4.CreateScale(b.LocalScale)
                      * Matrix4x4.CreateFromQuaternion(b.LocalRot)
                      * Matrix4x4.CreateTranslation(b.LocalPos);

            globals[i] = b.ParentIndex >= 0 && b.ParentIndex < i
                ? local * globals[b.ParentIndex]
                : local;
        }
        return globals;
    }
}

public enum EmoteGroup
{
    Social = 0,
    Reactions = 1,
    Dances = 2,
    Poses = 3,
    Combat = 4,
    CombatSkills = 5,
    Special = 6
}

public static class EmoteGroupExtensions
{
    public static string ToLocalizedName(this EmoteGroup group) => group switch
    {
        EmoteGroup.Social => Services.L.T("anim.grp.social"),
        EmoteGroup.Reactions => Services.L.T("anim.grp.reactions"),
        EmoteGroup.Dances => Services.L.T("anim.grp.dances"),
        EmoteGroup.Poses => Services.L.T("anim.grp.poses"),
        EmoteGroup.Combat => Services.L.T("anim.grp.combat"),
        EmoteGroup.CombatSkills => Services.L.T("anim.grp.combat_skills"),
        EmoteGroup.Special => Services.L.T("anim.grp.special"),
        _ => group.ToString()
    };
}

public enum SkillVfxStyle
{
    None = 0,
    Slash = 1,
    MagicCast = 2,
    AbilityBurst = 3,
    LimitBreak = 4,
    EmoteVfx = 5
}

public sealed record AvfxDecodedMesh(
    Vector3[] Positions,
    Vector3[] Normals,
    Vector2[] UVs,
    int[] Indices);

public sealed record AvfxBindPoint(
    int BindPointId,
    string BoneName,
    Vector3 LocalOffset,
    float Scale);

public enum IdleStance
{
    Standing = 0,
    SitChair = 1,
    SitGround = 2,
    LieDown = 3
}

public sealed record ChangePoseOption(
    int Index,
    string Label,
    string? StartPapPath,
    string LoopPapPath,
    string? ClipName = null);

public sealed record EmotePropSpec(
    ushort WeaponId,
    ushort BodyId,
    ushort VariantId,
    string AttachBoneName);

public sealed record FacialCue(
    float StartTime,
    float Duration,
    string ClipName,
    bool IsMotionClip);

public sealed record SkillVfxInfo(
    SkillVfxStyle Style,
    Vector3 PrimaryColor,
    Vector3 SecondaryColor,
    Vector3 AccentColor,
    float Intensity,
    string[] SourceAvfxPaths,
    DecodedTexture? CircleTexture = null,
    DecodedTexture? StreamTexture = null,
    DecodedTexture? ParticleTexture = null,
    List<AvfxDecodedMesh>? Models = null,
    List<AvfxBindPoint>? BindPoints = null,
    DecodedTexture? FlareTexture = null);

public sealed record EmoteInfo(
    uint EmoteId,
    string Name,
    uint IconId,
    string TimelineKey,
    string PapPath,
    EmoteGroup Group = EmoteGroup.Special,
    uint RawCategoryId = 1,
    bool KeepWeaponsVisible = false,
    bool RequiresWeapon = false,
    bool UsesWeaponFolder = false,
    string? JobAbbreviation = null,
    uint WeaponTimelineId = 0,
    string? TmbKey = null,
    string? ActionVfxName = null,
    string? CastVfxName = null,
    string? SlashCommand = null,
    string? SearchCommands = null,
    string? StartTimelineKey = null,
    string? StartPapPath = null);

public sealed class BoneAnimationTrack
{
    public required string BoneName { get; init; }
    public required bool HasPosition { get; init; }
    public required bool HasRotation { get; init; }
    public required bool HasScale { get; init; }
    public required Vector3[] Positions { get; init; }
    public required Quaternion[] Rotations { get; init; }
    public required Vector3[] Scales { get; init; }
}

public sealed record FacialExpressionInfo(
    uint EmoteId,
    string Name,
    uint IconId,
    string ClipKey);

public sealed class DecodedAnimation
{
    public required string Name { get; init; }
    public required float Duration { get; init; }
    public required int NumFrames { get; init; }
    public required int SourceRaceCode { get; init; }
    public bool IsAdditive { get; init; }
    public List<string> LinkedFacialClips { get; init; } = new();
    public List<FacialCue> FacialCues { get; init; } = new();
    public List<string> EmbeddedAvfxPaths { get; init; } = new();
    public List<EmotePropSpec> EmoteProps { get; init; } = new();
    public Dictionary<string, BoneAnimationTrack> Tracks { get; } = new(StringComparer.Ordinal);
}
