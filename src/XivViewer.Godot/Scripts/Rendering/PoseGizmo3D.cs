using Godot;
using XivViewer.Core.Models;

namespace XivViewer.Godot.Rendering;

/// <summary>
/// Interactive 3D Bone Selection &amp; Rotation Ring Gizmo rendered directly in the 3D studio viewport.
/// - Click any glowing bone joint dot to select that bone (syncs Pose Editor dropdown &amp; sliders).
/// - Drag the Red (X), Green (Y), or Blue (Z) rotation rings to pose the selected bone directly in 3D.
/// - Always hidden automatically during photo capture, Glamour Card, Turnaround Sheet, Turntable, and Wardrobe thumbnails.
/// </summary>
public sealed partial class PoseGizmo3D : Node3D
{
    public event Action<string>? BoneSelected;
    public event Action? DragStarted;
    public event Action<string, Vector3>? BoneEulerDragged;
    public event Action? DragEnded;

    private static readonly string[] GizmoBoneNames =
    [
        "j_kao", "j_kubi",
        "j_sebo_c", "j_sebo_b", "j_sebo_a", "j_kosi", "n_hara",
        "j_sako_l", "j_ude_a_l", "j_ude_b_l", "j_te_l",
        "j_sako_r", "j_ude_a_r", "j_ude_b_r", "j_te_r",
        "j_asi_a_l", "j_asi_b_l", "j_asi_c_l",
        "j_asi_a_r", "j_asi_b_r", "j_asi_c_r",
        "n_sippo_a", "n_sippo_b", "n_sippo_c"
    ];

    private Skeleton3D? _skel3D;
    private XivSkeleton? _xivSkel;
    private PoseController? _poseController;
    private string _selectedBone = "j_kao";
    private bool _enabled;

    private readonly Dictionary<string, (int BoneIdx, MeshInstance3D Dot, StandardMaterial3D Mat)> _jointDots = new(StringComparer.Ordinal);
    private readonly Node3D _ringRoot;
    private readonly MeshInstance3D[] _ringMeshes = new MeshInstance3D[3];
    private readonly StandardMaterial3D[] _ringMats = new StandardMaterial3D[3];
    private static readonly Color[] AxisColors =
    [
        new Color(0.98f, 0.36f, 0.36f, 0.92f), // X Red
        new Color(0.38f, 0.94f, 0.48f, 0.92f), // Y Green
        new Color(0.42f, 0.72f, 1.00f, 0.92f)  // Z Blue
    ];

    private float _currentRingRadius = 0.13f;
    private int _hoveredAxis = -1;
    private string? _hoveredJoint;
    private int _draggingAxis = -1;
    private Vector3 _dragPivotWorld;
    private Vector3 _dragAxisWorld;
    private Vector3 _dragStartRadial;
    private Vector3 _dragStartEuler;

    public bool IsEnabled => _enabled;
    public bool IsDragging => _draggingAxis >= 0;

    public PoseGizmo3D()
    {
        Name = "PoseGizmo3D";
        Visible = false;

        _ringRoot = new Node3D { Name = "RotationRings", Visible = false };
        AddChild(_ringRoot);

        for (int a = 0; a < 3; a++)
        {
            var mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                NoDepthTest = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = AxisColors[a],
                RenderPriority = 12
            };
            var torus = new TorusMesh
            {
                InnerRadius = 0.94f,
                OuterRadius = 1.00f,
                Rings = 40,
                RingSegments = 8
            };
            var mi = new MeshInstance3D
            {
                Name = $"Ring_{a}",
                Mesh = torus,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            // TorusMesh lies in the XZ plane (normal = +Y):
            // Axis 0 (X): rotate 90° around Z so normal = +X
            // Axis 1 (Y): identity (normal = +Y)
            // Axis 2 (Z): rotate 90° around X so normal = +Z
            if (a == 0) mi.RotationDegrees = new Vector3(0f, 0f, 90f);
            else if (a == 2) mi.RotationDegrees = new Vector3(90f, 0f, 0f);
            mi.SetSurfaceOverrideMaterial(0, mat);
            _ringRoot.AddChild(mi);
            _ringMeshes[a] = mi;
            _ringMats[a] = mat;
        }
    }

    public void Bind(Skeleton3D? skel3D, XivSkeleton? xivSkel, PoseController? poseController)
    {
        _skel3D = skel3D;
        _xivSkel = xivSkel;
        _poseController = poseController;
        _draggingAxis = -1;
        RebuildJointDots();
        UpdateVisuals();
    }

    public void SetGizmoEnabled(bool enabled)
    {
        _enabled = enabled;
        if (!enabled)
            _draggingAxis = -1;
        Visible = enabled && _skel3D is not null && GodotObject.IsInstanceValid(_skel3D);
        UpdateVisuals();
    }

    public void SetSelectedBone(string? boneName)
    {
        if (!string.IsNullOrEmpty(boneName))
            _selectedBone = boneName;
        UpdateVisuals();
    }

    public override void _Process(double delta)
    {
        if (!_enabled || !Visible)
            return;
        UpdateVisuals();
    }

    /// <summary>
    /// Processes SubViewportContainer mouse input before OrbitalCamera.
    /// Returns true when the Gizmo consumed the click/drag (so camera orbit stays locked while rotating a bone!).
    /// </summary>
    public bool HandleViewportInput(InputEvent @event, Camera3D? cam, Control viewportControl, SubViewport subViewport)
    {
        if (!_enabled || !Visible || cam is null || _skel3D is null || !GodotObject.IsInstanceValid(_skel3D) || _xivSkel is null)
            return false;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Device != -1)
        {
            Vector2 vpPos = MapControlToViewport(mb.Position, viewportControl, subViewport);

            if (mb.Pressed)
            {
                // 1. Prioritize grabbing one of the 3 rotation rings around the selected bone
                int hitAxis = HitTestRotationRings(vpPos, cam, out Vector3 hitRadial);
                if (hitAxis >= 0)
                {
                    _draggingAxis = hitAxis;
                    _dragPivotWorld = _ringRoot.GlobalPosition;
                    _dragAxisWorld = GetAxisWorldVector(hitAxis);
                    _dragStartRadial = hitRadial;
                    _dragStartEuler = _poseController?.GetManualBoneEuler(_selectedBone) ?? Vector3.Zero;
                    DragStarted?.Invoke();
                    UpdateRingColors();
                    return true;
                }

                // 2. Otherwise check clicking any visible bone joint dot
                string? hitBone = HitTestJointDots(vpPos, cam);
                if (hitBone is not null)
                {
                    _selectedBone = hitBone;
                    BoneSelected?.Invoke(hitBone);
                    UpdateVisuals();
                    return true;
                }
            }
            else if (_draggingAxis >= 0)
            {
                _draggingAxis = -1;
                DragEnded?.Invoke();
                UpdateRingColors();
                return true;
            }
        }
        else if (@event is InputEventMouseMotion mm && mm.Device != -1)
        {
            Vector2 vpPos = MapControlToViewport(mm.Position, viewportControl, subViewport);

            if (_draggingAxis >= 0)
            {
                if (TryIntersectAxisPlane(vpPos, cam, _dragPivotWorld, _dragAxisWorld, out Vector3 hitPt))
                {
                    Vector3 curRadial = (hitPt - _dragPivotWorld);
                    if (curRadial.LengthSquared() > 1e-6f)
                    {
                        curRadial = curRadial.Normalized();
                        float sinA = _dragAxisWorld.Dot(_dragStartRadial.Cross(curRadial));
                        float cosA = Mathf.Clamp(_dragStartRadial.Dot(curRadial), -1f, 1f);
                        float deltaDeg = Mathf.RadToDeg(Mathf.Atan2(sinA, cosA));

                        var nextEuler = _dragStartEuler;
                        if (_draggingAxis == 0) nextEuler.X = WrapClamp180(_dragStartEuler.X + deltaDeg);
                        else if (_draggingAxis == 1) nextEuler.Y = WrapClamp180(_dragStartEuler.Y + deltaDeg);
                        else nextEuler.Z = WrapClamp180(_dragStartEuler.Z + deltaDeg);

                        BoneEulerDragged?.Invoke(_selectedBone, nextEuler);
                    }
                }
                return true;
            }

            // Passive hover highlight (never blocks camera orbit)
            int prevHoverAxis = _hoveredAxis;
            string? prevHoverJoint = _hoveredJoint;
            _hoveredAxis = HitTestRotationRings(vpPos, cam, out _);
            _hoveredJoint = _hoveredAxis < 0 ? HitTestJointDots(vpPos, cam) : null;
            if (_hoveredAxis != prevHoverAxis || _hoveredJoint != prevHoverJoint)
                UpdateRingColors();
        }

        return false;
    }

    private void RebuildJointDots()
    {
        foreach (var (_, (_, dot, _)) in _jointDots)
        {
            if (GodotObject.IsInstanceValid(dot))
                dot.QueueFree();
        }
        _jointDots.Clear();

        if (_skel3D is null || _xivSkel is null)
            return;

        var sphere = new SphereMesh { Radius = 0.017f, Height = 0.034f, RadialSegments = 12, Rings = 6 };
        foreach (string boneName in GizmoBoneNames)
        {
            int idx = _xivSkel.FindBone(boneName);
            if (idx < 0) continue;

            var mat = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                NoDepthTest = true,
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                AlbedoColor = new Color(0.92f, 0.78f, 0.46f, 0.84f),
                RenderPriority = 11
            };
            var mi = new MeshInstance3D
            {
                Name = $"Joint_{boneName}",
                Mesh = sphere,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            mi.SetSurfaceOverrideMaterial(0, mat);
            AddChild(mi);
            _jointDots[boneName] = (idx, mi, mat);
        }
    }

    private void UpdateVisuals()
    {
        if (!_enabled || _skel3D is null || !GodotObject.IsInstanceValid(_skel3D) || _xivSkel is null)
        {
            Visible = false;
            return;
        }

        Visible = true;
        foreach (var (name, (idx, dot, mat)) in _jointDots)
        {
            var g = _skel3D.GetBoneGlobalPose(idx);
            dot.GlobalPosition = _skel3D.ToGlobal(g.Origin);
            bool selected = name == _selectedBone;
            bool hovered = name == _hoveredJoint;
            dot.Scale = Vector3.One * (selected ? 1.45f : (hovered ? 1.25f : 1.0f));
            mat.AlbedoColor = selected
                ? new Color(0.45f, 0.92f, 1.0f, 1.0f)
                : (hovered ? new Color(1.0f, 0.94f, 0.70f, 0.98f) : new Color(0.90f, 0.75f, 0.42f, 0.78f));
        }

        int selIdx = _xivSkel.FindBone(_selectedBone);
        if (selIdx >= 0)
        {
            var g = _skel3D.GetBoneGlobalPose(selIdx);
            _ringRoot.Visible = true;
            _ringRoot.GlobalPosition = _skel3D.ToGlobal(g.Origin);

            // Align rings to the bone's actual live world basis so X/Y/Z match the manual rotation sliders
            var worldBasis = (_skel3D.GlobalTransform.Basis * g.Basis).Orthonormalized();
            _currentRingRadius = (_selectedBone.Contains("kao") || _selectedBone.Contains("kubi") ||
                                  _selectedBone.Contains("te_") || _selectedBone.Contains("sippo") ||
                                  _selectedBone.Contains("j_f_"))
                ? 0.095f
                : 0.135f;
            _ringRoot.GlobalBasis = worldBasis.Scaled(Vector3.One * _currentRingRadius);
            UpdateRingColors();
        }
        else
        {
            _ringRoot.Visible = false;
        }
    }

    private void UpdateRingColors()
    {
        for (int a = 0; a < 3; a++)
        {
            bool active = _draggingAxis == a;
            bool hovered = _draggingAxis < 0 && _hoveredAxis == a;
            Color c = AxisColors[a];
            if (active)
                _ringMats[a].AlbedoColor = Colors.White;
            else if (hovered)
                _ringMats[a].AlbedoColor = c.Lightened(0.35f) with { A = 1.0f };
            else
                _ringMats[a].AlbedoColor = _draggingAxis >= 0 ? (c with { A = 0.25f }) : c;
        }
    }

    private Vector3 GetAxisWorldVector(int axis)
    {
        var b = _ringRoot.GlobalBasis.Orthonormalized();
        return axis switch
        {
            0 => b.X.Normalized(),
            1 => b.Y.Normalized(),
            _ => b.Z.Normalized()
        };
    }

    private int HitTestRotationRings(Vector2 vpPos, Camera3D cam, out Vector3 bestRadial)
    {
        bestRadial = Vector3.Right;
        if (!_ringRoot.Visible)
            return -1;

        Vector3 pivot = _ringRoot.GlobalPosition;
        int bestAxis = -1;
        float bestErr = float.MaxValue;
        float minR = _currentRingRadius * 0.72f;
        float maxR = _currentRingRadius * 1.28f;

        for (int a = 0; a < 3; a++)
        {
            Vector3 axisVec = GetAxisWorldVector(a);
            if (!TryIntersectAxisPlane(vpPos, cam, pivot, axisVec, out Vector3 hitPt))
                continue;

            Vector3 diff = hitPt - pivot;
            float dist = diff.Length();
            if (dist < minR || dist > maxR)
                continue;

            float err = Mathf.Abs(dist - _currentRingRadius);
            if (err < bestErr)
            {
                bestErr = err;
                bestAxis = a;
                bestRadial = diff.Normalized();
            }
        }

        return bestAxis;
    }

    private string? HitTestJointDots(Vector2 vpPos, Camera3D cam)
    {
        string? bestBone = null;
        float bestDistPx = 16f;
        foreach (var (name, (_, dot, _)) in _jointDots)
        {
            Vector3 wp = dot.GlobalPosition;
            if (cam.IsPositionBehind(wp)) continue;
            Vector2 sp = cam.UnprojectPosition(wp);
            float d = sp.DistanceTo(vpPos);
            if (d < bestDistPx)
            {
                bestDistPx = d;
                bestBone = name;
            }
        }
        return bestBone;
    }

    private static bool TryIntersectAxisPlane(Vector2 vpPos, Camera3D cam, Vector3 pivot, Vector3 normal, out Vector3 hitPt)
    {
        hitPt = Vector3.Zero;
        Vector3 rayOrigin = cam.ProjectRayOrigin(vpPos);
        Vector3 rayDir = cam.ProjectRayNormal(vpPos);
        float denom = rayDir.Dot(normal);
        if (Mathf.Abs(denom) < 0.08f)
            return false;
        float t = (pivot - rayOrigin).Dot(normal) / denom;
        if (t <= 0.01f)
            return false;
        hitPt = rayOrigin + rayDir * t;
        return true;
    }

    private static Vector2 MapControlToViewport(Vector2 localPos, Control ctrl, SubViewport vp)
    {
        Vector2 cSize = ctrl.Size;
        Vector2 vSize = vp.GetVisibleRect().Size;
        if (cSize.X > 1f && cSize.Y > 1f)
            return new Vector2(localPos.X * (vSize.X / cSize.X), localPos.Y * (vSize.Y / cSize.Y));
        return localPos;
    }

    private static float WrapClamp180(float deg)
    {
        while (deg > 180f) deg -= 360f;
        while (deg < -180f) deg += 360f;
        return Mathf.Clamp(deg, -180f, 180f);
    }
}
