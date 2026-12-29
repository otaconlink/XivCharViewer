using XivViewer.Core.Models;
using XivViewer.Core.Services;

namespace XivViewer.Core.Decoders;

public sealed class ModelDecoder
{
    private readonly GameDataService _data;
    private readonly DawntrailMdlParser _parser;
    private readonly PbdDeformer _pbd;
    private readonly EqpService _eqp;
    private readonly AtchService _atch;
    private readonly SkeletonDecoder _skeletons;

    public ModelDecoder(
        GameDataService data,
        MaterialDecoder materials,
        PbdDeformer? pbd = null,
        EqpService? eqp = null,
        AtchService? atch = null,
        SkeletonDecoder? skeletons = null)
    {
        _data = data;
        _parser = new DawntrailMdlParser(data, materials);
        _pbd = pbd ?? new PbdDeformer(data);
        _eqp = eqp ?? new EqpService(data);
        _atch = atch ?? new AtchService(data);
        _skeletons = skeletons ?? new SkeletonDecoder(data);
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

        // 4. Accessories (Earrings, Necklace, Bracelets, Right Ring, Left Ring — skinned to character skeleton + PBD deformed)
        foreach (AccessorySlot accSlot in Enum.GetValues<AccessorySlot>())
        {
            if (accSlot == AccessorySlot.Ears && hideFullFace)
                continue;

            if (!state.Accessories.TryGetValue(accSlot, out var accState) || accState.Item is null)
                continue;

            var acc = accState.Item;
            if (!acc.CanBeEquippedBy(state.Clan, state.Gender))
                continue;

            var accPath = PathResolver.ResolveAccessoryModelPath(_data, targetRace, acc.ModelId, accSlot);
            if (accPath is null)
                continue;

            var (matVariant, _) = equipmentCatalog is not null
                ? equipmentCatalog.ResolveAccessoryVariantInfo(acc.ModelId, accSlot, acc.VariantId)
                : (Math.Max(1, (int)acc.VariantId), (ushort)0x03FF);

            var decodedAcc = DecodePart($"Acc_{accSlot}", accPath, targetRace, targetBodyId, matVariant);
            if (decodedAcc is not null && decodedAcc.Meshes.Count > 0)
            {
                decodedAcc.UseGearShader = true;
                if (equipmentCatalog is not null)
                {
                    decodedAcc.Dye1Color = accState.Dye1Id > 0 ? equipmentCatalog.GetDyeById(accState.Dye1Id)?.Color : null;
                    decodedAcc.Dye2Color = accState.Dye2Id > 0 ? equipmentCatalog.GetDyeById(accState.Dye2Id)?.Color : null;
                }
                parts.Add(decodedAcc);
            }
        }

        // 5. Weapons (Main Hand, optional dual-wield/scabbard SubModel, and Off Hand / Shield — rigidly attached to weapon bones)
        if (state.MainHand.Item is { } mh && mh.CanBeEquippedBy(state.Clan, state.Gender))
        {
            var profile = AtchService.GetWeaponProfile(mh);
            bool hideMainWhenSheathed = state.WeaponsSheathed && profile.HideWhenSheathed;

            if (!hideMainWhenSheathed)
            {
                var decodedMh = DecodeAttachedWeapon(
                    "Weapon_MainHand", mh.MainWeaponId, mh.MainBodyId, mh.MainVariantId,
                    state.MainHand.Dye1Id, state.MainHand.Dye2Id,
                    state.WeaponsSheathed, profile.FallbackAnimModelId, equipmentCatalog);
                if (decodedMh is not null)
                {
                    var drawnMh = ResolveMainHandAttachment(targetRace, mh, profile, decodedMh, sheathed: false);
                    var sheathedMh = ResolveMainHandAttachment(targetRace, mh, profile, decodedMh, sheathed: true);
                    var activeMh = state.WeaponsSheathed ? sheathedMh : drawnMh;

                    decodedMh.HideWeaponWhenSheathed = profile.HideWhenSheathed || sheathedMh.Scale.X <= 0.001f;
                    decodedMh.DrawnAttachBoneName = drawnMh.Bone;
                    decodedMh.DrawnAttachLocalPosition = drawnMh.Pos;
                    decodedMh.DrawnAttachLocalRotation = drawnMh.Rot;
                    decodedMh.DrawnAttachLocalScale = drawnMh.Scale;
                    decodedMh.SheathedAttachBoneName = sheathedMh.Bone;
                    decodedMh.SheathedAttachLocalPosition = sheathedMh.Pos;
                    decodedMh.SheathedAttachLocalRotation = sheathedMh.Rot;
                    decodedMh.SheathedAttachLocalScale = sheathedMh.Scale;

                    if (activeMh.Scale.X > 0.001f)
                    {
                        decodedMh.AttachBoneName = activeMh.Bone;
                        decodedMh.AttachLocalPosition = activeMh.Pos;
                        decodedMh.AttachLocalRotation = activeMh.Rot;
                        decodedMh.AttachLocalScale = activeMh.Scale;
                        parts.Add(decodedMh);
                    }
                }

                // Dual-wield / paired sub-weapon (Monk Fists, Ninja Daggers, Viper Twinblades, SAM Scabbard, MCH Aetherotransformer, BRD Quiver, RDM Focus, AST Cardholder, PCT Palette)
                if (mh.HasSubModel)
                {
                    var decodedSub = DecodeAttachedWeapon(
                        "Weapon_MainSub", mh.SubWeaponId, mh.SubBodyId, mh.SubVariantId,
                        state.MainHand.Dye1Id, state.MainHand.Dye2Id,
                        state.WeaponsSheathed || profile.SubAlwaysSheathed, profile.FallbackAnimModelId, equipmentCatalog);
                    if (decodedSub is not null)
                    {
                        var drawnSub = ResolveSubWeaponAttachment(targetRace, mh, profile, sheathed: false);
                        var sheathedSub = ResolveSubWeaponAttachment(targetRace, mh, profile, sheathed: true);
                        var activeSub = state.WeaponsSheathed ? sheathedSub : drawnSub;

                        decodedSub.HideWeaponWhenSheathed = profile.HideWhenSheathed || sheathedSub.Scale.X <= 0.001f;
                        decodedSub.WeaponAlwaysSheathed = profile.SubAlwaysSheathed;
                        decodedSub.DrawnAttachBoneName = drawnSub.Bone;
                        decodedSub.DrawnAttachLocalPosition = drawnSub.Pos;
                        decodedSub.DrawnAttachLocalRotation = drawnSub.Rot;
                        decodedSub.DrawnAttachLocalScale = drawnSub.Scale;
                        decodedSub.SheathedAttachBoneName = sheathedSub.Bone;
                        decodedSub.SheathedAttachLocalPosition = sheathedSub.Pos;
                        decodedSub.SheathedAttachLocalRotation = sheathedSub.Rot;
                        decodedSub.SheathedAttachLocalScale = sheathedSub.Scale;

                        if (activeSub.Scale.X > 0.001f)
                        {
                            decodedSub.AttachBoneName = activeSub.Bone;
                            decodedSub.AttachLocalPosition = activeSub.Pos;
                            decodedSub.AttachLocalRotation = activeSub.Rot;
                            decodedSub.AttachLocalScale = activeSub.Scale;
                            parts.Add(decodedSub);
                        }
                    }
                }
            }
        }

        if (state.OffHand.Item is { } oh && oh.CanBeEquippedBy(state.Clan, state.Gender))
        {
            // Avoid overlapping a manual Off Hand with a two-handed / dual-wield Main Hand sub-model
            bool mhHasSub = state.MainHand.Item?.HasSubModel == true;
            if (!mhHasSub)
            {
                var ohProfile = AtchService.GetWeaponProfile(oh);
                var decodedOh = DecodeAttachedWeapon(
                    "Weapon_OffHand", oh.MainWeaponId, oh.MainBodyId, oh.MainVariantId,
                    state.OffHand.Dye1Id, state.OffHand.Dye2Id,
                    state.WeaponsSheathed, ohProfile.FallbackAnimModelId, equipmentCatalog);
                if (decodedOh is not null)
                {
                    var drawnOh = ResolveOffHandAttachment(targetRace, oh, sheathed: false);
                    var sheathedOh = ResolveOffHandAttachment(targetRace, oh, sheathed: true);
                    var activeOh = state.WeaponsSheathed ? sheathedOh : drawnOh;

                    decodedOh.HideWeaponWhenSheathed = sheathedOh.Scale.X <= 0.001f;
                    decodedOh.DrawnAttachBoneName = drawnOh.Bone;
                    decodedOh.DrawnAttachLocalPosition = drawnOh.Pos;
                    decodedOh.DrawnAttachLocalRotation = drawnOh.Rot;
                    decodedOh.DrawnAttachLocalScale = drawnOh.Scale;
                    decodedOh.SheathedAttachBoneName = sheathedOh.Bone;
                    decodedOh.SheathedAttachLocalPosition = sheathedOh.Pos;
                    decodedOh.SheathedAttachLocalRotation = sheathedOh.Rot;
                    decodedOh.SheathedAttachLocalScale = sheathedOh.Scale;

                    if (activeOh.Scale.X > 0.001f)
                    {
                        decodedOh.AttachBoneName = activeOh.Bone;
                        decodedOh.AttachLocalPosition = activeOh.Pos;
                        decodedOh.AttachLocalRotation = activeOh.Rot;
                        decodedOh.AttachLocalScale = activeOh.Scale;
                        parts.Add(decodedOh);
                    }
                }
            }
        }

        // 6. Fashion Accessories / Ornaments (Wings, Parasols, Backpacks, Spectacles, Lanterns, etc.)
        if (state.FashionAccessory is { ModelId: > 0 } orn)
        {
            var ornPath = PathResolver.GetOrnamentModelPath(orn.ModelId, orn.BodyId);
            if (_data.FileExists(ornPath))
            {
                var (matVariant, _) = equipmentCatalog is not null
                    ? equipmentCatalog.ResolveOrnamentVariantInfo(orn.ModelId, orn.BodyId, orn.VariantId)
                    : (Math.Max(1, (int)orn.VariantId), (ushort)0x03FF);

                var decodedOrn = _parser.DecodePart("Fashion_Ornament", ornPath, materialVariant: matVariant);
                if (decodedOrn is not null && decodedOrn.Meshes.Count > 0)
                {
                    var (ornBone, ornPos, ornRot) = ResolveOrnamentAttachment(orn.AttachmentPoint);
                    decodedOrn.UseGearShader = true;
                    decodedOrn.AttachBoneName = ornBone;
                    decodedOrn.AttachLocalPosition = ornPos;
                    decodedOrn.AttachLocalRotation = ornRot;
                    parts.Add(decodedOrn);
                }
            }
        }

        return parts;
    }

    /// <summary>
    /// Decodes an emote prop weapon model referenced by C198 in a .pap TMB timeline
    /// (e.g. Devour Taco w9901b0041, Eat Pizza w9901b0033, Drink Tea w9088b0001, Read w1961b0001, Tomestone w1960b0001).
    /// </summary>
    public DecodedPart? DecodeEmoteProp(EmotePropSpec prop, int targetRaceCode = 101, EquipmentCatalog? equipmentCatalog = null)
    {
        var part = DecodeAttachedWeapon(
            $"EmoteProp_w{prop.WeaponId:D4}b{prop.BodyId:D4}",
            prop.WeaponId,
            prop.BodyId,
            prop.VariantId,
            dye1Id: 0,
            dye2Id: 0,
            sheathed: false,
            fallbackAnimModelId: prop.WeaponId,
            equipmentCatalog: equipmentCatalog);

        if (part is null)
            return null;

        // Apply official per-race hand-held item scale from cXXXX.atch (e.g. 0.85 for Miqo'te F, 0.65 for Lalafell, 1.00 for Hyur M)
        // so emote props (Taco, Bouquet, Mug, Pizza, Tea, Book) match the character's hands and proportions accurately!
        var atchRef = _atch.GetTransform(targetRaceCode, "swd", sheathed: false);
        float s = atchRef.HasValue && atchRef.Value.Scale.X > 0.25f
            ? Math.Clamp(atchRef.Value.Scale.X, 0.55f, 1.25f)
            : 1.0f;

        part.IsWeaponPart = false;
        part.AttachBoneName = prop.AttachBoneName;
        part.AttachLocalPosition = System.Numerics.Vector3.Zero;
        part.AttachLocalRotation = System.Numerics.Quaternion.Identity;
        part.AttachLocalScale = new System.Numerics.Vector3(s, s, s);
        return part;
    }

    private DecodedPart? DecodeAttachedWeapon(
        string slotTag,
        ushort weaponId,
        ushort bodyId,
        ushort variantId,
        uint dye1Id,
        uint dye2Id,
        bool sheathed,
        ushort fallbackAnimModelId,
        EquipmentCatalog? equipmentCatalog)
    {
        var path = PathResolver.GetWeaponModelPath(weaponId, bodyId);
        if (!_data.FileExists(path))
            return null;

        int matVariant = Math.Max(1, (int)variantId);
        ushort vfxId = 0;
        if (equipmentCatalog is not null)
        {
            var imcInfo = equipmentCatalog.ResolveWeaponImcInfo(weaponId, bodyId, variantId);
            matVariant = imcInfo.MaterialVariant;
            vfxId = imcInfo.VfxId;
        }

        // Decode raw weapon geometry WITHOUT racial PBD deformation
        var part = _parser.DecodePart(slotTag, path, materialVariant: matVariant);
        if (part is null || part.Meshes.Count == 0)
            return null;

        part.UseGearShader = true;
        part.IsWeaponPart = true;
        part.IsSheathedWeapon = sheathed;
        part.WeaponModelId = weaponId;
        part.WeaponBodyId = bodyId;
        part.FallbackWeaponModelId = fallbackAnimModelId;

        // Attach the weapon's own skeleton when it has animated moving parts (Grimoire pages, Bow limbs, AST rings, Scythe blade, etc.)
        var wepSkel = _skeletons.GetWeaponSkeleton(weaponId, bodyId);
        if (wepSkel is not null && wepSkel.Bones.Count > 2)
            part.WeaponSkeleton = wepSkel;

        if (vfxId > 0)
        {
            var decodedVfx = AvfxGlowDecoder.DecodeWeaponVfx(_data, weaponId, bodyId, vfxId);
            part.DrawnWeaponVfx = decodedVfx;
            if (!sheathed)
                part.WeaponVfx = decodedVfx;
        }

        if (equipmentCatalog is not null)
        {
            part.Dye1Color = dye1Id > 0 ? equipmentCatalog.GetDyeById(dye1Id)?.Color : null;
            part.Dye2Color = dye2Id > 0 ? equipmentCatalog.GetDyeById(dye2Id)?.Color : null;
        }
        return part;
    }

    private (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot, System.Numerics.Vector3 Scale) ResolveMainHandAttachment(
        int raceCode,
        WeaponItem weapon,
        AtchService.WeaponProfile profile,
        DecodedPart decoded,
        bool sheathed)
    {
        var atch = _atch.GetTransform(raceCode, profile.MainAtchTag, sheathed);
        if (atch.HasValue && !string.IsNullOrEmpty(atch.Value.BoneName))
            return (atch.Value.BoneName, atch.Value.Position, atch.Value.Rotation, atch.Value.Scale);

        bool isBow = weapon.CategoryName.Contains("Archer", StringComparison.OrdinalIgnoreCase);
        if (!sheathed)
            return (isBow ? "n_buki_l" : "n_buki_r", System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One);

        var (b, p, r) = LeftHipTrailing();
        return (b, p, r, new System.Numerics.Vector3(0.75f));
    }

    private (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot, System.Numerics.Vector3 Scale) ResolveSubWeaponAttachment(
        int raceCode,
        WeaponItem mainWeapon,
        AtchService.WeaponProfile profile,
        bool sheathed)
    {
        // Paired sub-accessories that stay holstered even while drawn (SAM Saya scabbard, MCH Aetherotransformer, BRD Quiver, AST Cardholder)
        if (profile.SubAlwaysSheathed)
        {
            var atchFixed = _atch.GetTransform(raceCode, profile.SubAtchTag, sheathed: true);
            if (atchFixed.HasValue && !string.IsNullOrEmpty(atchFixed.Value.BoneName))
                return (atchFixed.Value.BoneName, atchFixed.Value.Position, atchFixed.Value.Rotation, atchFixed.Value.Scale);
        }

        // Distinct off-hand .atch tags (VPR 'bll', RDM 'orb', PCT 'plt')
        bool isMirroredTwin = profile.SubAtchTag.Equals(profile.MainAtchTag, StringComparison.OrdinalIgnoreCase);
        if (!isMirroredTwin && !string.IsNullOrEmpty(profile.SubAtchTag))
        {
            var atchSub = _atch.GetTransform(raceCode, profile.SubAtchTag, sheathed);
            if (atchSub.HasValue && !string.IsNullOrEmpty(atchSub.Value.BoneName))
                return (atchSub.Value.BoneName, atchSub.Value.Position, atchSub.Value.Rotation, atchSub.Value.Scale);
        }

        // Mirrored dual-wield twins (Monk fists 'clw', Ninja daggers 'dgr', Dancer chakrams 'chk')
        var mainAtch = _atch.GetTransform(raceCode, profile.MainAtchTag, sheathed);
        if (!sheathed)
        {
            var scale = mainAtch?.Scale ?? System.Numerics.Vector3.One;
            return ("n_buki_l", System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, scale);
        }

        if (mainAtch.HasValue && !string.IsNullOrEmpty(mainAtch.Value.BoneName))
        {
            string mirroredBone = MirrorLeftRightBone(mainAtch.Value.BoneName);
            var pos = mainAtch.Value.Position;
            pos.Z = -pos.Z;
            return (mirroredBone, pos, mainAtch.Value.Rotation, mainAtch.Value.Scale);
        }

        var (fbBone, fbPos, fbRot) = RightHipTrailing();
        return (fbBone, fbPos, fbRot, new System.Numerics.Vector3(0.75f));
    }

    private (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot, System.Numerics.Vector3 Scale) ResolveOffHandAttachment(
        int raceCode,
        WeaponItem offHand,
        bool sheathed)
    {
        string tag = offHand.IsShield ? "sld" : AtchService.GetWeaponProfile(offHand).MainAtchTag;
        var atch = _atch.GetTransform(raceCode, tag, sheathed);
        if (atch.HasValue && !string.IsNullOrEmpty(atch.Value.BoneName))
            return (atch.Value.BoneName, atch.Value.Position, atch.Value.Rotation, atch.Value.Scale);

        if (!sheathed)
            return (offHand.IsShield ? "n_buki_tate_l" : "n_buki_l", System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity, System.Numerics.Vector3.One);

        var (b, p, r) = RightHipTrailing();
        return (b, p, r, new System.Numerics.Vector3(0.75f));
    }

    private static string MirrorLeftRightBone(string bone)
    {
        if (bone.EndsWith("_r", StringComparison.OrdinalIgnoreCase))
            return bone[..^2] + "_l";
        if (bone.EndsWith("_l", StringComparison.OrdinalIgnoreCase))
            return bone[..^2] + "_r";
        return bone;
    }

    /// <summary>
    /// j_buki_kosi_l rest axes: X=Back, Y=Up, Z=Left -> hilt at front-left hip, blade (+Y) trailing Back-Down.
    /// </summary>
    private static (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot) LeftHipTrailing()
    {
        var colY = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(0.88f, -0.47f, 0f));
        var colZ = new System.Numerics.Vector3(0f, 0f, 1f);
        var colX = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(colY, colZ));
        return ("j_buki_kosi_l", new System.Numerics.Vector3(0f, 0f, 0.02f), QuatFromBoneBasis(colX, colY, colZ));
    }

    /// <summary>
    /// j_buki_kosi_r rest axes: X=Back, Y=Up, Z=Left -> hilt at front-right hip, blade (+Y) trailing Back-Down.
    /// </summary>
    private static (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot) RightHipTrailing()
    {
        var colY = System.Numerics.Vector3.Normalize(new System.Numerics.Vector3(0.88f, -0.47f, 0f));
        var colZ = new System.Numerics.Vector3(0f, 0f, -1f);
        var colX = System.Numerics.Vector3.Normalize(System.Numerics.Vector3.Cross(colY, colZ));
        return ("j_buki_kosi_r", new System.Numerics.Vector3(0f, 0f, -0.02f), QuatFromBoneBasis(colX, colY, colZ));
    }

    private static (string Bone, System.Numerics.Vector3 Pos, System.Numerics.Quaternion Rot) ResolveOrnamentAttachment(byte attachPoint)
    {
        // j_sebo_c rest axes: X=Up, Y=Forward, Z=Left -> align upright (X=Left, Y=Up, Z=Forward) via cols (0,0,1), (1,0,0), (0,1,0)
        var spineUpright = QuatFromBoneBasis(
            new System.Numerics.Vector3(0, 0, 1),
            new System.Numerics.Vector3(1, 0, 0),
            new System.Numerics.Vector3(0, 1, 0));

        // j_kao rest axes: X=Forward, Y=Down, Z=Left -> align upright (X=Left, Y=Up, Z=Forward) via cols (0,0,1), (0,-1,0), (1,0,0)
        var headUpright = QuatFromBoneBasis(
            new System.Numerics.Vector3(0, 0, 1),
            new System.Numerics.Vector3(0, -1, 0),
            new System.Numerics.Vector3(1, 0, 0));

        // n_buki_r rest axes: X=(0.71,0.71,0), Y=(0,0,1), Z=(0.71,-0.71,0) -> align Parasol/Torch pole (+Y) straight up (+Y_world)
        const float InvSqrt2 = 0.70710678f;
        var handUpright = QuatFromBoneBasis(
            new System.Numerics.Vector3(InvSqrt2, 0, InvSqrt2),
            new System.Numerics.Vector3(InvSqrt2, 0, -InvSqrt2),
            new System.Numerics.Vector3(0, 1, 0));

        return attachPoint switch
        {
            // Wings (Angel, Fallen Angel, Archangel, Diabolos, Pixie, Statice, etc.)
            2 or 3 or 6 => ("j_sebo_c", new System.Numerics.Vector3(0.03f, -0.09f, 0f), spineUpright),
            // Backpacks (Knapsack, Pelupack, Otter Pack)
            9 => ("j_sebo_c", new System.Numerics.Vector3(0.0f, -0.02f, 0f), spineUpright),
            // False Spectacles / Glasses ornaments
            5 or 7 or 8 => ("j_kao", new System.Numerics.Vector3(0.095f, -0.085f, 0f), headUpright),
            // Arm-mounted (Avalanche Gatling Gun)
            11 => ("n_buki_r", System.Numerics.Vector3.Zero, System.Numerics.Quaternion.Identity),
            // Parasols, Umbrellas, Torch, Lantern, Pitchfork, Shovel (held upright in right hand)
            _ => ("n_buki_r", System.Numerics.Vector3.Zero, handUpright)
        };
    }

    /// <summary>
    /// Builds a unit quaternion from 3 orthonormal column vectors expressed in target bone local space
    /// (column 0 = where model +X points, column 1 = where model +Y points, column 2 = where model +Z points).
    /// </summary>
    private static System.Numerics.Quaternion QuatFromBoneBasis(
        System.Numerics.Vector3 colX,
        System.Numerics.Vector3 colY,
        System.Numerics.Vector3 colZ)
    {
        // System.Numerics.Matrix4x4 uses row-vector convention (transpose of column-vector basis)
        var m = new System.Numerics.Matrix4x4(
            colX.X, colX.Y, colX.Z, 0,
            colY.X, colY.Y, colY.Z, 0,
            colZ.X, colZ.Y, colZ.Z, 0,
            0, 0, 0, 1);
        return System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.CreateFromRotationMatrix(m));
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
