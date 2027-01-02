using System.Numerics;

namespace XivViewer.Core.Services;

/// <summary>
/// Bounded immutable Undo/Redo history stack (Ctrl+Z / Ctrl+Y) and L⇄R mirroring helpers
/// for the Manual Bone Pose Editor.
/// </summary>
public sealed class PoseUndoHistory
{
    private readonly int _maxDepth;
    private readonly List<Dictionary<string, Vector3>> _undoStack = new();
    private readonly List<Dictionary<string, Vector3>> _redoStack = new();

    public PoseUndoHistory(int maxDepth = 50)
    {
        _maxDepth = Math.Max(4, maxDepth);
    }

    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;

    public void Clear()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }

    /// <summary>
    /// Saves the state BEFORE a pose edit so it can be restored via Undo.
    /// Clears the Redo stack because a new edit branch has started.
    /// </summary>
    public void RecordBeforeChange(IReadOnlyDictionary<string, Vector3> previousState)
    {
        var snap = CloneMap(previousState);
        if (_undoStack.Count > 0 && MapsEqual(_undoStack[^1], snap))
            return;

        _undoStack.Add(snap);
        if (_undoStack.Count > _maxDepth)
            _undoStack.RemoveAt(0);
        _redoStack.Clear();
    }

    public Dictionary<string, Vector3>? Undo(IReadOnlyDictionary<string, Vector3> currentState)
    {
        if (_undoStack.Count == 0)
            return null;

        _redoStack.Add(CloneMap(currentState));
        if (_redoStack.Count > _maxDepth)
            _redoStack.RemoveAt(0);

        var prev = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        return CloneMap(prev);
    }

    public Dictionary<string, Vector3>? Redo(IReadOnlyDictionary<string, Vector3> currentState)
    {
        if (_redoStack.Count == 0)
            return null;

        _undoStack.Add(CloneMap(currentState));
        if (_undoStack.Count > _maxDepth)
            _undoStack.RemoveAt(0);

        var next = _redoStack[^1];
        _redoStack.RemoveAt(_redoStack.Count - 1);
        return CloneMap(next);
    }

    /// <summary>
    /// Resolves the twin left/right FFXIV bone name (e.g. j_ude_a_l &lt;-&gt; j_ude_a_r), or null for center bones.
    /// </summary>
    public static string? GetTwinBoneName(string boneName)
    {
        if (string.IsNullOrEmpty(boneName))
            return null;
        if (boneName.EndsWith("_l", StringComparison.Ordinal))
            return boneName[..^2] + "_r";
        if (boneName.EndsWith("_r", StringComparison.Ordinal))
            return boneName[..^2] + "_l";
        return null;
    }

    /// <summary>
    /// Mirrors an Euler rotation (degrees) across the character's sagittal plane (X=Left/Right).
    /// Flipping yaw (Y) and roll (Z) preserves pitch (X) symmetrically across left/right limbs and center bones.
    /// </summary>
    public static Vector3 MirrorEulerDegrees(Vector3 eulerDeg) => new(eulerDeg.X, -eulerDeg.Y, -eulerDeg.Z);

    /// <summary>
    /// Copies the selected bone's rotation mirrored onto its opposite _l/_r twin.
    /// Returns the twin bone name if mirrored, or null if the bone has no twin.
    /// </summary>
    public static string? MirrorSingleBone(IDictionary<string, Vector3> pose, string sourceBone)
    {
        string? twin = GetTwinBoneName(sourceBone);
        if (twin is null)
            return null;

        if (pose.TryGetValue(sourceBone, out var src) && src.LengthSquared() >= 0.0001f)
            pose[twin] = MirrorEulerDegrees(src);
        else
            pose.Remove(twin);

        return twin;
    }

    /// <summary>
    /// Mirrors the entire manual bone pose across L⇄R: swaps every _l/_r pair with mirrored Euler angles,
    /// and mirrors the lateral Y/Z rotation of centerline bones (j_kao, j_kubi, j_sebo_*, j_kosi, n_hara, n_sippo_*).
    /// </summary>
    public static Dictionary<string, Vector3> MirrorEntirePose(IReadOnlyDictionary<string, Vector3> source)
    {
        var mirrored = new Dictionary<string, Vector3>(StringComparer.Ordinal);
        foreach (var (bone, euler) in source)
        {
            if (euler.LengthSquared() < 0.0001f)
                continue;

            string? twin = GetTwinBoneName(bone);
            string targetBone = twin ?? bone;
            mirrored[targetBone] = MirrorEulerDegrees(euler);
        }
        return mirrored;
    }

    public static Dictionary<string, Vector3> CloneMap(IReadOnlyDictionary<string, Vector3> src)
    {
        var copy = new Dictionary<string, Vector3>(src.Count, StringComparer.Ordinal);
        foreach (var (k, v) in src)
        {
            if (v.LengthSquared() >= 0.0001f)
                copy[k] = v;
        }
        return copy;
    }

    private static bool MapsEqual(IReadOnlyDictionary<string, Vector3> a, IReadOnlyDictionary<string, Vector3> b)
    {
        if (a.Count != b.Count) return false;
        foreach (var (k, va) in a)
        {
            if (!b.TryGetValue(k, out var vb) || Vector3.DistanceSquared(va, vb) > 1e-4f)
                return false;
        }
        return true;
    }
}
