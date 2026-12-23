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

public sealed record EmoteInfo(
    uint EmoteId,
    string Name,
    uint IconId,
    string TimelineKey,
    string PapPath);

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
    public Dictionary<string, BoneAnimationTrack> Tracks { get; } = new(StringComparer.Ordinal);
}
