using Godot;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Godot.Rendering;

public readonly record struct AssembleStats(
    int Meshes,
    int Vertices,
    int Triangles,
    float TotalHeight,
    float FaceCenterY,
    Skeleton3D? Skeleton3D);

public sealed class CharacterAssembler
{
    private readonly Node3D _characterRoot;
    private readonly Shader? _skinShader;
    private readonly Shader? _hairShader;
    private readonly Shader? _hair2SidedShader;
    private readonly Shader? _hairAlphaShader;
    private readonly Shader? _eyeShader;
    private readonly Shader? _gearShader;
    private readonly Shader? _gear2SidedShader;
    private readonly Shader? _tattooShader;
    private readonly List<ShaderMaterial> _headGearMaterials = new();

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

                var arrayMesh = MeshBuilder.CreateArrayMesh(mesh, skeleton, part.PartSlot);
                if (arrayMesh.GetSurfaceCount() == 0)
                    continue;

                var mat = BuildMaterial(part, mesh, state, facePaintTex);
                if (part.EquipmentSlot == EquipmentSlot.Head && mat is ShaderMaterial headSm && headSm.Shader == _gearShader)
                    _headGearMaterials.Add(headSm);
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
                meshParent.AddChild(instance);

                if (skel3D is not null)
                    instance.Skeleton = new NodePath("..");

                meshCount++;
                totalVerts += mesh.Positions.Length;
                totalTris += mesh.Indices.Length / 3;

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

        float faceCenterY = (faceMinY < faceMaxY)
            ? (faceMinY + faceMaxY) * 0.5f * heightScale
            : maxY * 0.88f * heightScale;

        return new AssembleStats(meshCount, totalVerts, totalTris, maxY * heightScale, faceCenterY, skel3D);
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

        // 4. Equipment / Glamour & Hair Accessories with ColorSet + 2-Channel Dyes
        // Honor official MTRL HideBackfaces (0x01) flag: double-shell capes/coats/skirts set HideBackfaces=true (cull_back)
        // so opposite-winding inner linings never Z-fight/flicker; single-sheet 2-sided fabrics use _gear2SidedShader (cull_disabled).
        if (_gearShader is not null && (part.EquipmentSlot.HasValue || isHairAccessory || mesh.Material?.ColorSetRows is not null))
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
