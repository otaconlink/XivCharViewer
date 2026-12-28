using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

public sealed class ModelDecoder
{
    private readonly GameDataService _data;
    private readonly DawntrailMdlParser _parser;
    private readonly PbdDeformer _pbd;
    private readonly EqpService _eqp;

    public ModelDecoder(
        GameDataService data,
        MaterialDecoder materials,
        PbdDeformer? pbd = null,
        EqpService? eqp = null)
    {
        _data = data;
        _parser = new DawntrailMdlParser(data, materials);
        _pbd = pbd ?? new PbdDeformer(data);
        _eqp = eqp ?? new EqpService(data);
    }

    public DecodedPart? DecodePart(
        string partSlot,
        string modelPath,
        int? targetRaceCode = null,
        int targetBodyId = 1,
        int materialVariant = 1,
        EquipmentSlot? equipmentSlot = null,
        IReadOnlySet<string>? hiddenAttributes = null,
        IReadOnlySet<string>? activeShapes = null)
    {
        // Merge Penumbra Atr manipulations (Entry=false hides attribute submesh; Entry=true forces visibility)
        IReadOnlySet<string>? effectiveHidden = hiddenAttributes;
        var modAtrs = _data.ModAttributeOverrides;
        if (modAtrs is { Count: > 0 })
        {
            var merged = hiddenAttributes is { Count: > 0 }
                ? new HashSet<string>(hiddenAttributes, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (attrName, visible) in modAtrs)
            {
                if (visible)
                    merged.Remove(attrName);
                else
                    merged.Add(attrName);
            }
            effectiveHidden = merged;
        }

        // Merge Penumbra Shp manipulations (Entry=true activates shape key; Entry=false disables it)
        IReadOnlySet<string>? effectiveShapes = activeShapes;
        var modShps = _data.ModShapeOverrides;
        if (modShps is { Count: > 0 })
        {
            var mergedShapes = activeShapes is { Count: > 0 }
                ? new HashSet<string>(activeShapes, StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (shapeName, active) in modShps)
            {
                if (active)
                    mergedShapes.Add(shapeName);
                else
                    mergedShapes.Remove(shapeName);
            }
            effectiveShapes = mergedShapes;
        }

        var part = _parser.DecodePart(
            partSlot, modelPath, targetRaceCode, targetBodyId,
            materialVariant, equipmentSlot, effectiveHidden, effectiveShapes);
        if (part is null)
            return null;

        // Apply PBD racial deformation whenever a shared mesh (e.g. c0201 body/gear or c0101 shared hair)
        // is worn by a different target race (e.g. Viera c1801, Elezen c0601, Miqo'te c0801, Au Ra c1401).
        if (targetRaceCode.HasValue && part.SourceRaceCode != targetRaceCode.Value)
        {
            foreach (var mesh in part.Meshes)
                _pbd.DeformMesh(mesh, part.SourceRaceCode, targetRaceCode.Value);
        }

        return part;
    }

    public List<DecodedPart> DecodeCharacter(CharacterState state, EquipmentCatalog? equipmentCatalog = null, GmpService? gmpService = null)
    {
        int targetRace = PathResolver.GetRaceCode(state.Clan, state.Gender);
        int targetBodyId = PathResolver.GetBodySkinMaterialId(state.Clan);
        var basePaths = PathResolver.ResolveCharacterModelPaths(_data, state);
        var parts = new List<DecodedPart>(8);

        // Determine whole-slot visibility from EQP (e.g. hooded cowls hiding Head, robes hiding Tail/Legs, helmets hiding Face/Hair/Viera Ears)
        bool tailVisible = PathResolver.HasTail(state.Clan) && !_eqp.DoesEquipmentHideTail(state);
        bool headHasMechVisor = state.Equipment.TryGetValue(EquipmentSlot.Head, out var headEqForVisor) &&
                                headEqForVisor.Item is not null &&
                                headEqForVisor.Item.CanBeEquippedBy(state.Clan, state.Gender) &&
                                (gmpService?.GetVisorEntry(headEqForVisor.Item.ModelId).HasMechanicalRotation ?? false);
        bool hideFullFace = _eqp.DoesHeadHideFace(state) && !(state.VisorOpen && headHasMechVisor);
        bool hideFullHair = _eqp.DoesHeadHideHair(state);
        bool hideVieraEars = _eqp.DoesHeadHideVieraEars(state);
        bool hideHeadSlot = _eqp.DoesBodyHideHead(state);
        bool hideHandsSlot = _eqp.DoesBodyHideHands(state);
        bool hideLegsSlot = _eqp.DoesBodyHideLegs(state);
        bool hideFeetSlot = _eqp.DoesLegsHideFeet(state);

        // Compute EQP anti-clipping + racial tail-hole hidden attribute sets
        var hiddenHeadAttrs = _eqp.GetHiddenAttributesForHead(state, tailVisible);
        var hiddenBodyAttrs = _eqp.GetHiddenAttributesForBody(state, tailVisible);
        var hiddenHandsAttrs = _eqp.GetHiddenAttributesForHands(state);
        var hiddenLegAttrs = _eqp.GetHiddenAttributesForLegs(state, tailVisible);
        var hiddenFeetAttrs = _eqp.GetHiddenAttributesForFeet(state);
        var hiddenHairAttrs = _eqp.GetHiddenAttributesForHair(state);
        var activeHairShapes = _eqp.GetActiveShapesForHair(state);

        // Build active Face Shape Keys (Jaw, Eye Shape, Iris Size, Eyebrows, Nose, Mouth)
        var faceShapes = BuildActiveFaceShapes(state);
        // Hide disabled Facial Feature submeshes (atr_fv_a..g) + helmet-hidden ears/horns (Miqo'te atr_top, Human atr_mim, Au Ra atr_hrn)
        var hiddenFaceAttrs = BuildHiddenFaceFeatureAttributes(state);
        foreach (var a in _eqp.GetHiddenAttributesForFace(state))
            hiddenFaceAttrs.Add(a);

        // 1. Non-equipment parts (Face, Hair, Tail, Ear)
        foreach (var slotName in new[] { "Face", "Hair", "Tail", "Ear" })
        {
            if (slotName == "Face" && hideFullFace)
                continue;
            if (slotName == "Hair" && hideFullHair)
                continue;
            if (slotName == "Tail" && !tailVisible)
                continue;
            if (slotName == "Ear" && hideVieraEars)
                continue;

            if (!basePaths.TryGetValue(slotName, out var path))
                continue;

            IReadOnlySet<string>? attrsToHide = slotName switch
            {
                "Hair" => hiddenHairAttrs,
                "Face" => hiddenFaceAttrs,
                _ => null
            };
            IReadOnlySet<string>? shapesToApply = slotName switch
            {
                "Face" => faceShapes,
                "Hair" => activeHairShapes,
                _ => null
            };
            var decoded = DecodePart(slotName, path, targetRace, targetBodyId, hiddenAttributes: attrsToHide, activeShapes: shapesToApply);
            if (decoded is not null && decoded.Meshes.Count > 0)
                parts.Add(decoded);
        }

        // 2. Equipment slots (Head, Body, Hands, Legs, Feet) — fall back to smallclothes e0000 when unequipped
        foreach (EquipmentSlot eqSlot in Enum.GetValues<EquipmentSlot>())
        {
            if (eqSlot == EquipmentSlot.Head && hideHeadSlot) continue;
            if (eqSlot == EquipmentSlot.Hands && hideHandsSlot) continue;
            if (eqSlot == EquipmentSlot.Legs && hideLegsSlot) continue;
            if (eqSlot == EquipmentSlot.Feet && hideFeetSlot) continue;

            var baseHiddenAttrs = eqSlot switch
            {
                EquipmentSlot.Head => hiddenHeadAttrs,
                EquipmentSlot.Body => hiddenBodyAttrs,
                EquipmentSlot.Hands => hiddenHandsAttrs,
                EquipmentSlot.Legs => hiddenLegAttrs,
                EquipmentSlot.Feet => hiddenFeetAttrs,
                _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            };

            var activeEqShapes = _eqp.GetActiveShapesForEquipment(state, eqSlot);

            state.Equipment.TryGetValue(eqSlot, out var eqState);
            var item = eqState?.Item;

            if (item is not null && item.CanBeEquippedBy(state.Clan, state.Gender))
            {
                var eqPath = PathResolver.ResolveEquipmentModelPath(_data, targetRace, item.ModelId, eqSlot);
                if (eqPath is not null)
                {
                    var (matVariant, imcAttrMask) = equipmentCatalog is not null
                        ? equipmentCatalog.ResolveVariantInfo(item.ModelId, eqSlot, item.VariantId)
                        : (Math.Max(1, (int)item.VariantId), (ushort)0x03FF);

                    // Merge IMC variant attribute visibility (atr_mv/tv/gv/dv/sv_a..j) with EQP & racial tail attributes
                    var hiddenAttrs = new HashSet<string>(baseHiddenAttrs, StringComparer.OrdinalIgnoreCase);
                    AddImcHiddenAttributes(hiddenAttrs, eqSlot, imcAttrMask);

                    var decoded = DecodePart(
                        $"Gear_{eqSlot}", eqPath, targetRace, targetBodyId,
                        matVariant, eqSlot, hiddenAttrs, activeEqShapes);
                    if (decoded is not null && decoded.Meshes.Count > 0)
                    {
                        if (equipmentCatalog is not null)
                        {
                            decoded.Dye1Color = eqState!.Dye1Id > 0 ? equipmentCatalog.GetDyeById(eqState.Dye1Id)?.Color : null;
                            decoded.Dye2Color = eqState!.Dye2Id > 0 ? equipmentCatalog.GetDyeById(eqState.Dye2Id)?.Color : null;
                        }
                        parts.Add(decoded);
                        continue;
                    }
                }
            }

            // Unequipped fallback: smallclothes (except Head, which is bare when unequipped)
            if (eqSlot != EquipmentSlot.Head)
            {
                string smallclothesKey = $"Body_{eqSlot.ToModelSuffix()}";
                if (basePaths.TryGetValue(smallclothesKey, out var scPath))
                {
                    var decoded = DecodePart(smallclothesKey, scPath, targetRace, targetBodyId, hiddenAttributes: baseHiddenAttrs, activeShapes: activeEqShapes);
                    if (decoded is not null && decoded.Meshes.Count > 0)
                        parts.Add(decoded);
                }
            }
        }

        // 3. Dawntrail 7.0+ Facewear (Glasses bonus slot — hidden beneath full-face helmets!)
        if (!hideFullFace && state.Facewear is { ModelId: > 0 } facewear)
        {
            var fwPath = PathResolver.ResolveEquipmentModelPath(_data, targetRace, facewear.ModelId, EquipmentSlot.Head);
            if (fwPath is not null)
            {
                var (matVariant, imcAttrMask) = equipmentCatalog is not null
                    ? equipmentCatalog.ResolveVariantInfo(facewear.ModelId, EquipmentSlot.Head, facewear.VariantId)
                    : (Math.Max(1, (int)facewear.VariantId), (ushort)0x03FF);

                var fwHidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                AddImcHiddenAttributes(fwHidden, EquipmentSlot.Head, imcAttrMask);

                var decodedFw = DecodePart("Gear_Facewear", fwPath, targetRace, targetBodyId, matVariant, EquipmentSlot.Head, fwHidden);
                if (decodedFw is not null && decodedFw.Meshes.Count > 0)
                    parts.Add(decodedFw);
            }
        }

        return parts;
    }

    private static void AddImcHiddenAttributes(HashSet<string> hidden, EquipmentSlot slot, ushort attrMask)
    {
        string prefix = slot switch
        {
            EquipmentSlot.Head => "atr_mv_",
            EquipmentSlot.Body => "atr_tv_",
            EquipmentSlot.Hands => "atr_gv_",
            EquipmentSlot.Legs => "atr_dv_",
            EquipmentSlot.Feet => "atr_sv_",
            _ => string.Empty
        };
        if (string.IsNullOrEmpty(prefix))
            return;

        for (int i = 0; i < 10; i++)
        {
            if (((attrMask >> i) & 1) == 0)
                hidden.Add(prefix + (char)('a' + i));
        }
    }

    private static HashSet<string> BuildActiveFaceShapes(CharacterState state)
    {
        var shapes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        AddIndexedShape(shapes, "shp_chk_", state.Jaw);
        AddIndexedShape(shapes, "shp_eye_", state.EyeShape);
        AddIndexedShape(shapes, "shp_irs_", state.IrisSize);
        AddIndexedShape(shapes, "shp_brw_", state.Eyebrows);
        AddIndexedShape(shapes, "shp_nse_", state.Nose);
        AddIndexedShape(shapes, "shp_mth_", state.Mouth);
        return shapes;
    }

    private static void AddIndexedShape(HashSet<string> shapes, string prefix, int index)
    {
        if (index <= 0 || index > 26)
            return;
        char letter = (char)('a' + (index - 1));
        shapes.Add(prefix + letter);
    }

    private static HashSet<string> BuildHiddenFaceFeatureAttributes(CharacterState state)
    {
        var hidden = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < 7; i++)
        {
            if ((state.FacialFeatureMask & (1 << i)) == 0)
                hidden.Add($"atr_fv_{(char)('a' + i)}");
        }
        return hidden;
    }
}
