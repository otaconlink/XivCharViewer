using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.Rendering;

public readonly record struct WeaponRigHandle(
    Skeleton3D Skeleton3D,
    XivSkeleton XivSkeleton,
    ushort WeaponModelId,
    ushort WeaponBodyId,
    ushort FallbackWeaponModelId,
    bool IsSheathed,
    string PartSlot);

public readonly record struct AssembleStats(
    int Meshes,
    int Vertices,
    int Triangles,
    float TotalHeight,
    float FaceCenterY,
    Skeleton3D? Skeleton3D);

public sealed class CharacterAssembler
{
    private sealed class WeaponAttachmentHandle
    {
        public required BoneAttachment3D BoneAttachment { get; init; }
        public required Node3D OffsetNode { get; init; }
        public required string DrawnBone { get; init; }
        public required Vector3 DrawnPos { get; init; }
        public required Quaternion DrawnRot { get; init; }
        public required Vector3 DrawnScale { get; init; }
        public required string SheathedBone { get; init; }
        public required Vector3 SheathedPos { get; init; }
        public required Quaternion SheathedRot { get; init; }
        public required Vector3 SheathedScale { get; init; }
        public bool HideWhenSheathed { get; init; }
        public bool AlwaysSheathed { get; init; }
        public bool HasVfx { get; init; }
        public bool IsCurrentlySheathed { get; set; }
        public List<Node3D> VfxNodes { get; } = new();
        public List<ShaderMaterial> GearMaterials { get; } = new();
    }

    private readonly Node3D _characterRoot;
    private readonly Shader? _skinShader;
    private readonly Shader? _hairShader;
    private readonly Shader? _hair2SidedShader;
    private readonly Shader? _hairAlphaShader;
    private readonly Shader? _eyeShader;
    private readonly Shader? _gearShader;
    private readonly Shader? _gear2SidedShader;
    private readonly Shader? _tattooShader;
    private readonly Shader? _vfxScrollShader;
    private readonly List<ShaderMaterial> _headGearMaterials = new();
    private readonly List<Node3D> _weaponNodes = new();
    private readonly List<WeaponAttachmentHandle> _weaponAttachments = new();
    private readonly List<WeaponRigHandle> _weaponRigs = new();
    private readonly List<Node3D> _emotePropNodes = new();
    private readonly List<(MeshInstance3D Mesh, ShaderMaterial Mat)> _skillVfxModels = new();
    private readonly List<(Node3D Root, MeshInstance3D Core, MeshInstance3D Flare, StandardMaterial3D CoreMat, StandardMaterial3D FlareMat, OmniLight3D Light, float BaseScale, float BaseEnergy)> _skillVfxOrbs = new();
    private Skeleton3D? _currentSkeleton3D;
    private bool _weaponsHiddenByEmote;
    private Node3D? _skillVfxNode;
    private Node3D? _skillVfxHandNode;
    private ShaderMaterial? _skillVfxCircleMat;
    private ShaderMaterial? _skillVfxInnerCircleMat;
    private ShaderMaterial? _skillVfxStreamMat;
    private MeshInstance3D? _skillVfxCircle;
    private MeshInstance3D? _skillVfxInnerCircle;
    private MeshInstance3D? _skillVfxStream;
    private OmniLight3D? _skillVfxLight;
    private float _skillVfxBaseEnergy = 1.0f;
    private SkillVfxStyle _skillVfxStyle = SkillVfxStyle.None;
    private static ImageTexture? _softGlowParticleTex;

    public IReadOnlyList<WeaponRigHandle> WeaponRigs => _weaponRigs;
    public bool HasWeaponAttachments => _weaponAttachments.Count > 0;

    public CharacterAssembler(Node3D characterRoot)
    {
        _characterRoot = characterRoot;
        _skinShader = GD.Load<Shader>("res://Shaders/ffxiv_skin.gdshader");
        _hairShader = GD.Load<Shader>("res://Shaders/ffxiv_hair.gdshader");
        _hair2SidedShader = GD.Load<Shader>("res://Shaders/ffxiv_hair_2sided.gdshader");
        _hairAlphaShader = GD.Load<Shader>("res://Shaders/ffxiv_hair_alpha.gdshader");
        _eyeShader = GD.Load<Shader>("res://Shaders/ffxiv_eye.gdshader");
        _gearShader = GD.Load<Shader>("res://Shaders/ffxiv_gear.gdshader");
        _gear2SidedShader = GD.Load<Shader>("res://Shaders/ffxiv_gear_2sided.gdshader");
        _tattooShader = GD.Load<Shader>("res://Shaders/ffxiv_tattoo.gdshader");
        _vfxScrollShader = GD.Load<Shader>("res://Shaders/ffxiv_vfx_scroll.gdshader");
    }

    public AssembleStats Assemble(
        List<DecodedPart> parts,
        CharacterState state,
        XivSkeleton? skeleton = null,
        DecodedTexture? facePaintDecal = null,
        float heightScale = 1.0f)
    {
        foreach (Node child in _characterRoot.GetChildren())
            child.QueueFree();
        _headGearMaterials.Clear();
        _weaponNodes.Clear();
        _weaponAttachments.Clear();
        _weaponRigs.Clear();
        _emotePropNodes.Clear();
        _skillVfxModels.Clear();
        _currentSkeleton3D = null;
        _skillVfxNode = null;
        _skillVfxHandNode = null;
        _skillVfxCircleMat = null;
        _skillVfxInnerCircleMat = null;
        _skillVfxStreamMat = null;
        _skillVfxCircle = null;
        _skillVfxInnerCircle = null;
        _skillVfxStream = null;
        _skillVfxLight = null;

        _characterRoot.Scale = Vector3.One * Mathf.Clamp(heightScale, 0.70f, 1.35f);
        var facePaintTex = TextureBuilder.CreateTexture(facePaintDecal);

        // Build Godot Skeleton3D from the character's official .sklb skeleton
        Skeleton3D? skel3D = null;
        Node3D meshParent = _characterRoot;

        if (skeleton is not null && skeleton.Bones.Count > 0)
        {
            skel3D = new Skeleton3D { Name = "XivSkeleton" };
            foreach (var b in skeleton.Bones)
                skel3D.AddBone(b.Name);

            foreach (var b in skeleton.Bones)
            {
                if (b.ParentIndex >= 0 && b.ParentIndex < skeleton.Bones.Count)
                    skel3D.SetBoneParent(b.Index, b.ParentIndex);

                var rot = new Quaternion(b.LocalRot.X, b.LocalRot.Y, b.LocalRot.Z, b.LocalRot.W);
                var basis = new Basis(rot).Scaled(new Vector3(b.LocalScale.X, b.LocalScale.Y, b.LocalScale.Z));
                var rest = new Transform3D(basis, new Vector3(b.LocalPos.X, b.LocalPos.Y, b.LocalPos.Z));
                skel3D.SetBoneRest(b.Index, rest);
            }
            skel3D.ResetBonePoses();
            _characterRoot.AddChild(skel3D);
            _currentSkeleton3D = skel3D;
            meshParent = skel3D;
        }

        int meshCount = 0;
        int totalVerts = 0;
        int totalTris = 0;
        float maxY = 1.6f;
        float faceMinY = float.MaxValue;
        float faceMaxY = float.MinValue;
        bool hasAnyVerts = false;

        foreach (var part in parts)
        {
            bool isAttached = !string.IsNullOrEmpty(part.AttachBoneName) &&
                              skel3D is not null &&
                              skel3D.FindBone(part.AttachBoneName) >= 0;

            Node3D targetParent = meshParent;
            Skeleton3D? wepSkel3D = null;
            XivSkeleton? wepXivSkel = null;
            WeaponAttachmentHandle? wepHandle = null;
            if (isAttached)
            {
                var boneAttach = new BoneAttachment3D
                {
                    Name = $"Attach_{part.PartSlot}",
                    BoneName = part.AttachBoneName!
                };
                skel3D!.AddChild(boneAttach);

                var offsetNode = new Node3D
                {
                    Name = $"Offset_{part.PartSlot}",
                    Position = new Vector3(part.AttachLocalPosition.X, part.AttachLocalPosition.Y, part.AttachLocalPosition.Z),
                    Quaternion = new Quaternion(part.AttachLocalRotation.X, part.AttachLocalRotation.Y, part.AttachLocalRotation.Z, part.AttachLocalRotation.W).Normalized(),
                    Scale = new Vector3(part.AttachLocalScale.X, part.AttachLocalScale.Y, part.AttachLocalScale.Z)
                };
                boneAttach.AddChild(offsetNode);
                targetParent = offsetNode;

                if (part.IsWeaponPart)
                {
                    _weaponNodes.Add(boneAttach);
                    wepHandle = new WeaponAttachmentHandle
                    {
                        BoneAttachment = boneAttach,
                        OffsetNode = offsetNode,
                        DrawnBone = !string.IsNullOrEmpty(part.DrawnAttachBoneName) ? part.DrawnAttachBoneName! : part.AttachBoneName!,
                        DrawnPos = new Vector3(part.DrawnAttachLocalPosition.X, part.DrawnAttachLocalPosition.Y, part.DrawnAttachLocalPosition.Z),
                        DrawnRot = new Quaternion(part.DrawnAttachLocalRotation.X, part.DrawnAttachLocalRotation.Y, part.DrawnAttachLocalRotation.Z, part.DrawnAttachLocalRotation.W).Normalized(),
                        DrawnScale = new Vector3(part.DrawnAttachLocalScale.X, part.DrawnAttachLocalScale.Y, part.DrawnAttachLocalScale.Z),
                        SheathedBone = !string.IsNullOrEmpty(part.SheathedAttachBoneName) ? part.SheathedAttachBoneName! : part.AttachBoneName!,
                        SheathedPos = new Vector3(part.SheathedAttachLocalPosition.X, part.SheathedAttachLocalPosition.Y, part.SheathedAttachLocalPosition.Z),
                        SheathedRot = new Quaternion(part.SheathedAttachLocalRotation.X, part.SheathedAttachLocalRotation.Y, part.SheathedAttachLocalRotation.Z, part.SheathedAttachLocalRotation.W).Normalized(),
                        SheathedScale = new Vector3(part.SheathedAttachLocalScale.X, part.SheathedAttachLocalScale.Y, part.SheathedAttachLocalScale.Z),
                        HideWhenSheathed = part.HideWeaponWhenSheathed,
                        AlwaysSheathed = part.WeaponAlwaysSheathed,
                        HasVfx = (part.DrawnWeaponVfx ?? part.WeaponVfx) is not null,
                        IsCurrentlySheathed = part.IsSheathedWeapon
                    };
                    _weaponAttachments.Add(wepHandle);

                    // Build dedicated weapon Skeleton3D for animated weapons (Books, Bows, AST Globes, Reaper Scythes, etc.)
                    if (part.WeaponSkeleton is { Bones.Count: > 2 } ws)
                    {
                        wepXivSkel = ws;
                        wepSkel3D = new Skeleton3D { Name = $"WepSkel_{part.PartSlot}" };
                        foreach (var b in ws.Bones)
                            wepSkel3D.AddBone(b.Name);
                        foreach (var b in ws.Bones)
                        {
                            if (b.ParentIndex >= 0 && b.ParentIndex < ws.Bones.Count)
                                wepSkel3D.SetBoneParent(b.Index, b.ParentIndex);

                            var rot = new Quaternion(b.LocalRot.X, b.LocalRot.Y, b.LocalRot.Z, b.LocalRot.W);
                            var basis = new Basis(rot).Scaled(new Vector3(b.LocalScale.X, b.LocalScale.Y, b.LocalScale.Z));
                            wepSkel3D.SetBoneRest(b.Index, new Transform3D(basis, new Vector3(b.LocalPos.X, b.LocalPos.Y, b.LocalPos.Z)));
                        }
                        wepSkel3D.ResetBonePoses();
                        offsetNode.AddChild(wepSkel3D);
                        targetParent = wepSkel3D;

                        _weaponRigs.Add(new WeaponRigHandle(
                            wepSkel3D,
                            ws,
                            part.WeaponModelId,
                            part.WeaponBodyId,
                            part.FallbackWeaponModelId,
                            part.IsSheathedWeapon,
                            part.PartSlot));
                    }
                }
            }

            foreach (var mesh in part.Meshes)
            {
                // Skip optional addon submeshes whose .mtrl does not exist (matches FFXIV engine behavior:
                // uninstalled optional addon meshes stay invisible instead of rendering as untextured geometry).
                if (mesh.Material is null && !string.IsNullOrEmpty(mesh.MaterialName))
                    continue;

                string shader = (mesh.Material?.ShaderPackageName ?? string.Empty).ToLowerInvariant();

                // Skip eyelid-shadow occlusion shells; render charactertattoo.shpk only when facial features are enabled
                if (shader.Contains("occlusion"))
                    continue;
                if (shader.Contains("tattoo") && state.FacialFeatureMask == 0)
                    continue;

                var skinTarget = isAttached ? wepXivSkel : skeleton;
                var arrayMesh = MeshBuilder.CreateArrayMesh(mesh, skinTarget, part.PartSlot);
                if (arrayMesh.GetSurfaceCount() == 0)
                    continue;

                var mat = BuildMaterial(part, mesh, state, facePaintTex);
                if (part.EquipmentSlot == EquipmentSlot.Head && mat is ShaderMaterial headSm &&
                    (headSm.Shader == _gearShader || headSm.Shader == _gear2SidedShader))
                    _headGearMaterials.Add(headSm);
                if (wepHandle is not null && mat is ShaderMaterial wepSm &&
                    (wepSm.Shader == _gearShader || wepSm.Shader == _gear2SidedShader))
                    wepHandle.GearMaterials.Add(wepSm);
                arrayMesh.SurfaceSetMaterial(0, mat);

                string matLower = mesh.MaterialName.ToLowerInvariant();
                bool noShadowMesh = shader.Contains("iris") || shader.Contains("tattoo")
                    || matLower.Contains("_iri_") || matLower.Contains("_etc_");

                var instance = new MeshInstance3D
                {
                    Name = $"{part.PartSlot}_{mesh.MeshIndex}",
                    Mesh = arrayMesh,
                    CastShadow = noShadowMesh
                        ? GeometryInstance3D.ShadowCastingSetting.Off
                        : GeometryInstance3D.ShadowCastingSetting.On
                };
                targetParent.AddChild(instance);

                if ((skel3D is not null && !isAttached) || wepSkel3D is not null)
                    instance.Skeleton = new NodePath("..");

                meshCount++;
                totalVerts += mesh.Positions.Length;
                totalTris += mesh.Indices.Length / 3;

                if (!isAttached)
                {
                    foreach (var p in mesh.Positions)
                    {
                        if (!hasAnyVerts || p.Y > maxY) maxY = p.Y;
                        hasAnyVerts = true;

                        if (part.PartSlot == "Face")
                        {
                            if (p.Y < faceMinY) faceMinY = p.Y;
                            if (p.Y > faceMaxY) faceMaxY = p.Y;
                        }
                    }
                }
            }

            // Attach authentic AVFX-colored weapon glow aura + localized light (toggled live on draw/sheathe!)
            var vfxToBuild = part.DrawnWeaponVfx ?? part.WeaponVfx;
            if (isAttached && part.IsWeaponPart && vfxToBuild is not null)
            {
                bool showVfxNow = !part.IsSheathedWeapon && !part.WeaponAlwaysSheathed;
                var vfxNodes = AttachWeaponVfxAura(targetParent, part, vfxToBuild, initiallyVisible: showVfxNow);
                wepHandle?.VfxNodes.AddRange(vfxNodes);
            }
        }

        float faceCenterY = (faceMinY < faceMaxY)
            ? (faceMinY + faceMaxY) * 0.5f * heightScale
            : maxY * 0.88f * heightScale;

        return new AssembleStats(meshCount, totalVerts, totalTris, maxY * heightScale, faceCenterY, skel3D);
    }

    /// <summary>
    /// Shows or hides all equipped weapon nodes (and their VFX auras).
    /// Non-combat emotes hide weapons until stopped, while combat animations keep weapons visible.
    /// </summary>
    public void SetWeaponsVisible(bool visible)
    {
        _weaponsHiddenByEmote = !visible;
        if (_weaponAttachments.Count > 0)
        {
            foreach (var h in _weaponAttachments)
            {
                if (!GodotObject.IsInstanceValid(h.BoneAttachment)) continue;
                bool hiddenBySheathe = h.IsCurrentlySheathed && h.HideWhenSheathed;
                h.BoneAttachment.Visible = visible && !hiddenBySheathe;
            }
            return;
        }

        foreach (var node in _weaponNodes)
        {
            if (GodotObject.IsInstanceValid(node))
                node.Visible = visible;
        }
    }

    /// <summary>
    /// Returns the primary weapon's (HandBone, SheathBone) pair so PoseController can compute the exact
    /// FK hand-off frame where the character's hand physically touches the sheath.
    /// </summary>
    public (string HandBone, string SheathBone)? GetPrimaryWeaponHandOffBones()
    {
        var primary = _weaponAttachments.FirstOrDefault(w => !w.AlwaysSheathed && !string.Equals(w.DrawnBone, w.SheathedBone, StringComparison.Ordinal));
        return primary is not null ? (primary.DrawnBone, primary.SheathedBone) : null;
    }

    /// <summary>
    /// Smoothly switches all equipped weapons between Drawn (hand) and Sheathed (back/hip) bones,
    /// transforms, visibility, and VFX glow without rebuilding the character mesh.
    /// </summary>
    public void ApplyWeaponSheathedState(bool sheathed)
    {
        foreach (var h in _weaponAttachments)
        {
            if (!GodotObject.IsInstanceValid(h.BoneAttachment) || !GodotObject.IsInstanceValid(h.OffsetNode))
                continue;
            if (h.AlwaysSheathed)
                continue;

            h.IsCurrentlySheathed = sheathed;
            bool hiddenBySheathe = sheathed && h.HideWhenSheathed;
            h.BoneAttachment.Visible = !_weaponsHiddenByEmote && !hiddenBySheathe;

            string targetBone = sheathed ? h.SheathedBone : h.DrawnBone;
            if (_currentSkeleton3D is not null && GodotObject.IsInstanceValid(_currentSkeleton3D) &&
                _currentSkeleton3D.FindBone(targetBone) >= 0)
            {
                h.BoneAttachment.BoneName = targetBone;
            }

            h.OffsetNode.Position = sheathed ? h.SheathedPos : h.DrawnPos;
            h.OffsetNode.Quaternion = (sheathed ? h.SheathedRot : h.DrawnRot).Normalized();
            h.OffsetNode.Scale = sheathed ? h.SheathedScale : h.DrawnScale;

            bool showVfx = !sheathed && h.HasVfx;
            foreach (var vfxNode in h.VfxNodes)
            {
                if (!GodotObject.IsInstanceValid(vfxNode)) continue;
                vfxNode.Visible = showVfx;
                if (vfxNode is GpuParticles3D gp)
                    gp.Emitting = showVfx;
            }

            float emissive = showVfx ? 1.75f : 0.0f;
            foreach (var mat in h.GearMaterials)
                mat.SetShaderParameter("emissive_scale", emissive);
        }
    }

    /// <summary>
    /// Attaches decoded C198 emote props (e.g. Devour Taco, Eat Pizza, Drink Tea, Read, Tomestone, Sweep Up)
    /// directly onto the live character skeleton's hand bone(s) with full FFXIV PBR materials.
    /// </summary>
    public void AttachEmoteProps(List<DecodedPart> propParts, CharacterState state)
    {
        ClearEmoteProps();
        if (_currentSkeleton3D is null || !GodotObject.IsInstanceValid(_currentSkeleton3D) || propParts.Count == 0)
            return;

        foreach (var part in propParts)
        {
            string boneName = !string.IsNullOrEmpty(part.AttachBoneName) ? part.AttachBoneName! : "n_buki_r";
            if (_currentSkeleton3D.FindBone(boneName) < 0)
                boneName = _currentSkeleton3D.FindBone("n_buki_r") >= 0 ? "n_buki_r" : "j_te_r";
            if (_currentSkeleton3D.FindBone(boneName) < 0)
                continue;

            var attach = new BoneAttachment3D
            {
                Name = $"EmoteProp_{part.PartSlot}",
                BoneName = boneName
            };
            _currentSkeleton3D.AddChild(attach);
            _emotePropNodes.Add(attach);

            var offsetNode = new Node3D
            {
                Name = $"Offset_{part.PartSlot}",
                Position = new Vector3(part.AttachLocalPosition.X, part.AttachLocalPosition.Y, part.AttachLocalPosition.Z),
                Quaternion = new Quaternion(part.AttachLocalRotation.X, part.AttachLocalRotation.Y, part.AttachLocalRotation.Z, part.AttachLocalRotation.W).Normalized(),
                Scale = new Vector3(part.AttachLocalScale.X, part.AttachLocalScale.Y, part.AttachLocalScale.Z)
            };
            attach.AddChild(offsetNode);

            Node3D targetParent = offsetNode;
            XivSkeleton? propXivSkel = null;
            Skeleton3D? propSkel3D = null;
            if (part.WeaponSkeleton is { Bones.Count: > 2 } ws)
            {
                propXivSkel = ws;
                propSkel3D = new Skeleton3D { Name = $"PropSkel_{part.PartSlot}" };
                foreach (var b in ws.Bones)
                    propSkel3D.AddBone(b.Name);
                foreach (var b in ws.Bones)
                {
                    if (b.ParentIndex >= 0 && b.ParentIndex < ws.Bones.Count)
                        propSkel3D.SetBoneParent(b.Index, b.ParentIndex);

                    var rot = new Quaternion(b.LocalRot.X, b.LocalRot.Y, b.LocalRot.Z, b.LocalRot.W);
                    var basis = new Basis(rot).Scaled(new Vector3(b.LocalScale.X, b.LocalScale.Y, b.LocalScale.Z));
                    propSkel3D.SetBoneRest(b.Index, new Transform3D(basis, new Vector3(b.LocalPos.X, b.LocalPos.Y, b.LocalPos.Z)));
                }
                propSkel3D.ResetBonePoses();
                offsetNode.AddChild(propSkel3D);
                targetParent = propSkel3D;
            }

            foreach (var mesh in part.Meshes)
            {
                if (mesh.Material is null && !string.IsNullOrEmpty(mesh.MaterialName))
                    continue;

                var arrayMesh = MeshBuilder.CreateArrayMesh(mesh, propXivSkel, part.PartSlot);
                if (arrayMesh.GetSurfaceCount() == 0)
                    continue;

                var mat = BuildMaterial(part, mesh, state, null);
                arrayMesh.SurfaceSetMaterial(0, mat);

                var inst = new MeshInstance3D
                {
                    Name = $"{part.PartSlot}_{mesh.MeshIndex}",
                    Mesh = arrayMesh,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.On
                };
                targetParent.AddChild(inst);
                if (propSkel3D is not null)
                    inst.Skeleton = new NodePath("..");
            }
        }
    }

    public void ClearEmoteProps()
    {
        foreach (var node in _emotePropNodes)
        {
            if (GodotObject.IsInstanceValid(node))
                node.QueueFree();
        }
        _emotePropNodes.Clear();
    }

    /// <summary>
    /// Spawns FFXIV-authentic combat skill or emote VFX using real decoded .atex textures and embedded 3D AVFX Modl meshes.
    /// </summary>
    public void PlaySkillVfx(SkillVfxInfo vfx, float durationSeconds)
    {
        ClearSkillVfx();
        if (!GodotObject.IsInstanceValid(_characterRoot))
            return;

        _skillVfxStyle = vfx.Style;
        _skillVfxNode = new Node3D { Name = "ActiveSkillVfx" };
        _characterRoot.AddChild(_skillVfxNode);

        var primary = new Color(vfx.PrimaryColor.X, vfx.PrimaryColor.Y, vfx.PrimaryColor.Z, 1f);
        var secondary = new Color(vfx.SecondaryColor.X, vfx.SecondaryColor.Y, vfx.SecondaryColor.Z, 1f);
        var accent = new Color(vfx.AccentColor.X, vfx.AccentColor.Y, vfx.AccentColor.Z, 1f);
        float life = Mathf.Clamp(durationSeconds * 0.85f, 0.55f, 2.6f);

        var circleTex = TextureBuilder.CreateTexture(vfx.CircleTexture);
        var streamTex = TextureBuilder.CreateTexture(vfx.StreamTexture);
        var particleTex = TextureBuilder.CreateTexture(vfx.ParticleTexture) ?? GetOrCreateSoftGlowTexture();
        var flareTex = TextureBuilder.CreateTexture(vfx.FlareTexture) ?? particleTex;

        bool isMagic = vfx.Style is SkillVfxStyle.MagicCast or SkillVfxStyle.EmoteVfx;
        bool hasModels = vfx.Models is { Count: > 0 };

        // 0a. Bone-bound Radiant Luminous Orb & Starburst Flares (e.g. Divine Arm, Divine Disk, Divine Tiara!)
        if (vfx.BindPoints is { Count: > 0 } && _currentSkeleton3D is not null && GodotObject.IsInstanceValid(_currentSkeleton3D))
        {
            var brightCoreColor = new Color(
                Mathf.Lerp(primary.R, 1.0f, 0.72f),
                Mathf.Lerp(primary.G, 1.0f, 0.72f),
                Mathf.Lerp(primary.B, 1.0f, 0.72f),
                1.0f);
            var flareTint = new Color(
                Mathf.Lerp(primary.R, accent.R, 0.45f),
                Mathf.Lerp(primary.G, accent.G, 0.45f),
                Mathf.Lerp(primary.B, accent.B, 0.45f),
                1.0f);

            foreach (var bp in vfx.BindPoints)
            {
                string boneName = _currentSkeleton3D.FindBone(bp.BoneName) >= 0 ? bp.BoneName : "j_sebo_c";
                if (_currentSkeleton3D.FindBone(boneName) < 0)
                    continue;

                var attach = new BoneAttachment3D
                {
                    Name = $"SkillVfxOrb_{bp.BindPointId}",
                    BoneName = boneName
                };
                _currentSkeleton3D.AddChild(attach);

                var holder = new Node3D
                {
                    Name = $"OrbOffset_{bp.BindPointId}",
                    Position = new Vector3(bp.LocalOffset.X, bp.LocalOffset.Y, bp.LocalOffset.Z)
                };
                attach.AddChild(holder);

                var coreMat = new StandardMaterial3D
                {
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    BillboardKeepScale = true,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                    NoDepthTest = false,
                    AlbedoColor = brightCoreColor,
                    AlbedoTexture = GetOrCreateSoftGlowTexture()
                };
                var coreMesh = new MeshInstance3D
                {
                    Name = "LuminousCore",
                    Mesh = new QuadMesh { Size = new Vector2(0.32f, 0.32f), Material = coreMat },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                holder.AddChild(coreMesh);

                var flareMat = new StandardMaterial3D
                {
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BlendMode = BaseMaterial3D.BlendModeEnum.Add,
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
                    BillboardKeepScale = true,
                    DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
                    NoDepthTest = false,
                    AlbedoColor = flareTint,
                    AlbedoTexture = flareTex
                };
                var flareMesh = new MeshInstance3D
                {
                    Name = "LuminousFlare",
                    Mesh = new QuadMesh { Size = new Vector2(0.68f, 0.68f), Material = flareMat },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                holder.AddChild(flareMesh);

                float orbBaseEnergy = 1.10f * vfx.Intensity;
                var orbLight = new OmniLight3D
                {
                    Name = "LuminousPointLight",
                    LightColor = brightCoreColor,
                    LightEnergy = orbBaseEnergy,
                    OmniRange = 1.65f,
                    ShadowEnabled = false
                };
                holder.AddChild(orbLight);

                _skillVfxOrbs.Add((attach, coreMesh, flareMesh, coreMat, flareMat, orbLight, bp.Scale, orbBaseEnergy));
            }
        }

        // 0. Real 3D AVFX Modl meshes (e.g. Divine Tiara, Divine Disk, Diamond Dust ice crystals!)
        if (hasModels)
        {
            for (int mi = 0; mi < vfx.Models!.Count; mi++)
            {
                var avfxMesh = vfx.Models[mi];
                var arrayMesh = BuildAvfxArrayMesh(avfxMesh);
                if (arrayMesh.GetSurfaceCount() == 0) continue;

                var modlMat = CreateVfxScrollMaterial(
                    streamTex ?? circleTex, primary, secondary, accent, vfx.Intensity * 1.35f, featherMode: 3);
                var meshNode = new MeshInstance3D
                {
                    Name = $"AvfxModl_{mi}",
                    Position = new Vector3(0f, 1.05f, 0f),
                    Mesh = arrayMesh,
                    MaterialOverride = modlMat,
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _skillVfxNode.AddChild(meshNode);
                _skillVfxModels.Add((meshNode, modlMat));
            }
        }

        // 1. Flat FFXIV Magic Circle / Ground Sigil Plane (real decoded aura607/cybar/moyo .atex — NO solid torus!)
        _skillVfxCircleMat = CreateVfxScrollMaterial(circleTex, primary, secondary, accent, vfx.Intensity * 1.35f, featherMode: 0);
        float outerSize = isMagic ? 2.15f : 1.55f;
        _skillVfxCircle = new MeshInstance3D
        {
            Name = "SkillVfxMagicCircle",
            Position = new Vector3(0f, 0.03f, 0f),
            Mesh = new PlaneMesh { Size = new Vector2(outerSize, outerSize) },
            MaterialOverride = _skillVfxCircleMat,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _skillVfxNode.AddChild(_skillVfxCircle);

        if (isMagic)
        {
            // Counter-rotating inner arcane sigil ring for authentic FFXIV spellcasting circles
            _skillVfxInnerCircleMat = CreateVfxScrollMaterial(circleTex, accent, primary, accent, vfx.Intensity * 1.15f, featherMode: 0);
            _skillVfxInnerCircle = new MeshInstance3D
            {
                Name = "SkillVfxInnerCircle",
                Position = new Vector3(0f, 0.05f, 0f),
                Mesh = new PlaneMesh { Size = new Vector2(1.25f, 1.25f) },
                MaterialOverride = _skillVfxInnerCircleMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _skillVfxNode.AddChild(_skillVfxInnerCircle);

            // 2a. Open-ended swirling elemental / aether vortex cylinder around the caster (real fire/aura/light .atex!)
            _skillVfxStreamMat = CreateVfxScrollMaterial(streamTex, primary, secondary, accent, vfx.Intensity * 1.15f, featherMode: 1);
            _skillVfxStreamMat.SetShaderParameter("uv_scale", new Vector2(2.0f, 1.0f));
            _skillVfxStream = new MeshInstance3D
            {
                Name = "SkillVfxAetherVortex",
                Position = new Vector3(0f, 0.92f, 0f),
                Mesh = new CylinderMesh
                {
                    TopRadius = 0.92f,
                    BottomRadius = 0.56f,
                    Height = 1.85f,
                    RadialSegments = 36,
                    Rings = 2,
                    CapTop = false,
                    CapBottom = false
                },
                MaterialOverride = _skillVfxStreamMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _skillVfxNode.AddChild(_skillVfxStream);
        }
        else
        {
            // 2b. Feathered Crescent Slash Ribbon Arc for Weaponskills & Abilities (real elc/uv_ora/sibuki .atex!)
            _skillVfxStreamMat = CreateVfxScrollMaterial(streamTex, primary, secondary, accent, vfx.Intensity * 1.55f, featherMode: 2);
            _skillVfxStreamMat.SetShaderParameter("uv_scale", new Vector2(1.4f, 1.0f));
            _skillVfxStream = new MeshInstance3D
            {
                Name = "SkillVfxSlashArc",
                Position = new Vector3(0f, 1.02f, 0.20f),
                RotationDegrees = new Vector3(22f, 0f, -18f),
                Mesh = new CylinderMesh
                {
                    TopRadius = 0.88f,
                    BottomRadius = 0.72f,
                    Height = 0.36f,
                    RadialSegments = 36,
                    Rings = 1,
                    CapTop = false,
                    CapBottom = false
                },
                MaterialOverride = _skillVfxStreamMat,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _skillVfxNode.AddChild(_skillVfxStream);
        }

        // 3. Real .atex Textured Energy Particles
        var grad = new Gradient();
        grad.SetColor(0, new Color(accent.R, accent.G, accent.B, 0.0f));
        grad.AddPoint(0.18f, new Color(primary.R, primary.G, primary.B, 0.92f));
        grad.AddPoint(0.68f, new Color(secondary.R, secondary.G, secondary.B, 0.65f));
        grad.SetColor(grad.GetPointCount() - 1, new Color(secondary.R, secondary.G, secondary.B, 0.0f));

        var procMat = new ParticleProcessMaterial
        {
            EmissionShape = isMagic
                ? ParticleProcessMaterial.EmissionShapeEnum.Ring
                : ParticleProcessMaterial.EmissionShapeEnum.Sphere,
            EmissionRingRadius = 0.82f,
            EmissionRingInnerRadius = 0.32f,
            EmissionRingHeight = 0.10f,
            EmissionSphereRadius = 0.42f,
            Direction = isMagic ? new Vector3(0f, 1f, 0f) : new Vector3(0f, 0.25f, 1f),
            Spread = isMagic ? 26f : 110f,
            Gravity = isMagic ? new Vector3(0f, 0.42f, 0f) : new Vector3(0f, -0.35f, 0f),
            InitialVelocityMin = isMagic ? 0.48f : 0.75f,
            InitialVelocityMax = isMagic ? 1.25f : 1.95f,
            ScaleMin = 0.06f,
            ScaleMax = isMagic ? 0.18f : 0.16f,
            ColorRamp = new GradientTexture1D { Gradient = grad }
        };

        var quadMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            VertexColorUseAsAlbedo = true,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            AlbedoTexture = particleTex
        };

        var particles = new GpuParticles3D
        {
            Name = "SkillVfxParticles",
            Position = new Vector3(0f, isMagic ? 0.12f : 1.02f, isMagic ? 0f : 0.18f),
            Amount = isMagic ? 54 : 46,
            Lifetime = life,
            OneShot = true,
            Explosiveness = isMagic ? 0.28f : 0.70f,
            LocalCoords = true,
            Emitting = true,
            ProcessMaterial = procMat,
            DrawPass1 = new QuadMesh { Size = new Vector2(1f, 1f), Material = quadMat },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        _skillVfxNode.AddChild(particles);

        // 4. Hand-mounted casting focus particles following the caster's live hand bone during spells!
        if (isMagic && _currentSkeleton3D is not null && GodotObject.IsInstanceValid(_currentSkeleton3D))
        {
            string handBone = _currentSkeleton3D.FindBone("j_te_r") >= 0 ? "j_te_r" : "n_buki_r";
            if (_currentSkeleton3D.FindBone(handBone) >= 0)
            {
                var handAttach = new BoneAttachment3D
                {
                    Name = "SkillVfxHandFocus",
                    BoneName = handBone
                };
                var handProc = new ParticleProcessMaterial
                {
                    EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere,
                    EmissionSphereRadius = 0.09f,
                    Direction = new Vector3(0f, 1f, 0f),
                    Spread = 180f,
                    Gravity = new Vector3(0f, 0.15f, 0f),
                    InitialVelocityMin = 0.06f,
                    InitialVelocityMax = 0.25f,
                    ScaleMin = 0.06f,
                    ScaleMax = 0.16f,
                    ColorRamp = new GradientTexture1D { Gradient = grad }
                };
                var handParticles = new GpuParticles3D
                {
                    Amount = 24,
                    Lifetime = Mathf.Clamp(life * 0.75f, 0.35f, 1.2f),
                    OneShot = true,
                    Explosiveness = 0.18f,
                    LocalCoords = false,
                    Emitting = true,
                    ProcessMaterial = handProc,
                    DrawPass1 = new QuadMesh { Size = new Vector2(1f, 1f), Material = quadMat },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                handAttach.AddChild(handParticles);
                _currentSkeleton3D.AddChild(handAttach);
                _skillVfxHandNode = handAttach;
            }
        }

        // 5. Dynamic localized spell/impact light
        _skillVfxBaseEnergy = (isMagic ? 1.25f : 0.95f) * vfx.Intensity;
        _skillVfxLight = new OmniLight3D
        {
            Name = "SkillVfxLight",
            Position = new Vector3(0f, 1.10f, 0.28f),
            LightColor = primary,
            LightEnergy = _skillVfxBaseEnergy,
            OmniRange = 2.8f,
            ShadowEnabled = false
        };
        _skillVfxNode.AddChild(_skillVfxLight);

        UpdateSkillVfx(0f);
    }

    private ShaderMaterial CreateVfxScrollMaterial(
        Texture2D? tex,
        Color primary,
        Color secondary,
        Color accent,
        float intensity,
        int featherMode)
    {
        var mat = new ShaderMaterial { Shader = _vfxScrollShader };
        mat.SetShaderParameter("has_tex", tex is not null);
        if (tex is not null)
            mat.SetShaderParameter("vfx_tex", tex);
        mat.SetShaderParameter("primary_color", new Vector3(primary.R, primary.G, primary.B));
        mat.SetShaderParameter("secondary_color", new Vector3(secondary.R, secondary.G, secondary.B));
        mat.SetShaderParameter("accent_color", new Vector3(accent.R, accent.G, accent.B));
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("feather_mode", featherMode);
        mat.SetShaderParameter("alpha_fade", 0f);
        return mat;
    }

    public void UpdateSkillVfx(float normalizedTime)
    {
        if (_skillVfxNode is null || !GodotObject.IsInstanceValid(_skillVfxNode))
            return;

        float t = Mathf.Clamp(normalizedTime, 0f, 1f);
        bool isMagic = _skillVfxStyle is SkillVfxStyle.MagicCast or SkillVfxStyle.EmoteVfx;
        float envelope = t < 0.22f
            ? Mathf.SmoothStep(0f, 0.22f, t)
            : 1f - Mathf.SmoothStep(0.45f, 1.0f, t);

        for (int i = 0; i < _skillVfxModels.Count; i++)
        {
            var (mNode, mMat) = _skillVfxModels[i];
            if (!GodotObject.IsInstanceValid(mNode)) continue;
            float mScale = Mathf.Lerp(0.70f, 1.08f, Mathf.Min(1f, t * 1.4f));
            mNode.Scale = Vector3.One * mScale;
            mNode.Rotation = new Vector3(0f, t * 1.8f * (i % 2 == 0 ? 1f : -1f), 0f);
            mMat.SetShaderParameter("uv_scroll", new Vector2(t * 0.45f, -t * 0.9f));
            mMat.SetShaderParameter("alpha_fade", envelope * 0.88f);
        }

        if (_skillVfxCircle is not null && GodotObject.IsInstanceValid(_skillVfxCircle) && _skillVfxCircleMat is not null)
        {
            float cScale = isMagic ? Mathf.Lerp(0.72f, 1.12f, Mathf.Min(1f, t * 1.4f)) : Mathf.Lerp(0.55f, 1.35f, t);
            _skillVfxCircle.Scale = new Vector3(cScale, 1f, cScale);
            _skillVfxCircleMat.SetShaderParameter("uv_rotate", t * (isMagic ? 2.4f : 1.1f));
            _skillVfxCircleMat.SetShaderParameter("alpha_fade", envelope * (isMagic ? 0.88f : 0.55f));
        }

        if (_skillVfxInnerCircle is not null && GodotObject.IsInstanceValid(_skillVfxInnerCircle) && _skillVfxInnerCircleMat is not null)
        {
            float iScale = Mathf.Lerp(0.65f, 1.05f, Mathf.Min(1f, t * 1.6f));
            _skillVfxInnerCircle.Scale = new Vector3(iScale, 1f, iScale);
            _skillVfxInnerCircleMat.SetShaderParameter("uv_rotate", -t * 3.8f);
            _skillVfxInnerCircleMat.SetShaderParameter("alpha_fade", envelope * 0.72f);
        }

        if (_skillVfxStream is not null && GodotObject.IsInstanceValid(_skillVfxStream) && _skillVfxStreamMat is not null)
        {
            if (isMagic)
            {
                _skillVfxStream.Rotation = new Vector3(0f, t * 3.0f, 0f);
                _skillVfxStreamMat.SetShaderParameter("uv_scroll", new Vector2(t * 0.65f, -t * 1.65f));
                _skillVfxStreamMat.SetShaderParameter("alpha_fade", envelope * 0.62f);
            }
            else
            {
                float s = Mathf.Lerp(0.75f, 1.35f, Mathf.Min(1f, t * 1.6f));
                _skillVfxStream.Scale = new Vector3(s, 1f, s);
                _skillVfxStream.Rotation = new Vector3(
                    Mathf.DegToRad(22f),
                    Mathf.Lerp(-2.1f, 2.5f, t),
                    Mathf.DegToRad(-18f));
                _skillVfxStreamMat.SetShaderParameter("uv_scroll", new Vector2(-t * 1.2f, 0f));
                _skillVfxStreamMat.SetShaderParameter("alpha_fade", envelope * 0.90f);
            }
        }

        for (int i = 0; i < _skillVfxOrbs.Count; i++)
        {
            var (root, core, flare, coreMat, flareMat, orbLight, baseScale, baseEnergy) = _skillVfxOrbs[i];
            if (!GodotObject.IsInstanceValid(root)) continue;
            float pulse = 0.88f + 0.16f * MathF.Sin((t * 6.0f + i * 0.45f) * MathF.PI);
            float s = baseScale * Mathf.Lerp(0.45f, 1.12f, envelope) * pulse;
            core.Scale = Vector3.One * s;
            flare.Scale = Vector3.One * (s * (0.95f + 0.22f * pulse));
            var cCol = coreMat.AlbedoColor;
            coreMat.AlbedoColor = new Color(cCol.R, cCol.G, cCol.B, Mathf.Clamp(envelope * 1.15f, 0f, 1f));
            var fCol = flareMat.AlbedoColor;
            flareMat.AlbedoColor = new Color(fCol.R, fCol.G, fCol.B, Mathf.Clamp(envelope * 0.95f, 0f, 1f));
            orbLight.LightEnergy = baseEnergy * envelope * pulse;
        }

        if (_skillVfxLight is not null && GodotObject.IsInstanceValid(_skillVfxLight))
            _skillVfxLight.LightEnergy = _skillVfxBaseEnergy * envelope;
    }

    public void ClearSkillVfx()
    {
        if (_skillVfxNode is not null && GodotObject.IsInstanceValid(_skillVfxNode))
            _skillVfxNode.QueueFree();
        if (_skillVfxHandNode is not null && GodotObject.IsInstanceValid(_skillVfxHandNode))
            _skillVfxHandNode.QueueFree();
        foreach (var orb in _skillVfxOrbs)
        {
            if (GodotObject.IsInstanceValid(orb.Root))
                orb.Root.QueueFree();
        }
        _skillVfxOrbs.Clear();
        _skillVfxNode = null;
        _skillVfxHandNode = null;
        _skillVfxCircleMat = null;
        _skillVfxInnerCircleMat = null;
        _skillVfxStreamMat = null;
        _skillVfxCircle = null;
        _skillVfxInnerCircle = null;
        _skillVfxStream = null;
        _skillVfxLight = null;
        _skillVfxModels.Clear();
        _skillVfxStyle = SkillVfxStyle.None;
    }

    private static ArrayMesh BuildAvfxArrayMesh(AvfxDecodedMesh src)
    {
        var arrayMesh = new ArrayMesh();
        int vCount = src.Positions.Length;
        if (vCount < 3 || src.Indices.Length < 3)
            return arrayMesh;

        var verts = new Vector3[vCount];
        var norms = new Vector3[vCount];
        var uvs = new Vector2[vCount];
        for (int i = 0; i < vCount; i++)
        {
            verts[i] = new Vector3(src.Positions[i].X, src.Positions[i].Y, src.Positions[i].Z);
            norms[i] = new Vector3(src.Normals[i].X, src.Normals[i].Y, src.Normals[i].Z);
            uvs[i] = new Vector2(src.UVs[i].X, src.UVs[i].Y);
        }

        var indices = new int[src.Indices.Length];
        for (int i = 0; i + 2 < src.Indices.Length; i += 3)
        {
            indices[i] = src.Indices[i];
            indices[i + 1] = src.Indices[i + 2];
            indices[i + 2] = src.Indices[i + 1];
        }

        var arrays = new global::Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.TexUV] = uvs;
        arrays[(int)Mesh.ArrayType.Index] = indices;
        arrayMesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return arrayMesh;
    }

    private static List<Node3D> AttachWeaponVfxAura(Node3D parent, DecodedPart part, WeaponVfxInfo vfx, bool initiallyVisible)
    {
        var nodes = new List<Node3D>(2);
        Vector3 min = new(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new(float.MinValue, float.MinValue, float.MinValue);
        bool any = false;
        foreach (var m in part.Meshes)
        {
            foreach (var p in m.Positions)
            {
                if (p.X < min.X) min.X = p.X;
                if (p.Y < min.Y) min.Y = p.Y;
                if (p.Z < min.Z) min.Z = p.Z;
                if (p.X > max.X) max.X = p.X;
                if (p.Y > max.Y) max.Y = p.Y;
                if (p.Z > max.Z) max.Z = p.Z;
                any = true;
            }
        }
        if (!any) return nodes;

        var center = (min + max) * 0.5f;
        var halfExt = (max - min) * 0.5f;
        halfExt = new Vector3(
            Mathf.Max(0.03f, halfExt.X * 0.72f),
            Mathf.Max(0.08f, halfExt.Y * 0.85f),
            Mathf.Max(0.03f, halfExt.Z * 0.72f));

        var primary = new Color(vfx.PrimaryColor.X, vfx.PrimaryColor.Y, vfx.PrimaryColor.Z, 1f);
        var secondary = new Color(vfx.SecondaryColor.X, vfx.SecondaryColor.Y, vfx.SecondaryColor.Z, 1f);

        var grad = new Gradient();
        grad.SetColor(0, new Color(primary.R, primary.G, primary.B, 0.0f));
        grad.AddPoint(0.22f, new Color(primary.R, primary.G, primary.B, 0.88f));
        grad.AddPoint(0.68f, new Color(secondary.R, secondary.G, secondary.B, 0.65f));
        grad.SetColor(grad.GetPointCount() - 1, new Color(secondary.R, secondary.G, secondary.B, 0.0f));

        var gradTex = new GradientTexture1D { Gradient = grad };

        var procMat = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = halfExt,
            Direction = new Vector3(0f, 1f, 0f),
            Spread = 180f,
            Gravity = new Vector3(0f, 0.14f, 0f),
            InitialVelocityMin = 0.02f,
            InitialVelocityMax = 0.10f,
            ScaleMin = 0.045f,
            ScaleMax = 0.125f,
            ColorRamp = gradTex
        };

        var quadMat = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            VertexColorUseAsAlbedo = true,
            DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Disabled,
            AlbedoTexture = GetOrCreateSoftGlowTexture()
        };

        var drawPass = new QuadMesh
        {
            Size = new Vector2(1f, 1f),
            Material = quadMat
        };

        var particles = new GpuParticles3D
        {
            Name = $"VfxAura_{part.PartSlot}",
            Position = center,
            Amount = 42,
            Lifetime = 1.15f,
            Preprocess = 0.8f,
            LocalCoords = true,
            Visible = initiallyVisible,
            Emitting = initiallyVisible,
            ProcessMaterial = procMat,
            DrawPass1 = drawPass,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(particles);
        nodes.Add(particles);

        // Subtle matching localized glow light illuminating the blade & character's hands
        var light = new OmniLight3D
        {
            Name = $"VfxLight_{part.PartSlot}",
            Position = center,
            LightColor = primary,
            LightEnergy = 0.45f * vfx.Intensity,
            OmniRange = 1.25f,
            Visible = initiallyVisible,
            ShadowEnabled = false
        };
        parent.AddChild(light);
        nodes.Add(light);
        return nodes;
    }

    private static ImageTexture GetOrCreateSoftGlowTexture()
    {
        if (_softGlowParticleTex is not null)
            return _softGlowParticleTex;

        const int sz = 64;
        var img = Image.CreateEmpty(sz, sz, useMipmaps: false, Image.Format.Rgba8);
        float half = (sz - 1) * 0.5f;
        for (int y = 0; y < sz; y++)
        {
            for (int x = 0; x < sz; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = MathF.Max(0f, 1f - d);
                // Bright crisp core + wide soft halo
                float glow = MathF.Pow(a, 2.2f);
                img.SetPixel(x, y, new Color(1f, 1f, 1f, glow));
            }
        }
        _softGlowParticleTex = ImageTexture.CreateFromImage(img);
        return _softGlowParticleTex;
    }

    /// <summary>
    /// Updates emissive glow intensity on Head equipment for glow/holographic /visor items
    /// (e.g. Late Allagan Mask, Scaevan Headgear, Hellfire Mask, Radiant's Visor).
    /// </summary>
    public void SetHeadVisorGlow(bool visorOpen, GmpEntry entry)
    {
        float scale = (entry.Enabled && !entry.HasMechanicalRotation && visorOpen) ? 0.0f : 1.0f;
        foreach (var sm in _headGearMaterials)
        {
            if (GodotObject.IsInstanceValid(sm))
                sm.SetShaderParameter("emissive_scale", scale);
        }
    }

    private Material BuildMaterial(DecodedPart part, DecodedMesh mesh, CharacterState state, ImageTexture? facePaintTex)
    {
        string partSlot = part.PartSlot;
        string shader = (mesh.Material?.ShaderPackageName ?? string.Empty).ToLowerInvariant();
        string matName = mesh.MaterialName.ToLowerInvariant();

        var diffuseTex = TextureBuilder.CreateTexture(mesh.Material?.DiffuseTexture);
        var normalTex = TextureBuilder.CreateTexture(mesh.Material?.NormalTexture);
        var maskTex = TextureBuilder.CreateTexture(mesh.Material?.MaskTexture);
        var idTex = TextureBuilder.CreateTexture(mesh.Material?.IdTexture);

        bool isIris = shader.Contains("iris") || matName.Contains("_iri_");
        bool isTattoo = shader.Contains("tattoo");
        bool isCharacterGear = shader.Contains("character");
        bool isEyelashOrBrow = shader.Contains("hair") && matName.Contains("_etc_");
        // Route hair accessories (_acc_* using characterlegacy/character.shpk) to gear shader instead of hair shader!
        bool isHairAccessory = (partSlot == "Hair" || matName.Contains("_acc_")) && isCharacterGear;
        bool isHair = !isHairAccessory && (shader.Contains("hair") || (!isCharacterGear && !shader.Contains("skin") && partSlot is "Hair" or "Tail" or "Ear"));
        // Translucent body hair.shpk overlays blend cleanly over skin with _hairAlphaShader
        bool isTranslucentBodyHairOverlay = isHair && !isEyelashOrBrow
            && (mesh.Material?.EnableTranslucency ?? false)
            && partSlot is not ("Hair" or "Tail" or "Ear");
        // Never hijack character.shpk / hair.shpk materials stored in b0001/material/ (e.g. modded underwear, nails) into the skin shader!
        bool isSkin = shader.Contains("skin")
            || (!isCharacterGear && !isHair && !isIris && !isTattoo && (matName.Contains("_fac_") || matName.Contains("b0001") || matName.Contains("b0101")));

        // 0. Facial Features / Tattoos overlay (charactertattoo.shpk)
        if (isTattoo && _tattooShader is not null)
        {
            var sm = new ShaderMaterial { Shader = _tattooShader };
            if (normalTex is not null) { sm.SetShaderParameter("norm_tex", normalTex); sm.SetShaderParameter("has_norm_tex", true); }
            sm.SetShaderParameter("tattoo_color", ToGodotColor(state.TattooColor));
            return sm;
        }

        // 1. Eyes (iris.shpk — with Odd Eyes / Heterochromia support!)
        if (isIris && _eyeShader is not null)
        {
            var sm = new ShaderMaterial { Shader = _eyeShader };
            if (diffuseTex is not null) { sm.SetShaderParameter("base_tex", diffuseTex); sm.SetShaderParameter("has_base_tex", true); }
            if (normalTex is not null)
            {
                sm.SetShaderParameter("norm_tex", normalTex);
                sm.SetShaderParameter("has_norm_tex", true);
                if (mesh.Material?.NormalTexture?.PixelFormat == TexturePixelFormat.Bc5)
                    sm.SetShaderParameter("norm_is_two_channel", true);
            }
            if (maskTex is not null) { sm.SetShaderParameter("mask_tex", maskTex); sm.SetShaderParameter("has_mask_tex", true); }
            sm.SetShaderParameter("eye_color_left", ToGodotColor(state.EyeColor));
            sm.SetShaderParameter("eye_color_right", ToGodotColor(state.EnableOddEyes ? state.EyeRightColor : state.EyeColor));
            sm.SetShaderParameter("enable_odd_eyes", state.EnableOddEyes);
            return sm;
        }

        // 2a. Eyebrows, Eyelashes (_etc_a), and translucent body hair.shpk overlays: smooth alpha blending!
        if ((isEyelashOrBrow || isTranslucentBodyHairOverlay) && _hairAlphaShader is not null)
        {
            var sm = new ShaderMaterial
            {
                Shader = _hairAlphaShader,
                RenderPriority = 1
            };
            if (normalTex is not null) { sm.SetShaderParameter("norm_tex", normalTex); sm.SetShaderParameter("has_norm_tex", true); }
            if (maskTex is not null) { sm.SetShaderParameter("mask_tex", maskTex); sm.SetShaderParameter("has_mask_tex", true); }
            sm.SetShaderParameter("hair_color", ToGodotColor(state.HairColor));
            sm.SetShaderParameter("highlight_color", ToGodotColor(state.HairHighlightColor));
            sm.SetShaderParameter("enable_highlights", false);
            sm.SetShaderParameter("is_eyelash_or_brow", isEyelashOrBrow);
            sm.SetShaderParameter("full_alpha_pass", true);
            return sm;
        }

        // 2b. Hair, Tail, Viera Ears: honor official MTRL HideBackfaces (0x01) flag!
        // Most hairstyles duplicate opposite-winding hair cards & require cull_back (_hairShader);
        // single-sheet styles like h0119 set HideBackfaces=false and use cull_disabled (_hair2SidedShader).
        if (isHair && _hairShader is not null)
        {
            bool hideBackfaces = mesh.Material?.HideBackfaces ?? true;
            var chosenHairShader = hideBackfaces ? _hairShader : (_hair2SidedShader ?? _hairShader);
            var sm = new ShaderMaterial { Shader = chosenHairShader };
            if (normalTex is not null) { sm.SetShaderParameter("norm_tex", normalTex); sm.SetShaderParameter("has_norm_tex", true); }
            if (maskTex is not null) { sm.SetShaderParameter("mask_tex", maskTex); sm.SetShaderParameter("has_mask_tex", true); }
            sm.SetShaderParameter("hair_color", ToGodotColor(state.HairColor));
            sm.SetShaderParameter("highlight_color", ToGodotColor(state.HairHighlightColor));
            sm.SetShaderParameter("enable_highlights", state.EnableHairHighlights);
            sm.SetShaderParameter("use_alpha_scissor", normalTex is not null);
            if (partSlot == "Tail")
            {
                // Soften alpha scissor on furry tails (e.g. Miqo'te EnableTranslucency=true) so the tapered tip never clips hollow
                sm.SetShaderParameter("alpha_threshold", 0.14f);
                sm.SetShaderParameter("normal_strength", 1.15f);
            }
            return sm;
        }

        // 3. Skin (skin.shpk — Face with Lips & Face Paint decals, Racial Body, exposed skin on gear)
        if (isSkin && _skinShader is not null)
        {
            var sm = new ShaderMaterial { Shader = _skinShader };
            if (diffuseTex is not null) { sm.SetShaderParameter("base_tex", diffuseTex); sm.SetShaderParameter("has_base_tex", true); }
            if (normalTex is not null)
            {
                sm.SetShaderParameter("norm_tex", normalTex);
                sm.SetShaderParameter("has_norm_tex", true);
                if (mesh.Material?.NormalTexture?.PixelFormat == TexturePixelFormat.Bc5)
                    sm.SetShaderParameter("norm_is_two_channel", true);
            }
            if (maskTex is not null) { sm.SetShaderParameter("mask_tex", maskTex); sm.SetShaderParameter("has_mask_tex", true); }
            sm.SetShaderParameter("skin_color", ToGodotColor(state.SkinColor));

            bool isFaceMesh = partSlot == "Face" && matName.Contains("_fac_");
            sm.SetShaderParameter("is_face_mesh", isFaceMesh);
            if (isFaceMesh)
            {
                float lipAlpha = state.LipMode switch { 1 => 0.42f, 2 => 0.80f, _ => 0.0f };
                sm.SetShaderParameter("lip_color", ToGodotColor(state.LipColor));
                sm.SetShaderParameter("lip_intensity", lipAlpha);

                if (facePaintTex is not null && state.FacePaintId > 0)
                {
                    float fpAlpha = state.FacePaintMode == 1 ? 0.45f : 0.84f;
                    sm.SetShaderParameter("face_paint_tex", facePaintTex);
                    sm.SetShaderParameter("has_face_paint", true);
                    sm.SetShaderParameter("face_paint_color", ToGodotColor(state.FacePaintColor));
                    sm.SetShaderParameter("face_paint_intensity", fpAlpha);
                    sm.SetShaderParameter("face_paint_flip", state.FlipFacePaint);
                }
            }
            return sm;
        }

        // 4. Equipment / Glamour, Weapons, Accessories, Ornaments & Hair Accessories with ColorSet + 2-Channel Dyes
        // Honor official MTRL HideBackfaces (0x01) flag: double-shell capes/coats/skirts set HideBackfaces=true (cull_back)
        // so opposite-winding inner linings never Z-fight/flicker; single-sheet 2-sided fabrics use _gear2SidedShader (cull_disabled).
        if (_gearShader is not null && (part.EquipmentSlot.HasValue || part.UseGearShader || isHairAccessory || mesh.Material?.ColorSetRows is not null))
        {
            bool hideBackfaces = mesh.Material?.HideBackfaces ?? true;
            var chosenGearShader = hideBackfaces ? _gearShader : (_gear2SidedShader ?? _gearShader);
            var sm = new ShaderMaterial { Shader = chosenGearShader };
            if (diffuseTex is not null) { sm.SetShaderParameter("base_tex", diffuseTex); sm.SetShaderParameter("has_base_tex", true); }
            if (normalTex is not null)
            {
                sm.SetShaderParameter("norm_tex", normalTex);
                sm.SetShaderParameter("has_norm_tex", true);
                if (mesh.Material?.NormalTexture?.PixelFormat == TexturePixelFormat.Bc5)
                    sm.SetShaderParameter("norm_is_two_channel", true);
            }
            if (maskTex is not null) { sm.SetShaderParameter("mask_tex", maskTex); sm.SetShaderParameter("has_mask_tex", true); }
            if (idTex is not null) { sm.SetShaderParameter("id_tex", idTex); sm.SetShaderParameter("has_id_tex", true); }

            var rows = mesh.Material?.ColorSetRows;
            if (rows is { Length: > 0 })
            {
                var lutTex = BuildColorSetLut(rows, part.Dye1Color, part.Dye2Color);
                sm.SetShaderParameter("colorset_lut", lutTex);
                sm.SetShaderParameter("has_colorset", true);
                // In Dawntrail 7.0+, migrated characterlegacy.shpk materials also use 32-row paired ColorSets + _id.tex!
                sm.SetShaderParameter("is_legacy_colorset", rows.Length <= 16);
            }

            bool isStockings = shader.Contains("stockings");
            sm.SetShaderParameter("is_stockings", isStockings);
            if (isStockings)
                sm.SetShaderParameter("skin_color", ToGodotColor(state.SkinColor));

            // Turn off weapon emissive glow when sheathed; enhance emissive runes on drawn VFX weapons
            if (part.IsWeaponPart)
            {
                float emis = part.IsSheathedWeapon
                    ? 0.0f
                    : (part.WeaponVfx is not null ? 1.75f : 1.15f);
                sm.SetShaderParameter("emissive_scale", emis);
            }

            return sm;
        }

        // 5. Fallback StandardMaterial3D
        var std = new StandardMaterial3D
        {
            AlbedoColor = Colors.White,
            Roughness = 0.65f,
            Metallic = 0.0f,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled
        };
        if (diffuseTex is not null)
            std.AlbedoTexture = diffuseTex;
        if (normalTex is not null)
        {
            std.NormalEnabled = true;
            std.NormalTexture = normalTex;
            std.NormalScale = 0.7f;
        }
        return std;
    }

    private static ImageTexture BuildColorSetLut(ColorSetRow[] rows, RgbaColor? dye1, RgbaColor? dye2)
    {
        const int width = 32;
        const int height = 3;
        var img = Image.CreateEmpty(width, height, useMipmaps: false, Image.Format.Rgbaf);

        for (int x = 0; x < width; x++)
        {
            var row = x < rows.Length ? rows[x] : rows[0];
            var diff = row.Diffuse;
            var spec = row.Specular;
            var emis = row.Emissive;

            RgbaColor? activeDye = row.DyeChannel switch
            {
                0 => dye1,
                1 => dye2,
                _ => null
            };

            if (activeDye.HasValue && activeDye.Value.A > 0)
            {
                var dyeLinear = SrgbToLinear(activeDye.Value);
                if (row.DyeApplyDiffuse)
                    diff = dyeLinear;
                if (row.DyeApplySpecular)
                    spec = dyeLinear * 0.65f + spec * 0.35f;
            }

            float roughness;
            float metallic;

            if (row.Roughness >= 0f && row.Metalness >= 0f)
            {
                // Dawntrail 7.0+ native PBR fields from 64-byte ColorSet row
                roughness = Mathf.Clamp(row.Roughness, 0.14f, 0.94f);
                metallic = Mathf.Clamp(row.Metalness, 0.0f, 0.95f);
            }
            else
            {
                // Legacy Blinn-Phong ColorSet: distinguish true metals (colored/high-reflectance) from glossy black leather!
                float diffLum = diff.X * 0.2126f + diff.Y * 0.7152f + diff.Z * 0.0722f;
                float specLum = spec.X * 0.2126f + spec.Y * 0.7152f + spec.Z * 0.0722f;
                float specChroma = MathF.Max(MathF.Abs(spec.X - spec.Y), MathF.Max(MathF.Abs(spec.Y - spec.Z), MathF.Abs(spec.X - spec.Z)));

                // Colored specular (gold/bronze/copper) or very high metallic reflectance (steel/buckles >= 0.65)
                bool isColoredMetal = specChroma > 0.08f && specLum > 0.25f;
                bool isBrightMetal = specLum >= 0.65f && diffLum <= 0.25f;
                metallic = isColoredMetal
                    ? Mathf.Clamp(0.55f + specLum * 0.35f, 0.55f, 0.90f)
                    : isBrightMetal
                        ? Mathf.Clamp((specLum - 0.55f) * 2.2f, 0.35f, 0.85f)
                        : 0.04f;

                float gloss = Mathf.Clamp(row.Gloss, 1f, 64f);
                roughness = Mathf.Clamp(1.0f - Mathf.Log(gloss) / Mathf.Log(64f) * 0.70f, 0.20f, 0.88f);
            }

            img.SetPixel(x, 0, new Color(Mathf.Max(0f, diff.X), Mathf.Max(0f, diff.Y), Mathf.Max(0f, diff.Z), roughness));
            img.SetPixel(x, 1, new Color(Mathf.Max(0f, spec.X), Mathf.Max(0f, spec.Y), Mathf.Max(0f, spec.Z), metallic));
            img.SetPixel(x, 2, new Color(Mathf.Max(0f, emis.X), Mathf.Max(0f, emis.Y), Mathf.Max(0f, emis.Z), 1f));
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static System.Numerics.Vector3 SrgbToLinear(RgbaColor c) => new(
        MathF.Pow(c.Rf, 2.2f),
        MathF.Pow(c.Gf, 2.2f),
        MathF.Pow(c.Bf, 2.2f));

    private static Color ToGodotColor(RgbaColor c) => new(c.Rf, c.Gf, c.Bf, c.Af);
}
