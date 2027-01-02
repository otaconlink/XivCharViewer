using XivViewer.Core.Decoders;
using XivViewer.Core.Models;
using XivViewer.Core.Services;

string gameDir = args.Length > 0 && Directory.Exists(args[0])
    ? args[0]
    : GameDataService.AutoDetectGamePath()
      ?? throw new DirectoryNotFoundException("Instalação local do FFXIV não encontrada. Passe o caminho como argumento.");
using var game = new GameDataService(gameDir);

var texDec = new TextureDecoder(game);
var matDec = new MaterialDecoder(game, texDec);
var modelDec = new ModelDecoder(game, matDec);
var catalog = new CharacterCatalog(game);
var palettes = new CharacterPaletteService(game);
var equipment = new EquipmentCatalog(game);
var skelDec = new SkeletonDecoder(game);
var emotes = new EmoteCatalog(game);
var splineDec = new HavokSplineDecoder(game, skelDec);

int passed = 0;
void Assert(bool cond, string msg)
{
    if (!cond) throw new Exception($"ASSERTION FAILED: {msg}");
    passed++;
    Console.WriteLine($"  [OK] {msg}");
}

Console.WriteLine("=== XivViewer.Core Full Validation Suite ===");

// 1. Character Decoding & Race Coverage (Miqo'te Female default)
var state = new CharacterState
{
    Clan = XivClan.SeekerOfTheSun,
    Gender = XivGender.Female,
    FaceId = 1,
    HairId = 103,
    TailOrEarId = 1
};
var baseParts = modelDec.DecodeCharacter(state, equipment);
Assert(baseParts.Count >= 6, $"Miqo'te F base character decoded ({baseParts.Count} parts)");

// 2. Hair Accessory Detection (hair with accessory mesh e.g. h0103 or h0115)
var hairPart = baseParts.FirstOrDefault(p => p.PartSlot == "Hair");
Assert(hairPart is not null && hairPart.Meshes.Count > 0, $"Hair h0103 loaded ({hairPart?.Meshes.Count} meshes)");
bool hasHairShader = hairPart!.Meshes.Any(m => m.Material?.ShaderPackageName?.Contains("hair", StringComparison.OrdinalIgnoreCase) == true);
Assert(hasHairShader, "Hair mesh resolves hair.shpk material");
var h0103Mat = hairPart!.Meshes.First(m => m.MaterialName.Contains("_hir_")).Material!;
Assert(h0103Mat.HideBackfaces, "Hair h0103 reads MTRL HideBackfaces=true (cull_back)");
var h0119Mat = matDec.Decode("chara/human/c0201/obj/hair/h0119/material/v0001/mt_c0201h0119_hir_a.mtrl")!;
Assert(!h0119Mat.HideBackfaces, "Hair h0119 reads MTRL HideBackfaces=false (2-sided)");

// 3. Phase 4: Face Shape Keys (Morph Targets: Jaw, EyeShape, IrisSize, Eyebrows, Nose, Mouth)
var baseFaceMesh = baseParts.First(p => p.PartSlot == "Face").Meshes[0];
int[] baseFaceIndices = (int[])baseFaceMesh.Indices.Clone();
// Verify UV0 vs UV1 symmetry on left (+X) vs right (-X) face vertices
var leftV = Enumerable.Range(0, baseFaceMesh.Positions.Length).First(i => baseFaceMesh.Positions[i].X > 0.04f && baseFaceMesh.Positions[i].Z > 0.03f);
var rightV = Enumerable.Range(0, baseFaceMesh.Positions.Length).First(i => baseFaceMesh.Positions[i].X < -0.04f && baseFaceMesh.Positions[i].Z > 0.03f);
Console.WriteLine($"  [INFO] Face Left(+X) UV0=({baseFaceMesh.UV0[leftV].X:F2},{baseFaceMesh.UV0[leftV].Y:F2}) UV1=({baseFaceMesh.UV1[leftV].X:F2},{baseFaceMesh.UV1[leftV].Y:F2}) | Right(-X) UV0=({baseFaceMesh.UV0[rightV].X:F2},{baseFaceMesh.UV0[rightV].Y:F2}) UV1=({baseFaceMesh.UV1[rightV].X:F2},{baseFaceMesh.UV1[rightV].Y:F2})");

state.EyeShape = 2;
state.Jaw = 2;
state.IrisSize = 1;
state.Eyebrows = 2;
state.Nose = 2;
state.Mouth = 2;
var morphedParts = modelDec.DecodeCharacter(state, equipment);
var morphedFaceMesh = morphedParts.First(p => p.PartSlot == "Face").Meshes[0];
int changedIndices = 0;
for (int i = 0; i < Math.Min(baseFaceIndices.Length, morphedFaceMesh.Indices.Length); i++)
    if (baseFaceIndices[i] != morphedFaceMesh.Indices[i]) changedIndices++;
Assert(changedIndices > 50, $"Face Shape Keys actively remapped {changedIndices} triangle indices");

// 4. Phase 4: Facial Features (atr_fv_a..g) toggling
int trisNoFeatures = morphedParts.First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);
state.FacialFeatureMask = 0b1111111; // Enable all 7 facial features
var featParts = modelDec.DecodeCharacter(state, equipment);
int trisWithFeatures = featParts.First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);
Assert(trisWithFeatures > trisNoFeatures, $"FacialFeatureMask toggles atr_fv_a..g geometry ({trisNoFeatures} -> {trisWithFeatures} tris)");

// 5. Phase 4: BC4 (0x6120) Face Paint Decal Decoding
var facePaints = catalog.GetFacePaintOptions(state.Clan, state.Gender);
Assert(facePaints.Count > 10, $"Face Paint catalog loaded ({facePaints.Count} options)");
var decal1 = catalog.DecodeFacePaintDecal(facePaints[1].Id);
Assert(decal1 is not null && decal1.Width == 256 && decal1.Height == 256, $"BC4 Face Paint decal #{facePaints[1].Id} decoded ({decal1?.Width}x{decal1?.Height})");
int nonZeroPixels = 0;
for (int i = 0; i < decal1!.RgbaData.Length; i += 4)
    if (decal1.RgbaData[i] > 10) nonZeroPixels++;
Assert(nonZeroPixels > 100, $"BC4 Face Paint decal has {nonZeroPixels} visible pixels");

// 6. Phase 4: Creator Limits, Facial Feature Icons, Palettes & Racial Scaling
var limits = catalog.GetCreatorLimits(state.Clan, state.Gender);
Assert(limits.HasBust && limits.HasTailOrEarLength && limits.EyeShapeCount >= 4 && limits.JawCount >= 4,
    $"Creator limits valid (Jaw={limits.JawCount}, Eye={limits.EyeShapeCount}, Brow={limits.EyebrowsCount}, Nose={limits.NoseCount}, Mouth={limits.MouthCount})");
var ffOpts = catalog.GetFacialFeatureOptions(state.Clan, state.Gender, 0);
Assert(ffOpts.Count == 7 && ffOpts.Any(f => f.IconId > 0), $"7 official Facial Feature icons resolved");

Assert(palettes.GetLipPalette(dark: false).Length == 96 && palettes.GetLipPalette(dark: true).Length == 96, "Lip Light/Dark 96-color palettes loaded");
Assert(palettes.GetFacePaintPalette(dark: false).Length == 96 && palettes.GetFacePaintPalette(dark: true).Length == 96, "Face Paint Light/Dark 96-color palettes loaded");
Assert(palettes.GetTattooPalette().Length == 192, "Tattoo / Facial Feature 192-color palette loaded");

float hMin = palettes.ComputeHeightScale(state.Clan, state.Gender, 0);
float hMid = palettes.ComputeHeightScale(state.Clan, state.Gender, 50);
float hMax = palettes.ComputeHeightScale(state.Clan, state.Gender, 100);
Assert(hMin < hMid && Math.Abs(hMid - 1.0f) < 0.001f && hMax > hMid, $"Height scale monotonic ({hMin:F3} < {hMid:F3} < {hMax:F3})");

var bustMin = palettes.ComputeBustScale(state.Clan, state.Gender, 0);
var bustMax = palettes.ComputeBustScale(state.Clan, state.Gender, 100);
Assert(bustMax.Y > bustMin.Y && bustMax.Z > bustMin.Z, $"Bust scale valid (min={bustMin}, max={bustMax})");

// 7. Equipment, Skeletons & Emotes sanity
int bodyCount = equipment.GetItemCount(EquipmentSlot.Body);
Assert(bodyCount > 2000, $"Equipment catalog loaded ({bodyCount} body items)");
var skel = skelDec.GetCombinedSkeleton(PathResolver.GetRaceCode(state.Clan, state.Gender), state.FaceId);
Assert(skel is not null && skel.Bones.Count > 150, $"Combined Body+Face skeleton decoded ({skel?.Bones.Count} bones)");
var blink = splineDec.DecodeFacialClip(801, skel!.FaceSkeletonId, "cfxb_blink1", "Blink");
Assert(blink is not null && blink.Tracks.Count > 10, $"Facial clip cfxb_blink1 decoded ({blink?.Tracks.Count} tracks)");
Assert(emotes.TotalCount > 200, $"Emotes catalog loaded ({emotes.TotalCount} emotes)");

// 8. Phase 5: Official FFXIV Character Preset (.dat) Locator & Binary Parser
string? detectedPresetDir = CharacterPresetService.AutoDetectPresetFolder();
Assert(!string.IsNullOrWhiteSpace(detectedPresetDir), $"Auto-detected FFXIV preset folder: {detectedPresetDir}");

// Verify exact 212-byte FFXIV_CHARA_01.dat parsing & ApplyToState
string tmpDat = Path.Combine(Path.GetTempPath(), "FFXIV_CHARA_01.dat");
byte[] mockDat = new byte[212];
BitConverter.GetBytes(0x2013FF14u).CopyTo(mockDat, 0);
BitConverter.GetBytes(4u).CopyTo(mockDat, 4);
byte[] sampleCust = [0x04, 0x01, 0x01, 0x16, 0x07, 0x03, 0x77, 0x80, 0x88, 0x92, 0x4E, 0x4F, 0x05, 0x13, 0x01, 0x98, 0x82, 0x01, 0x03, 0x83, 0xAC, 0x40, 0x02, 0x64, 0x84, 0xAA];
Buffer.BlockCopy(sampleCust, 0, mockDat, 0x10, sampleCust.Length);
BitConverter.GetBytes(1627232608u).CopyTo(mockDat, 0x2C);
System.Text.Encoding.UTF8.GetBytes("Sample Test Preset").CopyTo(mockDat, 0x30);
File.WriteAllBytes(tmpDat, mockDat);
try
{
    var parsed = CharacterPresetService.LoadPresetFile(tmpDat);
    Assert(parsed is not null && parsed.SlotNumber == 1 && parsed.Comment == "Sample Test Preset", $"Parsed .dat preset header & comment ({parsed?.DisplayTitle})");
    var impState = new CharacterState();
    CharacterPresetService.ApplyToState(parsed!, impState, catalog, palettes);
    Assert(impState.Clan == XivClan.SeekerOfTheSun && impState.Gender == XivGender.Female, "Preset Clan/Gender mapped");
    Assert(impState.Height == 22 && impState.BustSize == 100 && impState.TailOrEarLength == 64, "Preset Body sliders mapped");
    Assert(impState.FaceId == 3 && impState.HairId == 119 && impState.EnableHairHighlights, "Preset Face/Hair/Highlights mapped");
    Assert(impState.EyeShape == 2 && impState.IrisSize == 1 && impState.Jaw == 3 && impState.Mouth == 3, "Preset Face Shape Keys & Small Iris mapped");
    Assert(impState.EnableOddEyes && impState.EyeColorIndex == 0x92 && impState.EyeRightColorIndex == 0x98, "Preset Odd Eyes mapped");
    Assert(impState.LipMode == 1 && impState.LipColorIndex == 44, "Preset Lip Light mode & color mapped");
    Assert(impState.FacePaintId == 4 && impState.FlipFacePaint && impState.FacePaintMode == 1 && impState.FacePaintColorIndex == 42, "Preset Face Paint + Flip + Light mode mapped");
    Assert(impState.FacialFeatureMask == 0x05 && impState.TattooColorIndex == 0x13, "Preset Facial Features bitmask & Tattoo color mapped");
    var impParts = modelDec.DecodeCharacter(impState, equipment);
    Assert(impParts.Count >= 6, $"Imported preset decoded cleanly into {impParts.Count} 3D parts");
}
finally
{
    if (File.Exists(tmpDat)) File.Delete(tmpDat);
}

// 9. Phase 6: Mask/Visor ex-bones, Racial Tail-Hole variants (atr_tls/atr_tlh), Miqo'te Ear Flaps & IMC AttributeMask
Assert(PbdDeformer.ResolveExtraBoneParent("j_ex_met_va") == "j_kao", "Mask/visor bone j_ex_met_va maps to j_kao (head)");
Assert(PbdDeformer.ResolveExtraBoneParent("j_ex_met_a") == "j_kao", "Hat extra bone j_ex_met_a maps to j_kao (head)");
Assert(PbdDeformer.ResolveExtraBoneParent("j_ex_top_a_l") == "j_sebo_c", "Top extra bone j_ex_top_a_l maps to j_sebo_c (chest)");

var eqpService = new EqpService(game);

// 9a. Racial Tail-Hole switching (e0167_dwn has BOTH atr_tls=16 tris and atr_tlh=40 tris!)
var tailPantsItem = new EquipmentItem(99901, "Test Tail Pants", 0, EquipmentSlot.Legs, 167, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var miqoTailState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1 };
miqoTailState.Equipment[EquipmentSlot.Legs] = new EquippedSlotState { Item = tailPantsItem };
var hyurNoTailState = new CharacterState { Clan = XivClan.Midlander, Gender = XivGender.Female, FaceId = 1, HairId = 103 };
hyurNoTailState.Equipment[EquipmentSlot.Legs] = new EquippedSlotState { Item = tailPantsItem };

var miqoPantsPart = modelDec.DecodeCharacter(miqoTailState, equipment).First(p => p.PartSlot == "Gear_Legs");
var hyurPantsPart = modelDec.DecodeCharacter(hyurNoTailState, equipment).First(p => p.PartSlot == "Gear_Legs");
int miqoPantsTris = miqoPantsPart.Meshes.Sum(m => m.Indices.Length / 3);
int hyurPantsTris = hyurPantsPart.Meshes.Sum(m => m.Indices.Length / 3);
Assert(miqoPantsTris != hyurPantsTris && miqoPantsTris == 984 && hyurPantsTris == 1008,
    $"Racial tail-hole e0167_dwn switches atr_tlh/atr_tls (Miqo'te={miqoPantsTris} tris w/ hole vs Midlander={hyurPantsTris} tris closed)");

// 9b. Miqo'te Ear Flaps (atr_top on Face & Hair) under closed helmet vs open goggles + shp_hib under hats
var miqoBareState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1 };
int bareFaceTris = modelDec.DecodeCharacter(miqoBareState, equipment).First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);

var celataItem = new EquipmentItem(99902, "Bronze Celata", 0, EquipmentSlot.Head, 3, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var miqoHelmState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1 };
miqoHelmState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = celataItem };
var helmParts = modelDec.DecodeCharacter(miqoHelmState, equipment);
Assert(helmParts.All(p => p.PartSlot != "Hair") && helmParts.All(p => p.PartSlot != "Face"),
    "Closed helmet e0003 (HeadShowHead=0) hides both Hair & Face to prevent face clipping");

var abyssosHelm = new EquipmentItem(99906, "Abyssos Helm of Maiming", 0, EquipmentSlot.Head, 806, 2, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var abyssosState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1, Facewear = equipment.GetFacewearById(1) };
abyssosState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = abyssosHelm };
var abyssosParts = modelDec.DecodeCharacter(abyssosState, equipment);
Assert(abyssosParts.All(p => p.PartSlot != "Face") && abyssosParts.All(p => p.PartSlot != "Gear_Facewear"),
    "Full-face Abyssos Helm e0806 hides Face and Facewear cleanly (zero clipping)");

var gmpForVisorFace = new GmpService(game);
var visorHelm = new EquipmentItem(99907, "Adamantite Helm of Fending", 0, EquipmentSlot.Head, 247, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var visorHelmState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1, VisorOpen = false };
visorHelmState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = visorHelm };
var visorClosedParts = modelDec.DecodeCharacter(visorHelmState, equipment, gmpForVisorFace);
visorHelmState.VisorOpen = true;
var visorOpenParts = modelDec.DecodeCharacter(visorHelmState, equipment, gmpForVisorFace);
Assert(visorClosedParts.All(p => p.PartSlot != "Face") && visorOpenParts.Any(p => p.PartSlot == "Face"),
    "Mechanical /visor helmet e0247 hides Face when visor is closed and reveals Face when /visor is open");

var fatCatHood = new EquipmentItem(99903, "Fat Cat Hood", 0, EquipmentSlot.Head, 6154, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var miqoHoodState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1 };
miqoHoodState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = fatCatHood };
var hoodParts = modelDec.DecodeCharacter(miqoHoodState, equipment);
int hoodFaceTris = hoodParts.First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);
var hoodHairPart = hoodParts.FirstOrDefault(p => p.PartSlot == "Hair");
Assert(hoodFaceTris == bareFaceTris - 34 && hoodHairPart is not null,
    $"Fat Cat Hood e6154 hides Miqo'te Face ear flaps ({hoodFaceTris} tris) while keeping Hair bangs ({hoodHairPart?.Meshes.Sum(m => m.Indices.Length / 3)} tris)");

var gogglesItem = new EquipmentItem(99904, "No.2 Type B Goggles", 0, EquipmentSlot.Head, 649, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var miqoGogglesState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1 };
miqoGogglesState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = gogglesItem };
int gogglesFaceTris = modelDec.DecodeCharacter(miqoGogglesState, equipment).First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);
Assert(gogglesFaceTris == bareFaceTris, $"Open goggles e0649 keeps Miqo'te ear flaps visible ({gogglesFaceTris} tris)");

// 9c. IMC AttributeMask hides overlapping hat variants (Felt Cavalier's Hat e0016 v1 AttrMask=0x03F0 hides atr_mv_a..d)
var (_, cavMask) = equipment.ResolveVariantInfo(16, EquipmentSlot.Head, 1);
Assert(cavMask == 0x03F0, $"IMC AttributeMask resolved for e0016 Head v1 (0x{cavMask:X4})");

// 9d. Hats with HeadHideScalp (e.g. Aetherial Hunting Hat e0009) hide upper hair crown atr_kam while keeping bangs & Miqo'te ears
var huntingHat = new EquipmentItem(99905, "Aetherial Hunting Hat", 0, EquipmentSlot.Head, 9, 1, 0, 1, EquipRestrictionFlags.Unrestricted, "");
var miqoHatState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 2, TailOrEarId = 1 };
int bareH2Tris = modelDec.DecodeCharacter(miqoHatState, equipment).First(p => p.PartSlot == "Hair").Meshes.Sum(m => m.Indices.Length / 3);
miqoHatState.Equipment[EquipmentSlot.Head] = new EquippedSlotState { Item = huntingHat };
int underHatH2Tris = modelDec.DecodeCharacter(miqoHatState, equipment).First(p => p.PartSlot == "Hair").Meshes.Sum(m => m.Indices.Length / 3);
Assert(underHatH2Tris < bareH2Tris && underHatH2Tris == 551,
    $"Hunting Hat e0009 (HeadHideScalp) hides upper hair crown atr_kam ({bareH2Tris} -> {underHatH2Tris} tris, keeping bangs & ears)");

// 10. Headgear /visor (gimmickparameter.gmp + extra_met.est + extra helmet skeleton merging)
var gmpService = new GmpService(game);
var visorAlex = gmpService.GetVisorEntry(397);
Assert(visorAlex.Enabled && visorAlex.RotationA == 180 && visorAlex.RotationB == 180,
    $"GMP /visor e0397 Alexandrian Visor decoded ({visorAlex.SummaryLabel})");
var visorBozjan = gmpService.GetVisorEntry(669);
Assert(visorBozjan.Enabled && visorBozjan.Animated && visorBozjan.RotationA == 20,
    $"GMP /visor e0669 Bozjan Goggles decoded ({visorBozjan.SummaryLabel})");
var visorLateAllagan = gmpService.GetVisorEntry(626);
Assert(visorLateAllagan.Enabled && !visorLateAllagan.HasMechanicalRotation,
    $"GMP /visor e0626 Late Allagan glow visor decoded ({visorLateAllagan.SummaryLabel})");
Assert(!gmpService.HasVisor(649), "No.2 Type B Goggles e0649 correctly reports no /visor");

string? extraSkel397 = gmpService.ResolveHeadExtraSkeletonPath(game, 397, 801);
Assert(extraSkel397 is not null, $"extra_met.est resolved extra head skeleton: {extraSkel397}");
var skelWithVisor = skelDec.GetCombinedSkeleton(801, 1, extraSkel397);
Assert(skelWithVisor is not null && skelWithVisor.FindBone("j_ex_met_va") >= 0 && skelWithVisor.FindBone("j_ex_met_vb") >= 0,
    $"Merged skeleton includes extra visor hinge bones j_ex_met_va & j_ex_met_vb ({skelWithVisor?.Bones.Count} bones)");

// 11. Phase 6: Dawntrail Facewear (Glasses), Official .dat Export Round-Trip, Glamourer Base64/JSON, and Penumbra VFS
Assert(equipment.GetFacewearCount() > 500, $"Dawntrail Facewear catalog loaded ({equipment.GetFacewearCount()} glasses)");
var ovalGlasses = equipment.GetFacewearById(1);
Assert(ovalGlasses is not null && ovalGlasses.ModelId == 5501 && ovalGlasses.VariantId == 1,
    $"Facewear #1 decoded: {ovalGlasses?.Name} (e{ovalGlasses?.ModelId:D4} v{ovalGlasses?.VariantId})");

var fwState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, FaceId = 1, HairId = 103, TailOrEarId = 1, Facewear = ovalGlasses };
var fwParts = modelDec.DecodeCharacter(fwState, equipment);
Assert(fwParts.Any(p => p.PartSlot == "Gear_Facewear"), "Facewear decodes cleanly into 3D Gear_Facewear part");

// 11b. Official FFXIV .dat Preset Export -> Re-Import Round-Trip
string tmpExportDat = Path.Combine(Path.GetTempPath(), "FFXIV_CHARA_40.dat");
var exportState = new CharacterState
{
    Clan = XivClan.SeekerOfTheSun,
    Gender = XivGender.Female,
    FaceId = 3,
    HairId = 119,
    Height = 35,
    BustSize = 72,
    TailOrEarLength = 60,
    TailOrEarId = 2,
    EyeShape = 2,
    IrisSize = 1,
    Jaw = 2,
    Mouth = 2,
    Eyebrows = 2,
    Nose = 1,
    FacialFeatureMask = 0b0010101,
    EnableHairHighlights = true,
    SkinColorIndex = 120,
    HairColorIndex = 80,
    HairHighlightColorIndex = 45,
    EyeColorIndex = 60,
    EnableOddEyes = true,
    EyeRightColorIndex = 90,
    LipMode = 2,
    LipColorIndex = 33,
    FacePaintId = 4,
    FlipFacePaint = true,
    FacePaintMode = 1,
    FacePaintColorIndex = 20,
    Facewear = ovalGlasses,
    VisorOpen = true
};
try
{
    CharacterPresetService.SavePresetFile(tmpExportDat, exportState, catalog, "RoundTrip Test");
    var reimported = CharacterPresetService.LoadPresetFile(tmpExportDat);
    Assert(reimported is not null && reimported.Comment == "RoundTrip Test" && reimported.SlotNumber == 40,
        $"Exported 212-byte FFXIV .dat preset parsed cleanly ({reimported?.DisplayTitle})");
    var rtState = new CharacterState();
    CharacterPresetService.ApplyToState(reimported!, rtState, catalog, palettes);
    Assert(rtState.Clan == exportState.Clan && rtState.Height == 35 && rtState.BustSize == 72 &&
           rtState.HairId == 119 && rtState.EnableOddEyes && rtState.LipMode == 2 && rtState.FlipFacePaint &&
           rtState.FacialFeatureMask == 0b0010101,
        "Exported .dat preset round-trips all CustomizeData fields accurately");
}
finally
{
    if (File.Exists(tmpExportDat)) File.Delete(tmpExportDat);
}

// 11c. Glamourer Base64 v6 Export -> Import Round-Trip (with Equipment, Dyes, Facewear & /visor)
exportState.Equipment[EquipmentSlot.Head] = new EquippedSlotState
{
    Item = equipment.SearchItems(EquipmentSlot.Head, "Alexandrian Visor of Fending", 1, onlyCompatible: false).FirstOrDefault(),
    Dye1Id = 1,
    Dye2Id = 2
};
string glamBase64 = GlamourerService.ExportBase64Design(exportState, catalog, "Glamourer RoundTrip");
var parsedGlam = GlamourerService.ParseBase64OrJson(glamBase64);
Assert(parsedGlam is not null && parsedGlam.HasCustomize && parsedGlam.GlassesId == 1 && parsedGlam.VisorToggled == true,
    $"Glamourer v6 Base64 exported ({glamBase64.Length} chars) & re-parsed cleanly");
var glamApplied = new CharacterState();
GlamourerService.ApplyToState(parsedGlam!, glamApplied, catalog, palettes, equipment);
Assert(glamApplied.Facewear?.GlassesId == 1 && glamApplied.VisorOpen && glamApplied.Height == 35 &&
       glamApplied.Equipment[EquipmentSlot.Head].Dye1Id == 1 && glamApplied.Equipment[EquipmentSlot.Head].Dye2Id == 2,
    "Glamourer Base64 design applied Customize + Equipment + 2 Dyes + Facewear + /visor");

// 11d. Penumbra Mod Loader & VFS Override Round-Trip (mock mod directory in temp)
string tmpModRoot = Path.Combine(Path.GetTempPath(), $"XivPenumbraTest_{Guid.NewGuid():N}");
string tmpModDir = Path.Combine(tmpModRoot, "SampleMod");
try
{
    Directory.CreateDirectory(tmpModDir);
    string dummyFile = Path.Combine(tmpModDir, "override_test.bin");
    File.WriteAllBytes(dummyFile, [0xDE, 0xAD, 0xBE, 0xEF]);
    File.WriteAllText(Path.Combine(tmpModDir, "meta.json"),
        """
        {
          "FileVersion": 4,
          "Name": "Sample Test Mod",
          "Author": "Tester",
          "Version": "1.0",
          "PageNames": { "0": "Main" },
          "Default": {
            "Files": { "chara/equipment/e9999/test.bin": "override_test.bin" },
            "Manipulations": [
              { "Type": "Atr", "Manipulation": { "Attribute": "atrx_test_hide", "Entry": false } },
              { "Type": "Eqdp", "Manipulation": { "Gender": "Female", "Race": "Miqote", "SetId": 1, "Slot": "Body", "Entry": 0 } }
            ]
          }
        }
        """);

    var scanned = PenumbraModService.ScanMods(tmpModRoot);
    Assert(scanned.Any(m => m.Name == "Sample Test Mod" && m.DefaultFiles.Count == 1),
        $"Penumbra mod scanner loaded v1.7 meta.json ({scanned.Count} mod(s))");

    var vfs = PenumbraModService.BuildVfsState(scanned, ["SampleMod"]);
    game.SetModOverrides(vfs);
    Assert(game.FileExists("chara/equipment/e9999/test.bin") && game.ActiveModFileCount == 1,
        "Penumbra VFS overlay redirects virtual SqPack path to local mod file");
    Assert(vfs.AttributeOverrides.TryGetValue("atrx_test_hide", out bool atrVis) && !atrVis,
        "Penumbra Atr manipulation parsed and applied to VFS state");
    string? eqdpFallback = PathResolver.ResolveEquipmentModelPath(game, 801, 1, EquipmentSlot.Body);
    Assert(eqdpFallback is not null && eqdpFallback.Contains("c0201e0001_top.mdl", StringComparison.OrdinalIgnoreCase),
        $"Penumbra Eqdp manipulation forces racial fallback ({eqdpFallback})");
    string? bodyMatFallback = PathResolver.ResolveMaterialPath(game, "chara/equipment/e0000/model/c0201e0000_top.mdl", "/mt_c0101b0001_a.mtrl", 1, targetRaceCode: 801, targetBodyId: 1);
    Assert(bodyMatFallback is not null && bodyMatFallback.Contains("c0201/obj/body/b0001", StringComparison.OrdinalIgnoreCase),
        $"Body material c0101 placeholder remaps cleanly to c0201 for Miqo'te F ({bodyMatFallback})");
    string? biboFallback = PathResolver.ResolveMaterialPath(game, "chara/equipment/e0317/model/c0201e0317_top.mdl", "/mt_c0201b0001_bibo.mtrl", 1, targetRaceCode: 801, targetBodyId: 1);
    Assert(biboFallback is not null && biboFallback.Contains("mt_c0201b0001_a.mtrl", StringComparison.OrdinalIgnoreCase),
        $"Missing _bibo.mtrl falls back gracefully to vanilla skin ({Path.GetFileName(biboFallback)})");

    // Test stacked mods priority + conflict resolution + Imc toggle group + Eqp manipulation + IVCS/YaS bone mapping
    string tmpModDir2 = Path.Combine(tmpModRoot, "HigherPrioMod");
    Directory.CreateDirectory(tmpModDir2);
    string dummyFile2 = Path.Combine(tmpModDir2, "override_win.bin");
    File.WriteAllBytes(dummyFile2, [0xCA, 0xFE, 0xBA, 0xBE]);
    File.WriteAllText(Path.Combine(tmpModDir2, "meta.json"),
        """
        {
          "FileVersion": 4,
          "Name": "Higher Prio Mod",
          "Default": {
            "Files": { "chara/equipment/e9999/test.bin": "override_win.bin" },
            "Manipulations": [
              { "Type": "Eqp", "Manipulation": { "SetId": 317, "Slot": "Body", "Entry": 15875 } }
            ]
          },
          "Groups": [
            {
              "Name": "Toggles",
              "Type": "Imc",
              "DefaultSettings": 1,
              "Identifier": { "ObjectType": "Equipment", "PrimaryId": 317, "Variant": 1, "EquipSlot": "Body" },
              "DefaultEntry": { "MaterialId": 1, "AttributeMask": 992 },
              "Options": [
                { "Name": "Skirt", "AttributeMask": 1 },
                { "Name": "Belt", "AttributeMask": 2 }
              ]
            }
          ]
        }
        """);
    var scanned2 = PenumbraModService.ScanMods(tmpModRoot);
    var stackedVfs = PenumbraModService.BuildVfsState(scanned2, ["HigherPrioMod", "SampleMod"]);
    Assert(stackedVfs.Files["chara/equipment/e9999/test.bin"].EndsWith("override_win.bin", StringComparison.OrdinalIgnoreCase) &&
           stackedVfs.ConflictsByMod["HigherPrioMod"].FilesWon == 1 &&
           stackedVfs.ConflictsByMod["SampleMod"].FilesOverridden == 1,
        "Stacked Penumbra mods let higher-priority mod win conflicting files & report conflicts");
    game.SetModOverrides(stackedVfs);
    var (_, imcOverrideMask) = equipment.ResolveVariantInfo(317, EquipmentSlot.Body, 1);
    Assert(imcOverrideMask == (ushort)(992 | 1),
        $"Penumbra Imc toggle group computes exact AttributeMask (0x{imcOverrideMask:X4})");
    var swimsuitItem = equipment.GetItemsByModel(317, EquipmentSlot.Body).FirstOrDefault();
    var eqpTestState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female };
    eqpTestState.Equipment[EquipmentSlot.Body] = new EquippedSlotState { Item = swimsuitItem };
    Assert(eqpService.DoesBodyHideLegs(eqpTestState),
        "Penumbra Eqp manipulation (BodyShowLeg=0) hides Legs cleanly under full-body outfits");
    Assert(PbdDeformer.ResolveExtraBoneParent("iv_shiri_l") == "j_kosi" &&
           PbdDeformer.ResolveExtraBoneParent("iv_c_mune_l") == "j_mune_l" &&
           PbdDeformer.ResolveExtraBoneParent("ya_daitai_phys_r") == "j_asi_a_r",
        "PbdDeformer maps IVCS/YaS custom bones (iv_shiri_l, iv_c_mune_l, ya_daitai_phys_r) to vanilla parents");

    game.ClearModOverrides();
    Assert(!game.FileExists("chara/equipment/e9999/test.bin") && game.ActiveModManipulationCount == 0,
        "Clearing Penumbra VFS restores vanilla state & clears manipulations");
}
finally
{
    if (Directory.Exists(tmpModRoot)) Directory.Delete(tmpModRoot, recursive: true);
}

// 12. Regression checks: Emperor's New set keeps arms & knees intact; Tail & Viera ear bone names valid
var empState = new CharacterState { Clan = XivClan.Xaela, Gender = XivGender.Female, FaceId = 1, HairId = 1, TailOrEarId = 1 };
empState.Equipment[EquipmentSlot.Body] = new EquippedSlotState { Item = equipment.SearchItems(EquipmentSlot.Body, "The Emperor's New Robe", 1, onlyCompatible: false).FirstOrDefault() };
empState.Equipment[EquipmentSlot.Hands] = new EquippedSlotState { Item = equipment.SearchItems(EquipmentSlot.Hands, "The Emperor's New Gloves", 1, onlyCompatible: false).FirstOrDefault() };
empState.Equipment[EquipmentSlot.Legs] = new EquippedSlotState { Item = equipment.SearchItems(EquipmentSlot.Legs, "The Emperor's New Breeches", 1, onlyCompatible: false).FirstOrDefault() };
empState.Equipment[EquipmentSlot.Feet] = new EquippedSlotState { Item = equipment.SearchItems(EquipmentSlot.Feet, "The Emperor's New Boots", 1, onlyCompatible: false).FirstOrDefault() };
var empBodyHidden = eqpService.GetHiddenAttributesForBody(empState, tailVisible: true);
var empLegsHidden = eqpService.GetHiddenAttributesForLegs(empState, tailVisible: true);
Assert(!empBodyHidden.Contains("atr_ude") && !empBodyHidden.Contains("atr_hij"),
    "Emperor's New Gloves (0x73) does not hide forearms or elbows");
Assert(!empLegsHidden.Contains("atr_sne") && !empLegsHidden.Contains("atr_hiz"),
    "Emperor's New Boots (0x03) does not hide shins or knees");

var auraSkel = skelDec.GetCombinedSkeleton(1401, 1)!;
var vieraSkel = skelDec.GetCombinedSkeleton(1801, 1)!;
int auraSippoB = auraSkel.FindBone("n_sippo_b");
int miqoSippoB = skel.FindBone("n_sippo_b");
Assert(auraSippoB >= 0 && miqoSippoB >= 0 && auraSkel.Bones[auraSippoB].LocalPos.X > 0.1f && skel.Bones[miqoSippoB].LocalPos.X > 0.1f,
    "Au Ra & Miqo'te skeletons expose +X tail length segment bones n_sippo_b..e");
int vieraZeraBL = vieraSkel.FindBone("j_zera_b_l");
int vieraZeraBR = vieraSkel.FindBone("j_zera_b_r");
Assert(vieraZeraBL >= 0 && vieraZeraBR >= 0 && vieraSkel.Bones[vieraZeraBL].LocalPos.X > 0.1f,
    "Viera skeleton exposes +X ear length segment bones j_zera_b_l & j_zera_b_r");

// 13. Localization checks (Português BR, English, 日本語)
Assert(L.SupportedLanguages.Length == 3, "Localization supports all 3 README languages (pt-BR, en, ja)");
L.SetLanguage("pt-BR");
Assert(L.CurrentLanguage == "pt-BR" && L.T("tab.character.title") == "PERSONAGEM" && EquipmentSlot.Head.ToLocalizedName() == "Cabeça",
    "Localization pt-BR resolves UI labels & equipment slots");
L.SetLanguage("en");
Assert(L.CurrentLanguage == "en" && L.T("tab.character.title") == "CHARACTER" && EquipmentSlot.Head.ToLocalizedName() == "Head",
    "Localization en resolves UI labels & equipment slots");
L.SetLanguage("ja");
Assert(L.CurrentLanguage == "ja" && L.T("tab.character.title") == "キャラクター" && EquipmentSlot.Head.ToLocalizedName() == "頭",
    "Localization ja resolves Japanese UI labels & equipment slots");
Assert(L.T("hint.xbox").Contains("[RS]") && L.T("hint.xbox").Contains("[LB/RB]"),
    "Xbox controller hint string includes expected button labels across languages");
L.SetLanguage("pt-BR");

// 14. Penumbra slot-shifted Eqdp (Body=12, Legs=192, Feet=768), Est, Gmp, EquipPathRegex & chained FileSwap
string tmpShiftRoot = Path.Combine(Path.GetTempPath(), $"XivPenumbraShiftTest_{Guid.NewGuid():N}");
string tmpShiftDir = Path.Combine(tmpShiftRoot, "ShiftMod");
try
{
    Directory.CreateDirectory(tmpShiftDir);
    File.WriteAllBytes(Path.Combine(tmpShiftDir, "dummy.mdl"), [1, 2, 3, 4]);
    File.WriteAllText(Path.Combine(tmpShiftDir, "meta.json"), """
    {
      "FileVersion": 4,
      "Name": "Slot-Shifted EQDP Test",
      "Default": {
        "Files": {
          "chara/equipment/e6144/model/c0201e6144_top.mdl": "dummy.mdl",
          "chara/equipment/e6144/model/c0201e6144_dwn.mdl": "dummy.mdl",
          "chara/equipment/e6144/model/c0201e6144_sho.mdl": "dummy.mdl"
        },
        "FileSwaps": {
          "chara/equipment/e6144/model/chained_swap.mdl": "chara/equipment/e6144/model/c0201e6144_top.mdl"
        },
        "Manipulations": [
          { "Type": "Eqdp", "Manipulation": { "Entry": 12, "Gender": "Female", "Race": "Midlander", "SetId": 6144, "Slot": "Body" } },
          { "Type": "Eqdp", "Manipulation": { "Entry": 0, "Gender": "Female", "Race": "Miqote", "SetId": 6144, "Slot": "Body" } },
          { "Type": "Eqdp", "Manipulation": { "Entry": 192, "Gender": "Female", "Race": "Midlander", "SetId": 6144, "Slot": "Legs" } },
          { "Type": "Eqdp", "Manipulation": { "Entry": 0, "Gender": "Female", "Race": "Miqote", "SetId": 6144, "Slot": "Legs" } },
          { "Type": "Eqdp", "Manipulation": { "Entry": 768, "Gender": "Female", "Race": "Midlander", "SetId": 6144, "Slot": "Feet" } },
          { "Type": "Eqdp", "Manipulation": { "Entry": 0, "Gender": "Female", "Race": "Miqote", "SetId": 6144, "Slot": "Feet" } },
          { "Type": "Est", "Manipulation": { "Entry": 0, "Gender": "Female", "Race": "Miqote", "SetId": 397, "Slot": "Head" } },
          { "Type": "Gmp", "Manipulation": { "SetId": 649, "Entry": { "Enabled": true, "Animated": true, "RotationA": 45, "RotationB": 0, "RotationC": 0, "UnknownA": 0, "UnknownB": 0 } } }
        ]
      }
    }
    """);

    var shiftMod = PenumbraModService.LoadModFromDirectory(tmpShiftDir)!;
    var targets = shiftMod.GetAffectedEquipmentTargets();
    Assert(targets.Contains((6144, EquipmentSlot.Body)) && targets.Contains((6144, EquipmentSlot.Legs)) && targets.Contains((6144, EquipmentSlot.Feet)),
        "Penumbra EquipPathRegex detects c0201e6144_top/dwn/sho.mdl paths cleanly");

    var shiftVfs = PenumbraModService.BuildVfsState([shiftMod], [shiftMod.FolderName]);
    Assert(shiftVfs.EqdpOverrides[(201, 6144, EquipmentSlot.Body)] == (true, true) &&
           shiftVfs.EqdpOverrides[(201, 6144, EquipmentSlot.Legs)] == (true, true) &&
           shiftVfs.EqdpOverrides[(201, 6144, EquipmentSlot.Feet)] == (true, true) &&
           shiftVfs.EqdpOverrides[(801, 6144, EquipmentSlot.Body)] == (false, false),
        "Penumbra slot-shifted Eqdp (Body=12, Legs=192, Feet=768) decodes HasMaterial=true & HasModel=true for c0201");

    game.SetModOverrides(shiftVfs);
    Assert(PathResolver.ResolveEquipmentModelPath(game, 801, 6144, EquipmentSlot.Body) == "chara/equipment/e6144/model/c0201e6144_top.mdl" &&
           PathResolver.ResolveEquipmentModelPath(game, 801, 6144, EquipmentSlot.Legs) == "chara/equipment/e6144/model/c0201e6144_dwn.mdl" &&
           PathResolver.ResolveEquipmentModelPath(game, 801, 6144, EquipmentSlot.Feet) == "chara/equipment/e6144/model/c0201e6144_sho.mdl",
        "Miqo'te F (c0801) resolves modded c0201e6144 Body/Legs/Feet cleanly with slot-shifted Eqdp");
    Assert(game.FileExists("chara/equipment/e6144/model/chained_swap.mdl"),
        "Chained FileSwap -> modded disk file resolves cleanly via GameDataService");
    Assert(gmpService.GetVisorEntry(649).Enabled && gmpService.GetVisorEntry(649).RotationA == 45,
        "Penumbra Gmp manipulation overrides /visor parameters cleanly");
    Assert(gmpService.ResolveHeadExtraSkeletonPath(game, 397, 801) is null,
        "Penumbra Est manipulation (Entry=0) disables Head extra skeleton cleanly");
    game.ClearModOverrides();
}
finally
{
    if (Directory.Exists(tmpShiftRoot)) Directory.Delete(tmpShiftRoot, recursive: true);
}

// 15. Dawntrail / Penumbra BC7 (0x6432) & BC5 (0x6230) GPU texture passthrough + Official Tail Idle Curve & Scale
string tmpTexDir = Path.Combine(Path.GetTempPath(), $"XivTexTest_{Guid.NewGuid():N}");
try
{
    Directory.CreateDirectory(tmpTexDir);
    // Synthetic 8x8 BC7 (0x6432) with 2 file mips where OffsetToSurface[1] mimics TexTools' bogus 4-Bpp offset (past EOF!)
    // while real mip1 (filled with 0xAA) is packed contiguously at offset 80 + 64!
    byte[] fakeBc7 = new byte[80 + 64 + 16];
    BitConverter.GetBytes(0x6432u).CopyTo(fakeBc7, 4);
    BitConverter.GetBytes((ushort)8).CopyTo(fakeBc7, 8);
    BitConverter.GetBytes((ushort)8).CopyTo(fakeBc7, 10);
    BitConverter.GetBytes((ushort)1).CopyTo(fakeBc7, 12);
    fakeBc7[14] = 2; // mipCount = 2
    BitConverter.GetBytes(80).CopyTo(fakeBc7, 28);         // mip0 offset
    BitConverter.GetBytes(999999).CopyTo(fakeBc7, 32);     // bogus out-of-bounds TexTools mip1 offset!
    Array.Fill<byte>(fakeBc7, 0xAA, 80 + 64, 16);          // real contiguous mip1 bytes
    string bc7File = Path.Combine(tmpTexDir, "test_bc7_m.tex");
    string bc7IdFile = Path.Combine(tmpTexDir, "test_bc7_index.tex");
    File.WriteAllBytes(bc7File, fakeBc7);
    File.WriteAllBytes(bc7IdFile, fakeBc7);

    // Synthetic 8x8 BC5 (0x6230) single-mip normal map
    byte[] fakeBc5 = new byte[80 + 64];
    BitConverter.GetBytes(0x6230u).CopyTo(fakeBc5, 4);
    BitConverter.GetBytes((ushort)8).CopyTo(fakeBc5, 8);
    BitConverter.GetBytes((ushort)8).CopyTo(fakeBc5, 10);
    BitConverter.GetBytes((ushort)1).CopyTo(fakeBc5, 12);
    fakeBc5[14] = 1;
    BitConverter.GetBytes(80).CopyTo(fakeBc5, 28);
    string bc5File = Path.Combine(tmpTexDir, "test_bc5_n.tex");
    File.WriteAllBytes(bc5File, fakeBc5);

    var texVfs = new PenumbraVfsState();
    texVfs.Files["chara/equipment/e9998/texture/test_m.tex"] = bc7File;
    texVfs.Files["chara/equipment/e9998/texture/test_index.tex"] = bc7IdFile;
    texVfs.Files["chara/equipment/e9998/texture/test_n.tex"] = bc5File;
    game.SetModOverrides(texVfs);

    var decBc7Mask = texDec.Decode("chara/equipment/e9998/texture/test_m.tex");
    Assert(decBc7Mask is not null && decBc7Mask.PixelFormat == TexturePixelFormat.Bc7 && decBc7Mask.HasMipmaps &&
           decBc7Mask.RgbaData.Length == 112 && decBc7Mask.RgbaData[64] == 0xAA,
        $"BC7 (0x6432) mask texture recovers contiguous mip1 even with bogus TexTools header offsets ({decBc7Mask?.RgbaData.Length} B)");
    var decBc7Id = texDec.Decode("chara/equipment/e9998/texture/test_index.tex");
    Assert(decBc7Id is not null && decBc7Id.PixelFormat == TexturePixelFormat.Bc7 && !decBc7Id.HasMipmaps && decBc7Id.RgbaData.Length == 64,
        $"BC7 (0x6432) _index.tex extracted sharp mip0 only ({decBc7Id?.RgbaData.Length} B)");
    var decBc5 = texDec.Decode("chara/equipment/e9998/texture/test_n.tex");
    Assert(decBc5 is not null && decBc5.PixelFormat == TexturePixelFormat.Bc5 && decBc5.RgbaData.Length == 64,
        $"BC5 (0x6230) normal map extracted cleanly ({decBc5?.RgbaData.Length} B)");
    game.ClearModOverrides();
}
finally
{
    if (Directory.Exists(tmpTexDir)) Directory.Delete(tmpTexDir, recursive: true);
}

var miqoTailIdle = splineDec.DecodeTailIdleClip(801);
Assert(miqoTailIdle is not null && miqoTailIdle.Tracks.ContainsKey("n_sippo_a") && miqoTailIdle.Tracks.ContainsKey("n_sippo_d"),
    $"Miqo'te F resident/idle.pap tail curve decoded ({miqoTailIdle?.Tracks.Count} tail tracks, {miqoTailIdle?.Duration:F2}s)");
float tailMin = palettes.ComputeTailOrEarScale(XivClan.SeekerOfTheSun, XivGender.Female, 0);
float tailMid = palettes.ComputeTailOrEarScale(XivClan.SeekerOfTheSun, XivGender.Female, 50);
float tailMax = palettes.ComputeTailOrEarScale(XivClan.SeekerOfTheSun, XivGender.Female, 100);
Assert(MathF.Abs(tailMin - 0.60f) < 0.001f && MathF.Abs(tailMid - 0.80f) < 0.001f && MathF.Abs(tailMax - 1.00f) < 0.001f,
    $"Tail length scale matches official human.cmp range ({tailMin:F2}x .. {tailMid:F2}x .. {tailMax:F2}x)");

// 16. Havok v5 tagfile header, corrupt modded .sklb vanilla fallback, GetAffectedHairIds & Uninstall safety guard
byte[] hkV5Minimal = [
    0x1E, 0x0D, 0xB0, 0xCA, 0xCE, 0xFA, 0x11, 0xD0, // magic
    0x02, 0x0A,                                       // TAG_FILE_INFO, version=5
    0x1C, (byte)'h', (byte)'k', (byte)'_', (byte)'2', (byte)'0', (byte)'1', (byte)'4',
    (byte)'.', (byte)'1', (byte)'.', (byte)'0', (byte)'-', (byte)'r', (byte)'1', // "hk_2014.1.0-r1" (len 14)
    0x0E                                              // TAG_EOF (7 << 1)
];
var hkV5Parsed = new HavokTagfileReader(hkV5Minimal, 0).ParseAll();
Assert(hkV5Parsed.Count == 0, "HavokTagfileReader parses Havok v5 TAG_FILE_INFO SDK version string without throwing");

string tmpSklDir = Path.Combine(Path.GetTempPath(), $"XivSklFallback_{Guid.NewGuid():N}");
try
{
    Directory.CreateDirectory(tmpSklDir);
    string badSkl = Path.Combine(tmpSklDir, "bad.sklb");
    File.WriteAllBytes(badSkl, [0x73, 0x6B, 0x6C, 0x62, 0x30, 0x30, 0x33, 0x31, 0, 0, 0, 0, 16, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF]);
    var badSklVfs = new PenumbraVfsState();
    badSklVfs.Files["chara/human/c0801/skeleton/base/b0001/skl_c0801b0001.sklb"] = badSkl;
    game.SetModOverrides(badSklVfs);
    skelDec.ClearCaches();
    var fallbackSkel = skelDec.GetBaseSkeleton(801);
    Assert(fallbackSkel is not null && fallbackSkel.Bones.Count > 90,
        $"SkeletonDecoder safely falls back to vanilla .sklb ({fallbackSkel?.Bones.Count} bones) if a modded .sklb is unreadable");
    game.ClearModOverrides();
    skelDec.ClearCaches();

    var hairTestMod = new PenumbraModInfo { FolderName = "ExternalHairMod", ModDirectory = tmpSklDir, Name = "External Hair" };
    hairTestMod.DefaultFiles["chara/human/c0801/obj/hair/h0115/model/c0801h0115_hir.mdl"] = badSkl;
    hairTestMod.DefaultFiles["chara/human/c1701/obj/hair/h0007/model/c1701h0007_hir.mdl"] = badSkl;
    var affectedHairs = hairTestMod.GetAffectedHairIds();
    Assert(affectedHairs.SequenceEqual([7, 115]), "PenumbraModInfo.GetAffectedHairIds detects modified hairstyles (h0007, h0115)");
    Assert(!hairTestMod.IsLocallyInstalled && !PenumbraModService.UninstallModToRecycleBin(hairTestMod, out _),
        "UninstallModToRecycleBin refuses to delete external directories outside XivCharViewer\\Mods");
}
finally
{
    if (Directory.Exists(tmpSklDir)) Directory.Delete(tmpSklDir, recursive: true);
}

// 17. Brio (.pose v3 & legacy CMTool .cmp) + Customize+ (v7 Base64/GZip, Profiles, Templates, Mirroring & Exact YawPitchRoll)
var sampleBrioBones = new Dictionary<string, BrioBoneTransform>
{
    ["n_hara"] = new()
    {
        Position = new System.Numerics.Vector3(0.0f, 0.92f, 0.01f),
        Rotation = System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY, 0.35f)),
        Scale = System.Numerics.Vector3.One,
        HasPosition = true,
        HasRotation = true,
        HasScale = true
    },
    ["j_kao"] = new()
    {
        Position = new System.Numerics.Vector3(0.0f, 1.48f, 0.02f),
        Rotation = System.Numerics.Quaternion.Normalize(System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX, -0.2f)),
        Scale = System.Numerics.Vector3.One,
        HasPosition = true,
        HasRotation = true,
        HasScale = true
    },
    ["j_f_eye_l"] = new()
    {
        Position = new System.Numerics.Vector3(0.03f, 1.52f, 0.07f),
        Rotation = System.Numerics.Quaternion.Identity,
        Scale = System.Numerics.Vector3.One,
        HasPosition = true,
        HasRotation = true,
        HasScale = true
    }
};
string brioJson = BrioPoseService.ExportPoseJson(sampleBrioBones, "0801", 1);
var brioParsed = BrioPoseService.ParsePoseJson(brioJson, "RoundTripPose");
Assert(brioParsed.FileVersion == 3 && brioParsed.Bones.Count == 3 && brioParsed.RaceSexId == "0801" && brioParsed.FaceId == 1,
    $"Brio v3 .pose exported & re-parsed cleanly ({brioParsed.Bones.Count} bones)");
Assert(MathF.Abs(brioParsed.Bones["n_hara"].Position.Y - 0.92f) < 0.0001f &&
       MathF.Abs(System.Numerics.Quaternion.Dot(brioParsed.Bones["j_kao"].Rotation, sampleBrioBones["j_kao"].Rotation)) > 0.9999f,
    "Brio v3 .pose preserves exact Model-Space positions & quaternions");
Assert(BrioPoseService.ShouldApplyBoneForScope("n_hara", BrioPoseScope.BodyOnly) &&
       !BrioPoseService.ShouldApplyBoneForScope("j_f_eye_l", BrioPoseScope.BodyOnly) &&
       BrioPoseService.ShouldApplyBoneForScope("j_f_eye_l", BrioPoseScope.ExpressionOnly) &&
       !BrioPoseService.ShouldApplyBoneForScope("n_hara", BrioPoseScope.ExpressionOnly),
    "Brio BodyOnly and ExpressionOnly bone scopes filter facial vs body bones accurately");

// Anamnesis friendly names & legacy CMTool .cmp hex-float parsing
string anaJson = """{ "Bones": { "Head": { "Position": "0, 1.5, 0", "Rotation": "0, 0, 0, 1", "Scale": "1, 1, 1" } } }""";
var anaParsed = BrioPoseService.ParsePoseJson(anaJson, "AnamnesisTest");
Assert(anaParsed.Bones.ContainsKey("j_kao"), "BrioPoseService sanitizes Anamnesis friendly bone names (Head -> j_kao)");

string cmpJson = """{ "Race": "4", "SpineA": "00 00 00 00 00 00 00 00 00 00 00 00 00 00 80 3F", "SpineASize": "00 00 80 3F 00 00 80 3F 00 00 80 3F" }""";
var cmpParsed = BrioPoseService.ParsePoseJson(cmpJson, "LegacyCmp", isCmToolHint: true);
Assert(cmpParsed.IsLegacyCmTool && cmpParsed.Bones.TryGetValue("j_sebo_a", out var cmpSpine) && cmpSpine.HasRotation && MathF.Abs(cmpSpine.Rotation.W - 1f) < 0.0001f,
    "BrioPoseService parses legacy CMTool (.cmp) hex-float quaternions & scales cleanly");

// Customize+ v7 Base64 (GZip with inner version byte) + Profile multi-template merging + Mirroring
var cpTpl1 = new CustomizeTemplate
{
    Name = "Body Proportions",
    Bones = new Dictionary<string, CustomizeBoneTransform>
    {
        ["n_root"] = new() { Scaling = new System.Numerics.Vector3(1.05f, 1.05f, 1.05f) },
        ["j_mune_l"] = new()
        {
            Scaling = new System.Numerics.Vector3(1.25f, 1.20f, 1.25f),
            Translation = new System.Numerics.Vector3(0.01f, 0.0f, 0.02f),
            Rotation = new System.Numerics.Vector3(10f, -5f, 3f),
            PropagateScale = true
        }
    }
};
string cpB64 = CustomizePlusService.ExportTemplateToBase64(cpTpl1);
var cpDecoded = CustomizePlusService.ImportFromBase64OrJson(cpB64);
bool hasBust = cpDecoded.Bones.TryGetValue("j_mune_l", out var cpBust);
Assert(cpDecoded.Version == CustomizeTemplate.CurrentVersion &&
       cpDecoded.Name == "Body Proportions" &&
       hasBust &&
       MathF.Abs(cpBust!.Scaling.X - 1.25f) < 0.0001f &&
       MathF.Abs(cpBust.Rotation.X - 10f) < 0.001f &&
       cpBust.PropagateScale,
    $"Customize+ v7 Base64 (GZip + inner version byte) round-trips cleanly ({cpB64.Length} chars)");

var cpMirror = cpBust!.GetMirrored();
Assert(CustomizePlusService.GetMirrorBoneName("j_mune_l") == "j_mune_r" &&
       MathF.Abs(cpMirror.Translation.Z - (-0.02f)) < 0.0001f &&
       MathF.Abs(cpMirror.Rotation.X - (-10f)) < 0.001f &&
       MathF.Abs(cpMirror.Rotation.Z - 3f) < 0.001f,
    "Customize+ bone mirroring flips Z translation and X/Y rotations to twin _r bone");

var cpTpl2 = new CustomizeTemplate
{
    Name = "Head Override",
    Bones = new Dictionary<string, CustomizeBoneTransform>
    {
        ["j_kao"] = new() { Scaling = new System.Numerics.Vector3(0.95f, 0.95f, 0.95f) }
    }
};
var cpTplDisabled = new CustomizeTemplate
{
    Name = "Disabled Override",
    Bones = new Dictionary<string, CustomizeBoneTransform>
    {
        ["j_kao"] = new() { Scaling = new System.Numerics.Vector3(2.0f, 2.0f, 2.0f) }
    }
};
var cpProfile = new CustomizeProfile
{
    Name = "Main Character",
    Enabled = true,
    TemplateIds = [cpTpl1.UniqueId, cpTpl2.UniqueId, cpTplDisabled.UniqueId],
    DisabledTemplateIds = [cpTplDisabled.UniqueId]
};
var mergedCp = cpProfile.ResolveMergedBones(new Dictionary<Guid, CustomizeTemplate>
{
    [cpTpl1.UniqueId] = cpTpl1,
    [cpTpl2.UniqueId] = cpTpl2,
    [cpTplDisabled.UniqueId] = cpTplDisabled
});
Assert(mergedCp.Count == 3 && MathF.Abs(mergedCp["j_kao"].Scaling.X - 0.95f) < 0.0001f,
    $"Customize+ Profile merges enabled templates and ignores disabled templates ({mergedCp.Count} bones)");

// 18. Complete Armor Sets catalog & Emote Grouping by Type
int totalSets = equipment.GetSetCount();
Assert(totalSets > 500, $"EquipmentCatalog grouped {totalSets} complete/multi-piece armor sets from game data");
var typeBSets = equipment.SearchSets("No.2 Type B", 10, XivClan.SeekerOfTheSun, XivGender.Female, onlyCompatible: true);
Assert(typeBSets.Count > 0 && typeBSets[0].PieceCount == 5,
    $"Complete set lookup resolved '{typeBSets.FirstOrDefault()?.Name}' ({typeBSets.FirstOrDefault()?.PieceCount} pieces)");
var abyssosSets = equipment.SearchSets("Abyssos", 20, XivClan.SeekerOfTheSun, XivGender.Female, onlyCompatible: true);
Assert(abyssosSets.Count >= 5 && abyssosSets.Any(s => s.Name.Contains("of Maiming", StringComparison.OrdinalIgnoreCase) && s.PieceCount == 5),
    $"Role-separated raid armor sets resolved cleanly ({abyssosSets.Count} Abyssos sets)");

var emoteGroupsPopulated = Enum.GetValues<EmoteGroup>().All(g => emotes.GetCountByGroup(g) > 0);
Assert(emoteGroupsPopulated,
    $"All 6 EmoteGroup categories populated ({string.Join(", ", Enum.GetValues<EmoteGroup>().Select(g => $"{g}={emotes.GetCountByGroup(g)}"))})");
var danceResults = emotes.SearchEmotes("Dance", 50, EmoteGroup.Dances);
var sitResults = emotes.SearchEmotes("Sit", 50, EmoteGroup.Poses);
Assert(danceResults.Count > 0 && sitResults.Count > 0,
    $"Emote category filter returns expected matches (Dances='Dance' -> {danceResults.Count}, Poses='Sit' -> {sitResults.Count})");

// 19. EQP forearm vs upper-arm sleeve hiding (Abyssos Fending Hands=0x0D & Abyss Gauntlets Hands=0x0F) + HideBackfaces Z-fighting guard
var fendingSet = equipment.SearchSets("Abyssos of Fending", 5, XivClan.SeekerOfTheSun, XivGender.Female, true).FirstOrDefault();
Assert(fendingSet is not null && fendingSet.PieceCount == 5, "Loaded Abyssos of Fending set for EQP arm-gap regression check");
var fendingState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female };
foreach (var (slot, item) in fendingSet!.Pieces) fendingState.Equipment[slot].Item = item;
var eqpCheck = new EqpService(game);
var fendingBodyHidden = eqpCheck.GetHiddenAttributesForBody(fendingState, tailVisible: true);
Assert(fendingBodyHidden.Contains("atr_hij") && !fendingBodyHidden.Contains("atr_ude"),
    "Mid-forearm gauntlets (0x0D, Abyssos Gauntlets of Fending) hide forearm atr_hij while keeping upper arm atr_ude visible");
var fendingFeetHidden = eqpCheck.GetHiddenAttributesForFeet(fendingState);
Assert(!fendingFeetHidden.Contains("atr_leg"),
    "LegsHideBootsS does not strip atr_leg from long knee boots (Abyssos Sollerets 0x0F)");
var longGauntlet = equipment.GetItemsByModel(328, EquipmentSlot.Hands).FirstOrDefault();
if (longGauntlet is not null)
{
    fendingState.Equipment[EquipmentSlot.Hands].Item = longGauntlet;
    var longBodyHidden = eqpCheck.GetHiddenAttributesForBody(fendingState, tailVisible: true);
    Assert(longBodyHidden.Contains("atr_hij") && longBodyHidden.Contains("atr_ude"),
        "Full-arm gauntlets (0x0F, Abyss Gauntlets) hide both forearm atr_hij and upper arm atr_ude");
}
var scoutingSet = equipment.SearchSets("Abyssos of Scouting", 5, XivClan.SeekerOfTheSun, XivGender.Female, true).FirstOrDefault();
var scoutState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female };
foreach (var (slot, item) in scoutingSet!.Pieces) scoutState.Equipment[slot].Item = item;
var scoutParts = modelDec.DecodeCharacter(scoutState, equipment);
var scoutBodyMesh = scoutParts.FirstOrDefault(p => p.PartSlot == "Gear_Body")?.Meshes.FirstOrDefault();
Assert(scoutBodyMesh?.Material?.HideBackfaces == true,
    "Abyssos Coat of Scouting material exposes HideBackfaces=true (prevents coplanar cape/lining Z-fighting)");

// 20. Penumbra string-encoded SetId ("6088") & Entry in Eqp manipulation hiding Legs (BodyShowLeg = 0)
string tmpStrEqpDir = Path.Combine(Path.GetTempPath(), $"XivStrEqp_{Guid.NewGuid():N}");
try
{
    Directory.CreateDirectory(tmpStrEqpDir);
    File.WriteAllText(Path.Combine(tmpStrEqpDir, "meta.json"),
        """{ "FileVersion": 3, "Name": "StringSetIdEqpTest", "Version": "1.0.0" }""");
    File.WriteAllText(Path.Combine(tmpStrEqpDir, "default_mod.json"),
        """
        {
          "Version": 0,
          "Manipulations": [
            {
              "Type": "Eqp",
              "Manipulation": {
                "Entry": 32259,
                "SetId": "6088",
                "Slot": "Body"
              }
            }
          ]
        }
        """);
    var strMod = PenumbraModService.LoadModFromDirectory(tmpStrEqpDir);
    Assert(strMod is not null && strMod.DefaultEqpManipulations.Count == 1 &&
           strMod.DefaultEqpManipulations[0].SetId == 6088 &&
           strMod.DefaultEqpManipulations[0].EntryBits == 32259UL,
        "Penumbra Eqp manipulation parses string-typed SetId (\"6088\") cleanly");

    var strVfs = PenumbraModService.BuildVfsState([strMod!], [strMod!.FolderName]);
    game.SetModOverrides(strVfs);
    var body6088 = equipment.GetItemsByModel(6088, EquipmentSlot.Body).FirstOrDefault();
    if (body6088 is not null)
    {
        var st6088 = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female };
        st6088.Equipment[EquipmentSlot.Body].Item = body6088;
        var parts6088 = modelDec.DecodeCharacter(st6088, equipment);
        bool hasAnyLegs = parts6088.Any(p => p.PartSlot is "Gear_Legs" or "Body_dwn");
        Assert(!hasAnyLegs,
            "Penumbra Eqp Entry=32259 (0x7E03, BodyShowLeg=0) with string SetId hides Legs & smallclothes cleanly");
    }
    game.ClearModOverrides();
}
finally
{
    if (Directory.Exists(tmpStrEqpDir)) Directory.Delete(tmpStrEqpDir, recursive: true);
}

// 21. Accessories (Ears/Neck/Wrists/Rings), Weapons (MainHand/Sub/Shield + Sheathed) & Fashion Accessories (Ornament)
int earCount = equipment.GetAccessoryCount(AccessorySlot.Ears);
int mhCount = equipment.GetWeaponCount(offHand: false);
int ohCount = equipment.GetWeaponCount(offHand: true);
int ornCount = equipment.GetFashionAccessoryCount();
Assert(earCount > 200 && mhCount > 2000 && ohCount > 200 && ornCount >= 40,
    $"Catalogs loaded: {earCount} earrings, {mhCount} main-hand weapons, {ohCount} off-hand/shields, {ornCount} fashion accessories");

var fullGearState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female };
fullGearState.Accessories[AccessorySlot.Ears].Item = equipment.SearchAccessories(AccessorySlot.Ears, "Ronkan", 5).FirstOrDefault();
fullGearState.Accessories[AccessorySlot.Neck].Item = equipment.SearchAccessories(AccessorySlot.Neck, "Ronkan", 5).FirstOrDefault();
fullGearState.Accessories[AccessorySlot.Wrists].Item = equipment.SearchAccessories(AccessorySlot.Wrists, "Ronkan", 5).FirstOrDefault();
fullGearState.Accessories[AccessorySlot.RingRight].Item = equipment.SearchAccessories(AccessorySlot.RingRight, "Ronkan", 5).FirstOrDefault();
fullGearState.Accessories[AccessorySlot.RingLeft].Item = equipment.SearchAccessories(AccessorySlot.RingLeft, "Ronkan", 5).FirstOrDefault();
fullGearState.MainHand.Item = equipment.SearchWeapons(false, "Bronze Gladius", null, 5).FirstOrDefault();
fullGearState.OffHand.Item = equipment.SearchWeapons(true, "Buckler", null, 5).FirstOrDefault();
fullGearState.FashionAccessory = equipment.SearchFashionAccessories("Angel Wings", 5).FirstOrDefault();

var fullGearParts = modelDec.DecodeCharacter(fullGearState, equipment);
int accDecoded = fullGearParts.Count(p => p.PartSlot.StartsWith("Acc_", StringComparison.Ordinal));
var mhPart = fullGearParts.FirstOrDefault(p => p.PartSlot == "Weapon_MainHand");
var ohPart = fullGearParts.FirstOrDefault(p => p.PartSlot == "Weapon_OffHand");
var ornPart = fullGearParts.FirstOrDefault(p => p.PartSlot == "Fashion_Ornament");
Assert(accDecoded == 5, $"All 5 equipped accessory slots decoded cleanly into skinned 3D meshes ({accDecoded}/5)");
Assert(mhPart is not null && mhPart.AttachBoneName == "n_buki_r" && mhPart.Meshes.Sum(m => m.Indices.Length / 3) > 50,
    $"Main-hand weapon decoded cleanly (32-byte ElementIdStruct fix: {mhPart?.Meshes.Sum(m => m.Indices.Length / 3)} tris -> {mhPart?.AttachBoneName})");
Assert(ohPart is not null && ohPart.AttachBoneName == "n_buki_tate_l" && ohPart.Meshes.Sum(m => m.Indices.Length / 3) > 50,
    $"Off-hand shield decoded cleanly ({ohPart?.Meshes.Sum(m => m.Indices.Length / 3)} tris -> {ohPart?.AttachBoneName})");
Assert(ornPart is not null && ornPart.AttachBoneName == "j_sebo_c" && ornPart.Meshes.Sum(m => m.Indices.Length / 3) > 500,
    $"Fashion Accessory (Angel Wings) decoded cleanly ({ornPart?.Meshes.Sum(m => m.Indices.Length / 3)} tris -> {ornPart?.AttachBoneName})");

// Verify dual-wield weapon produces BOTH MainHand (n_buki_r) & MainSub (n_buki_l) and Sheathed mode moves attachments to hip/back
fullGearState.MainHand.Item = equipment.SearchWeapons(false, "Hora", null, 10).FirstOrDefault(w => w.HasSubModel);
fullGearState.OffHand.Item = null;
fullGearState.FashionAccessory = equipment.SearchFashionAccessories("Parasol", 5).FirstOrDefault();
var dualParts = modelDec.DecodeCharacter(fullGearState, equipment);
Assert(dualParts.Any(p => p.PartSlot == "Weapon_MainHand" && p.AttachBoneName == "n_buki_r") &&
       dualParts.Any(p => p.PartSlot == "Weapon_MainSub" && p.AttachBoneName == "n_buki_l"),
    "Dual-wield weapon decodes both right (n_buki_r) and left (n_buki_l) hand meshes cleanly");
Assert(dualParts.Any(p => p.PartSlot == "Fashion_Ornament" && p.AttachBoneName == "n_buki_r"),
    "Parasol Fashion Accessory attaches cleanly to right hand (n_buki_r)");

fullGearState.WeaponsSheathed = true;
var monkSheathedParts = modelDec.DecodeCharacter(fullGearState, equipment);
Assert(!monkSheathedParts.Any(p => p.IsWeaponPart),
    "Pugilist/Monk fist weapons (Hora) hide cleanly when sheathed (in-game authentic)");

// Verify Rogue/Ninja daggers sheathe to left & right hip bones via official c0801.atch (j_buki_kosi_r / j_buki_kosi_l)
var daggers = equipment.SearchWeapons(false, "Bronze Daggers", null, 5).FirstOrDefault(w => w.HasSubModel);
Assert(daggers is not null, "Found Bronze Daggers dual-wield weapon");
fullGearState.MainHand.Item = daggers;
fullGearState.OffHand.Item = null;
var daggerSheathed = modelDec.DecodeCharacter(fullGearState, equipment);
Assert(daggerSheathed.Any(p => p.PartSlot == "Weapon_MainHand" && p.AttachBoneName == "j_buki_kosi_r" && p.IsSheathedWeapon) &&
       daggerSheathed.Any(p => p.PartSlot == "Weapon_MainSub" && p.AttachBoneName == "j_buki_kosi_l" && p.IsSheathedWeapon),
    "Sheathed Rogue/Ninja daggers attach cleanly via official .atch to hip bones (j_buki_kosi_r / j_buki_kosi_l)");

// Verify Paladin sword + shield sheathe via official .atch to left hip (j_buki_kosi_l) + back (j_buki_sebo_l)
var pldSword = equipment.SearchWeapons(false, "Bronze Gladius", null, 5).FirstOrDefault();
fullGearState.MainHand.Item = pldSword;
fullGearState.OffHand.Item = equipment.SearchWeapons(true, "Buckler", null, 5).FirstOrDefault();
var pldSheathed = modelDec.DecodeCharacter(fullGearState, equipment);
Assert(pldSheathed.Any(p => p.PartSlot == "Weapon_MainHand" && p.AttachBoneName == "j_buki_kosi_l") &&
       pldSheathed.Any(p => p.PartSlot == "Weapon_OffHand" && p.AttachBoneName == "j_buki_sebo_l"),
    "Sheathed Paladin Sword + Shield attach via official .atch to hip (j_buki_kosi_l) and back (j_buki_sebo_l)");

// 22. Weapon Special VFX Glow (AVFX), Weapon Skeleton/weapon.pap Animations, Per-Job vpose/bstance, Skill Filtering & Skill VFX
var excaliburZeta = equipment.SearchWeapons(false, "Excalibur Zeta", null, 5).FirstOrDefault();
var shivaWeapon = equipment.SearchWeapons(false, "Shiva's Diamond", null, 5).FirstOrDefault();
Assert(excaliburZeta is not null && shivaWeapon is not null,
    "Found VFX relic/primal weapons (Excalibur Zeta & Shiva's Diamond)");

var vfxState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, WeaponsSheathed = false };
vfxState.MainHand.Item = excaliburZeta;
var excalDrawn = modelDec.DecodeCharacter(vfxState, equipment).FirstOrDefault(p => p.PartSlot == "Weapon_MainHand");
Assert(excalDrawn?.WeaponVfx is not null && excalDrawn.WeaponVfx.VfxId > 0 &&
       excalDrawn.WeaponVfx.PrimaryColor.X > excalDrawn.WeaponVfx.PrimaryColor.Z,
    $"Excalibur Zeta drawn decodes real warm AVFX glow (vfx={excalDrawn?.WeaponVfx?.VfxId}, rgb={excalDrawn?.WeaponVfx?.PrimaryColor.X:F2},{excalDrawn?.WeaponVfx?.PrimaryColor.Y:F2},{excalDrawn?.WeaponVfx?.PrimaryColor.Z:F2})");

vfxState.MainHand.Item = shivaWeapon;
var shivaDrawn = modelDec.DecodeCharacter(vfxState, equipment).FirstOrDefault(p => p.PartSlot == "Weapon_MainHand");
Assert(shivaDrawn?.WeaponVfx is not null && shivaDrawn.WeaponVfx.VfxId > 0 &&
       shivaDrawn.WeaponVfx.PrimaryColor.Z >= shivaDrawn.WeaponVfx.PrimaryColor.X,
    $"Shiva's Diamond drawn decodes real cool ice-blue AVFX glow (vfx={shivaDrawn?.WeaponVfx?.VfxId}, rgb={shivaDrawn?.WeaponVfx?.PrimaryColor.X:F2},{shivaDrawn?.WeaponVfx?.PrimaryColor.Y:F2},{shivaDrawn?.WeaponVfx?.PrimaryColor.Z:F2})");

vfxState.WeaponsSheathed = true;
var shivaSheathed = modelDec.DecodeCharacter(vfxState, equipment).FirstOrDefault(p => p.PartSlot == "Weapon_MainHand");
Assert(shivaSheathed is not null && shivaSheathed.WeaponVfx is null,
    "Weapon AVFX glow turns off automatically when weapon is sheathed");

// 22b. Animated Weapon Skeleton & weapon.pap clips (Arcanist/Summoner Grimoire open/close!)
var grimoire = equipment.SearchWeapons(false, "Weathered Grimoire", null, 5).FirstOrDefault();
Assert(grimoire is not null, "Found Arcanist Weathered Grimoire");
var bookState = new CharacterState { Clan = XivClan.SeekerOfTheSun, Gender = XivGender.Female, WeaponsSheathed = false };
bookState.MainHand.Item = grimoire;
var bookPart = modelDec.DecodeCharacter(bookState, equipment).FirstOrDefault(p => p.PartSlot == "Weapon_MainHand");
Assert(bookPart?.WeaponSkeleton is { Bones.Count: >= 4 } && bookPart.WeaponSkeleton.FindBone("n_page_l") >= 0 && bookPart.WeaponSkeleton.FindBone("n_page_r") >= 0,
    $"Arcanist Grimoire loads dedicated weapon skeleton ({bookPart?.WeaponSkeleton?.Bones.Count} bones incl. n_page_l / n_page_r)");

var bookOpenIdle = splineDec.DecodeWeaponClip(bookPart!.WeaponModelId, bookPart.WeaponBodyId, "cbbw_id0", bookPart.FallbackWeaponModelId);
var bookClosedIdle = splineDec.DecodeWeaponClip(bookPart.WeaponModelId, bookPart.WeaponBodyId, "cbnw_id0", bookPart.FallbackWeaponModelId);
var bookDrawAnim = splineDec.DecodeWeaponClip(bookPart.WeaponModelId, bookPart.WeaponBodyId, "cbbw_activ", bookPart.FallbackWeaponModelId);
var bookSheatheAnim = splineDec.DecodeWeaponClip(bookPart.WeaponModelId, bookPart.WeaponBodyId, "cbbw_deact", bookPart.FallbackWeaponModelId);
Assert(bookOpenIdle is not null && bookClosedIdle is not null && bookDrawAnim is not null && bookSheatheAnim is not null,
    $"Grimoire weapon.pap clips decoded cleanly (open={bookOpenIdle?.Duration:F2}s, closed={bookClosedIdle?.Duration:F2}s, draw={bookDrawAnim?.Duration:F2}s, sheathe={bookSheatheAnim?.Duration:F2}s)");

var charDrawBook = splineDec.DecodeDrawOrSheatheClip(801, "bt_2bk_emp", draw: true);
var charSheatheBook = splineDec.DecodeDrawOrSheatheClip(801, "bt_2bk_emp", draw: false);
Assert(charDrawBook is not null && charSheatheBook is not null,
    $"Character per-job Draw/Sheathe animations decoded cleanly for bt_2bk_emp (draw={charDrawBook?.Duration:F2}s, sheathe={charSheatheBook?.Duration:F2}s)");

float sheatheHandOff = splineDec.EstimateWeaponHandOffTime(charSheatheBook!, skel, "n_buki_r", "j_buki2_kosi_l");
Assert(sheatheHandOff > 0.10f && sheatheHandOff < charSheatheBook!.Duration * 0.85f,
    $"FK hand-off timing locates exact mid-clip sheath contact ({sheatheHandOff:F2}s / {charSheatheBook!.Duration:F2}s)");

// 22c. Per-job Victory Pose / Battle Stance (RequiresWeapon + UsesWeaponFolder), Unarmed Combat Emotes, No Limit Breaks & Skill Filtering
var victoryEmote = emotes.SearchEmotes("Victory", 10).FirstOrDefault(e => e.TimelineKey.Contains("battle03", StringComparison.OrdinalIgnoreCase));
var battleStanceEmote = emotes.SearchEmotes("Battle Stance", 10).FirstOrDefault(e => e.TimelineKey.Contains("battle02", StringComparison.OrdinalIgnoreCase));
var boxEmote = emotes.SearchEmotes("Box", 10, EmoteGroup.Combat).FirstOrDefault(e => e.Name.Equals("Box", StringComparison.OrdinalIgnoreCase));
var powerUpEmote = emotes.SearchEmotes("Power Up", 10, EmoteGroup.Combat).FirstOrDefault();
Assert(victoryEmote is not null && victoryEmote.RequiresWeapon && victoryEmote.UsesWeaponFolder && victoryEmote.KeepWeaponsVisible &&
       battleStanceEmote is not null && battleStanceEmote.RequiresWeapon && battleStanceEmote.UsesWeaponFolder && battleStanceEmote.KeepWeaponsVisible,
    "Victory Pose (battle03) and Battle Stance (battle02) require an equipped weapon and resolve per-job bt_* folders");
Assert(boxEmote is not null && !boxEmote.KeepWeaponsVisible && !boxEmote.RequiresWeapon &&
       powerUpEmote is not null && !powerUpEmote.KeepWeaponsVisible && !powerUpEmote.RequiresWeapon,
    "Unarmed emotes in Combat & Victory (Box, Power Up) hide equipped weapons cleanly");

string? pldVictoryPap = emotes.ResolvePapForRace(801, victoryEmote!.TimelineKey, AtchService.GetBattleAnimFolder(pldSword));
string? smnVictoryPap = emotes.ResolvePapForRace(801, victoryEmote.TimelineKey, AtchService.GetBattleAnimFolder(grimoire));
Assert(pldVictoryPap is not null && pldVictoryPap.Contains("bt_swd_sld") &&
       smnVictoryPap is not null && smnVictoryPap.Contains("bt_2bk_emp") && pldVictoryPap != smnVictoryPap,
    $"Victory Pose resolves job-specific animations per equipped weapon (PLD={pldVictoryPap}, SMN={smnVictoryPap})");

int combatSkillTotal = emotes.GetCountByGroup(EmoteGroup.CombatSkills);
int noWepSkills = emotes.GetCountByGroup(EmoteGroup.CombatSkills, equippedWeapon: null, filterCombatByWeapon: true);
var allCombatSkills = emotes.SearchEmotes(null, 2000, EmoteGroup.CombatSkills);
var pldSkills = emotes.SearchEmotes(null, 2000, EmoteGroup.CombatSkills, equippedWeapon: pldSword, filterCombatByWeapon: true);
var smnSkills = emotes.SearchEmotes(null, 2000, EmoteGroup.CombatSkills, equippedWeapon: grimoire, filterCombatByWeapon: true);
Assert(!allCombatSkills.Any(s => s.JobAbbreviation == "LB" || s.TimelineKey.Contains("limitbreak/", StringComparison.OrdinalIgnoreCase)),
    "Limit Breaks excluded cleanly from Combat Skills list");
Assert(combatSkillTotal >= 550 && noWepSkills == 0 && pldSkills.Count >= 15 && smnSkills.Count >= 15 &&
       pldSkills.All(s => s.JobAbbreviation is "PLD" or "GLA") &&
       smnSkills.All(s => s.JobAbbreviation is "SMN" or "ACN" or "SCH"),
    $"Combat skills filtered strictly by equipped weapon (total={combatSkillTotal}, unarmed={noWepSkills}, PLD={pldSkills.Count}, SMN/SCH={smnSkills.Count})");

var sampleSocial = emotes.SearchEmotes("Wave", maxResults: 10).FirstOrDefault(e => e.Group == EmoteGroup.Social);
Assert(sampleSocial is not null && !sampleSocial.KeepWeaponsVisible && !sampleSocial.RequiresWeapon,
    $"Non-combat emote ({sampleSocial?.Name}) hides weapons until Stop and does not require a weapon");

// 22d. Combat Skill Animation + Real .tmb/.avfx/.atex Spell & Weaponskill VFX Decoding
var goringBlade = pldSkills.FirstOrDefault(s => s.Name.Contains("Goring Blade", StringComparison.OrdinalIgnoreCase)) ?? pldSkills[0];
var ruinSpell = smnSkills.FirstOrDefault(s => s.Name.Contains("Ruin", StringComparison.OrdinalIgnoreCase)) ?? smnSkills[0];
var decodedSkillAnim = splineDec.DecodePap(goringBlade.PapPath, goringBlade.Name);
var skillVfx = AvfxGlowDecoder.DecodeSkillVfx(game, goringBlade, texDec);
var spellVfx = AvfxGlowDecoder.DecodeSkillVfx(game, ruinSpell, texDec);
Assert(decodedSkillAnim is not null && decodedSkillAnim.Duration > 0.05f && decodedSkillAnim.Tracks.Count > 5,
    $"Combat skill animation decoded cleanly ({goringBlade.Name}: {decodedSkillAnim?.Duration:F2}s, {decodedSkillAnim?.Tracks.Count} bone tracks)");
Assert(skillVfx is not null && skillVfx.SourceAvfxPaths.Length > 0 && skillVfx.StreamTexture is not null &&
       spellVfx is not null && spellVfx.CircleTexture is not null && spellVfx.ParticleTexture is not null,
    $"Combat skill & spell VFX decode real FFXIV .atex textures ({goringBlade.Name} stream={skillVfx?.StreamTexture?.Width}x{skillVfx?.StreamTexture?.Height}, {ruinSpell.Name} circle={spellVfx?.CircleTexture?.Width}x{spellVfx?.CircleTexture?.Height})");

// 23. Slash Command Search, Emote VFX (Divine Tiara incl. 3D AVFX Modl) & Emote Props (Devour Taco C198)
var byVpose = emotes.SearchEmotes("/vpose", 10);
var byTacoCmd = emotes.SearchEmotes("/devourtaco", 10);
var byTiaraCmd = emotes.SearchEmotes("/divinetiara", 10);
var byIceheart = emotes.SearchEmotes("iceheart", 10);
Assert(byVpose.Any(e => e.Name == "Victory") &&
       byTacoCmd.Any(e => e.Name == "Devour Taco") &&
       byTiaraCmd.Any(e => e.Name == "Divine Tiara") &&
       byIceheart.Any(e => e.Name == "Diamond Dust"),
    "Emote search matches official slash commands with or without leading '/' (/vpose, /devourtaco, /divinetiara, iceheart)");

var divineTiara = byTiaraCmd.First(e => e.Name == "Divine Tiara");
string? tiaraPap = emotes.ResolvePapForRace(801, divineTiara.TimelineKey, "bt_swd_sld");
var tiaraAnim = splineDec.DecodePap(tiaraPap!, divineTiara.Name);
var tiaraVfx = tiaraAnim is not null ? AvfxGlowDecoder.DecodeEmoteVfx(game, tiaraAnim.EmbeddedAvfxPaths, divineTiara.Name, texDec) : null;
Assert(tiaraAnim is not null && tiaraAnim.EmbeddedAvfxPaths.Count > 0 &&
       tiaraVfx is not null && tiaraVfx.Models is { Count: >= 1 } && tiaraVfx.Models[0].Positions.Length >= 300,
    $"Divine Tiara emote decodes embedded AVFX + real 3D Modl geometry ({tiaraVfx?.Models?[0].Positions.Length} verts, {tiaraVfx?.Models?[0].Indices.Length / 3} tris)");

var devourTaco = byTacoCmd.First(e => e.Name == "Devour Taco");
var tacoAnim = splineDec.DecodePap(devourTaco.PapPath, devourTaco.Name);
Assert(tacoAnim is not null && tacoAnim.EmoteProps.Count == 1 &&
       tacoAnim.EmoteProps[0].WeaponId == 9901 && tacoAnim.EmoteProps[0].BodyId == 41,
    $"Devour Taco .pap TMB extracts C198 taco prop cleanly (w{tacoAnim?.EmoteProps[0].WeaponId:D4}b{tacoAnim?.EmoteProps[0].BodyId:D4} -> {tacoAnim?.EmoteProps[0].AttachBoneName})");

var tacoPart = modelDec.DecodeEmoteProp(tacoAnim!.EmoteProps[0], targetRaceCode: 801, equipmentCatalog: equipment);
Assert(tacoPart is not null && tacoPart.Meshes.Sum(m => m.Indices.Length / 3) > 1000 &&
       MathF.Abs(tacoPart.AttachLocalScale.X - 0.85f) < 0.02f,
    $"Devour Taco 3D prop decoded with racial .atch scale ({tacoPart?.Meshes.Sum(m => m.Indices.Length / 3)} tris, scale={tacoPart?.AttachLocalScale.X:F2}x for c0801)");

// 24. Multi-Stage _start -> _loop Emotes (/bouquet kneeling!), Timed C010 Facial Cues, Prop Bone Tracks & All-Categories Filter
var bouquetEmote = emotes.SearchEmotes("/bouquet", 10).FirstOrDefault(e => e.Name == "Bouquet");
Assert(bouquetEmote is not null &&
       bouquetEmote.StartTimelineKey == "emote_sp/sp62_start" &&
       bouquetEmote.TimelineKey == "emote_sp/sp62_loop" &&
       !string.IsNullOrEmpty(bouquetEmote.StartPapPath),
    $"Bouquet emote exposes paired intro->loop timelines ({bouquetEmote?.StartTimelineKey} -> {bouquetEmote?.TimelineKey})");

var bouquetStartAnim = splineDec.DecodePap(bouquetEmote!.StartPapPath!, "BouquetStart");
var bouquetLoopAnim = splineDec.DecodePap(bouquetEmote.PapPath, "BouquetLoop");
BoneAnimationTrack? bqHara = null;
BoneAnimationTrack? bqBuki = null;
bool hasBqTracks = bouquetStartAnim is not null && bouquetLoopAnim is not null &&
    bouquetStartAnim.Tracks.TryGetValue("n_hara", out bqHara) &&
    bouquetLoopAnim.Tracks.TryGetValue("n_buki_r", out bqBuki);
Assert(hasBqTracks &&
       bqHara!.Positions[0].Y > 0.95f && bqHara.Positions[^1].Y < 0.65f &&
       bqBuki!.HasPosition && bqBuki.Positions[0].Y > 0.15f,
    $"Bouquet intro kneels ({bqHara?.Positions[0].Y:F2}m -> {bqHara?.Positions[^1].Y:F2}m) and loop carries animated n_buki_r prop offset ({bqBuki?.Positions[0].Y:F3}m)");

var gulpEmote = emotes.SearchEmotes("Gridanian Gulp", 10).FirstOrDefault();
var gulpAnim = gulpEmote is not null ? splineDec.DecodePap(gulpEmote.PapPath, gulpEmote.Name) : null;
Assert(gulpAnim is not null && gulpAnim.FacialCues.Count >= 6 &&
       tacoAnim.FacialCues.Count >= 10 &&
       tacoAnim.FacialCues.Any(c => c.ClipName == "cfxf_eat_paku") &&
       tacoAnim.FacialCues.Any(c => c.ClipName == "cfxf_eat_mogu"),
    $"Timed C010 facial cues extracted accurately (Gridanian Gulp={gulpAnim?.FacialCues.Count}, Devour Taco={tacoAnim.FacialCues.Count})");

var eatPakuFace = splineDec.DecodeFacialClip(801, 2, "cfxf_eat_paku");
var eatMoguFace = splineDec.DecodeFacialClip(801, 2, "cfxf_eat_mogu");
var bubbleFace = splineDec.DecodeFacialClip(801, 2, "cfxf_emot_bubble");
var satisfiedFace = splineDec.DecodeFacialClip(801, 2, "cfxf_satisfied");
Assert(eatPakuFace is not null && eatMoguFace is not null && bubbleFace is not null && satisfiedFace is not null &&
       eatPakuFace.Duration is >= 0.50f and <= 0.65f &&
       eatMoguFace.Duration is >= 0.55f and <= 0.65f,
    $"All emote facial cues decode with natural single-cycle eating duration (paku={eatPakuFace?.Duration:F2}s, mogu={eatMoguFace?.Duration:F2}s)");

var regularOnlyEmotes = emotes.SearchEmotes(null, 2000, groupFilter: null, equippedWeapon: pldSword, filterCombatByWeapon: true, includeCombatSkills: false);
var distinctRegularGroups = regularOnlyEmotes.Select(e => e.Group).Distinct().ToHashSet();
Assert(!distinctRegularGroups.Contains(EmoteGroup.CombatSkills) &&
       distinctRegularGroups.Contains(EmoteGroup.Social) &&
       distinctRegularGroups.Contains(EmoteGroup.Reactions) &&
       distinctRegularGroups.Contains(EmoteGroup.Dances) &&
       distinctRegularGroups.Contains(EmoteGroup.Poses) &&
       distinctRegularGroups.Contains(EmoteGroup.Combat) &&
       distinctRegularGroups.Contains(EmoteGroup.Special),
    $"All-Categories query includes all 6 regular emote categories ({regularOnlyEmotes.Count} emotes) and excludes CombatSkills cleanly");

// 25. Divine Arm / Disk / Tiara Luminous Orb AVFX BindPoints + In-Game Idle & /cpose (Stand, Sit Chair/Ground, Lie, Battle)
var divineArm = emotes.SearchEmotes("Divine Arm", 5).FirstOrDefault(e => e.Name == "Divine Arm");
var divineDisk = emotes.SearchEmotes("Divine Disk", 5).FirstOrDefault(e => e.Name == "Divine Disk");
var armAnim = divineArm is not null ? splineDec.DecodePap(emotes.ResolvePapForRace(801, divineArm.TimelineKey, "bt_swd_sld")!, divineArm.Name) : null;
var diskAnim = divineDisk is not null ? splineDec.DecodePap(emotes.ResolvePapForRace(801, divineDisk.TimelineKey, "bt_swd_sld")!, divineDisk.Name) : null;
var armVfx = armAnim is not null ? AvfxGlowDecoder.DecodeEmoteVfx(game, armAnim.EmbeddedAvfxPaths, divineArm!.Name, texDec) : null;
var diskVfx = diskAnim is not null ? AvfxGlowDecoder.DecodeEmoteVfx(game, diskAnim.EmbeddedAvfxPaths, divineDisk!.Name, texDec) : null;
Assert(armVfx is not null && armVfx.BindPoints is { Count: >= 1 } && armVfx.BindPoints.Any(b => b.BindPointId == 32) && armVfx.FlareTexture is not null &&
       diskVfx is not null && diskVfx.BindPoints is { Count: >= 2 } && diskVfx.FlareTexture is not null &&
       tiaraVfx is not null && tiaraVfx.BindPoints is { Count: >= 3 } && tiaraVfx.BindPoints.Any(b => b.BindPointId == 25) && tiaraVfx.FlareTexture is not null,
    $"Divine Arm/Disk/Tiara AVFX decode luminous orb BindPoints & starburst flare texture (Arm={armVfx?.BindPoints?.Count}, Disk={diskVfx?.BindPoints?.Count}, Tiara={tiaraVfx?.BindPoints?.Count})");

var standIdle = splineDec.DecodeInGameIdleClip(801, weaponBtFolder: null);
var pldBattleIdle = splineDec.DecodeInGameIdleClip(801, weaponBtFolder: "bt_swd_sld");
Assert(standIdle is not null && standIdle.Tracks.Count > 50 &&
       pldBattleIdle is not null && pldBattleIdle.Tracks.Count > 50,
    $"In-Game default idle clips decode cleanly (Standing={standIdle?.Tracks.Count} tracks, PLD Battle={pldBattleIdle?.Tracks.Count} tracks)");

var standPoses = splineDec.GetInGameIdlePoseOptions(801, IdleStance.Standing, weaponDrawn: false);
var sitChairPoses = splineDec.GetInGameIdlePoseOptions(801, IdleStance.SitChair, weaponDrawn: false);
var sitGroundPoses = splineDec.GetInGameIdlePoseOptions(801, IdleStance.SitGround, weaponDrawn: false);
var liePoses = splineDec.GetInGameIdlePoseOptions(801, IdleStance.LieDown, weaponDrawn: false);
var battlePoses = splineDec.GetInGameIdlePoseOptions(801, IdleStance.Standing, weaponDrawn: true, weaponBtFolder: "bt_swd_sld");
Assert(standPoses.Count >= 7 && sitChairPoses.Count >= 5 && sitGroundPoses.Count >= 4 && liePoses.Count >= 3 && battlePoses.Count >= 2,
    $"In-Game /cpose options enumerated cleanly (Stand={standPoses.Count}, SitChair={sitChairPoses.Count}, SitGround={sitGroundPoses.Count}, Lie={liePoses.Count}, Battle={battlePoses.Count})");

// Verify facial cues on /cpose loops (sleeping/lying closed eyes & battle /cpose serious expression)
var lieSleepOpt = liePoses.FirstOrDefault(o => o.LoopPapPath.Contains("l_pose02", StringComparison.OrdinalIgnoreCase));
var battleCposeOpt = battlePoses.FirstOrDefault(o => o.LoopPapPath.Contains("b_pose01", StringComparison.OrdinalIgnoreCase));
var lieSleepAnim = lieSleepOpt is not null ? splineDec.DecodePap(lieSleepOpt.LoopPapPath, "l_pose02") : null;
var battleCposeAnim = battleCposeOpt is not null ? splineDec.DecodePap(battleCposeOpt.LoopPapPath, "b_pose01") : null;
var sleepFace = splineDec.DecodeFacialClip(801, 2, "cfxf_sleep");
var saluteFace = splineDec.DecodeFacialClip(801, 2, "cfxf_salute");
Assert(lieSleepAnim is not null && lieSleepAnim.FacialCues.Any(c => c.ClipName == "cfxf_sleep") &&
       battleCposeAnim is not null && battleCposeAnim.FacialCues.Any(c => c.ClipName == "cfxf_salute") &&
       sleepFace is not null && saluteFace is not null,
    "In-Game /cpose loops decode synchronized facial cues (l_pose02 cfxf_sleep, b_pose01 cfxf_salute)");

// 26. Studio GPose Pro Delivery 1: Look-At anatomical math, rear-camera falloff & Studio localization
var lookOff = StudioLookAtMath.Compute(0.5f, 0.2f, 1.0f, LookAtMode.Off);
var lookEyes = StudioLookAtMath.Compute(0.4f, 0.1f, 1.0f, LookAtMode.EyesOnly);
var lookHead = StudioLookAtMath.Compute(0.5f, 0.2f, 1.0f, LookAtMode.EyesAndHead);
var lookExtreme = StudioLookAtMath.Compute(1.0f, 0.8f, 0.3f, LookAtMode.EyesAndHead);
var lookBehind = StudioLookAtMath.Compute(0.0f, 0.0f, -1.0f, LookAtMode.EyesAndHead);
Assert(lookOff.VisibilityWeight == 0f &&
       lookEyes.HeadYawRad == 0f && lookEyes.NeckYawRad == 0f && lookEyes.EyeYawRad > 0.2f &&
       lookHead.NeckYawRad > 0.05f && lookHead.HeadYawRad > 0.15f && lookHead.EyeYawRad > 0.05f &&
       MathF.Abs(lookExtreme.HeadYawRad) <= (38.5f * MathF.PI / 180f) &&
       MathF.Abs(lookExtreme.EyeYawRad) <= (24.5f * MathF.PI / 180f) &&
       lookBehind.VisibilityWeight == 0f && lookBehind.HeadYawRad == 0f,
    "StudioLookAtMath enforces anatomical eye/head/neck limits and fades cleanly behind character");

L.SetLanguage("pt-BR");
bool ptStudio = L.T("tab.studio.title") == "ESTÚDIO GPOSE PRO" && L.T("cam.lookat") == "Olhar";
L.SetLanguage("en");
bool enStudio = L.T("tab.studio.title") == "GPOSE PRO STUDIO" && L.T("cam.lookat") == "Look-At";
L.SetLanguage("ja");
bool jaStudio = L.T("tab.studio.title") == "GPose スタジオ" && L.T("cam.lookat") == "目線";
L.SetLanguage("pt-BR");
Assert(ptStudio && enStudio && jaStudio, "Studio GPose Pro tab & Look-At strings localized cleanly across pt-BR, en, and ja");

// 27. Studio GPose Pro Delivery 2: Orbital Light Math, Mood & Filter Presets, and JSON Preset Persistence
var (lx, ly, lz) = StudioLightMath.OrbitalToCartesian(45f, 1.80f, 2.0f);
var (azBack, hBack, dBack) = StudioLightMath.CartesianToOrbital(lx, ly, lz);
Assert(MathF.Abs(azBack - 45f) < 0.05f && MathF.Abs(hBack - 1.80f) < 0.001f && MathF.Abs(dBack - 2.0f) < 0.001f,
    $"StudioLightMath orbital <-> cartesian round-trips accurately ({azBack:F1}°, h={hBack:F2}m, d={dBack:F2}m)");

var (pr, pg, pb) = StudioLightMath.ParseHexRgb("#2EE8FF");
string hexBack = StudioLightMath.ToHexRgb(pr, pg, pb);
Assert(hexBack == "#2EE8FF", $"StudioLightMath hex RGB round-trips accurately ({hexBack})");

var testPreset = new StudioGposePreset { Name = "Neon Portrait Test", SkyboxMode = 6, LookAtMode = LookAtMode.EyesAndHead, LookAtTarget = LookAtTarget.MouseCursor };
testPreset.Camera.Fov = 24f;
testPreset.Camera.RollDegrees = -8f;
testPreset.Camera.DofEnabled = true;
StudioLightingPresets.ApplyPreset(testPreset.Lighting, "rim_neon");
StudioPostPresets.ApplyPreset(testPreset.PostProcess, "cinematic");

string tmpStudioDir = Path.Combine(Path.GetTempPath(), $"XivStudioPreset_{Guid.NewGuid():N}");
try
{
    string savedFile = StudioPresetService.SavePreset(testPreset, tmpStudioDir);
    var listed = StudioPresetService.ListPresets(tmpStudioDir);
    var loaded = StudioPresetService.LoadPresetFile(savedFile);
    Assert(listed.Count == 1 && listed[0].Name == "Neon Portrait Test" &&
           loaded is not null && loaded.SkyboxMode == 6 && loaded.LookAtMode == LookAtMode.EyesAndHead &&
           loaded.LookAtTarget == LookAtTarget.MouseCursor &&
           MathF.Abs(loaded.Camera.Fov - 24f) < 0.01f && MathF.Abs(loaded.Camera.RollDegrees - (-8f)) < 0.01f &&
           loaded.Camera.DofEnabled &&
           loaded.Lighting.UseCustomLights && loaded.Lighting.Lights.Length == 3 && loaded.Lighting.Lights[1].ColorHex == "#2EE8FF" &&
           loaded.PostProcess.FilterPreset == "cinematic" && loaded.PostProcess.BloomEnabled && loaded.PostProcess.Vignette > 0.3f,
        "StudioPresetService saves, lists, and reloads complete GPose Studio presets (.json) cleanly");
}
finally
{
    if (Directory.Exists(tmpStudioDir)) Directory.Delete(tmpStudioDir, recursive: true);
}

L.SetLanguage("en");
bool enLights = L.T("studio.sec.lights") == "GPose Lighting (3 Lights)" && L.T("studio.post.preset.noir") == "Noir (B&W)";
L.SetLanguage("ja");
bool jaLights = L.T("studio.sec.lights") == "GPose ライティング（3灯）" && L.T("studio.post.preset.sepia") == "セピア";
L.SetLanguage("pt-BR");
Assert(enLights && jaLights, "Studio GPose Pro Delivery 2 lighting & filter keys localized cleanly across pt-BR, en, and ja");

// 28. Community Export Suite: Glamour Card metadata, Discord Markdown, Artist #HEX Palette & Pure-C# GIF89a Encoder
var cardState = new CharacterState
{
    Clan = XivClan.SeekerOfTheSun,
    Gender = XivGender.Female,
    EnableHairHighlights = true,
    EnableOddEyes = true,
    LipMode = 1,
    VisorOpen = true
};
if (fendingSet is not null)
{
    foreach (var (slot, item) in fendingSet.Pieces)
    {
        cardState.Equipment[slot].Item = item;
        cardState.Equipment[slot].Dye1Id = 1; // Snow White
        cardState.Equipment[slot].Dye2Id = 2; // Ash Grey
    }
}
cardState.Facewear = equipment.SearchFacewear("", 1).FirstOrDefault();
var cardSummary = CommunityExportBuilder.BuildGlamourSummary(
    cardState, equipment, "Abyssos Knight", "Y'shtola", "Behemoth", includeEmptyMainSlots: false);
string discordMd = CommunityExportBuilder.BuildDiscordMarkdown(cardSummary);
Assert(cardSummary.MinLevel >= 90 &&
       cardSummary.CompatibleJobsLabel.Contains("PLD", StringComparison.OrdinalIgnoreCase) &&
       cardSummary.Items.Any(i => i.ExtraTag == "/visor") &&
       cardSummary.Items.Any(i => i.Dye1 is not null && i.Dye2 is not null) &&
       cardSummary.ColorSwatches.Count >= 6 &&
       cardSummary.ColorSwatches.All(s => s.HexCode.StartsWith('#') && s.HexCode.Length == 7) &&
       discordMd.Contains("Abyssos Knight") && discordMd.Contains("[/visor]"),
    $"CommunityExportBuilder produces Glamour Card summary (Lv.{cardSummary.MinLevel} {cardSummary.CompatibleJobsLabel}, {cardSummary.Items.Count} items, {cardSummary.ColorSwatches.Count} #HEX swatches) & Discord Markdown");

// Pure-C# GIF89a encoder (opaque + transparent multi-frame verification)
var gifFrames = new List<GifFrameRgba>();
for (int f = 0; f < 4; f++)
{
    byte[] px = new byte[32 * 24 * 4];
    for (int y = 0; y < 24; y++)
    {
        for (int x = 0; x < 32; x++)
        {
            int o = (y * 32 + x) * 4;
            bool inside = x >= 4 + f * 3 && x < 18 + f * 3 && y >= 4 && y < 20;
            px[o + 0] = inside ? (byte)(80 + x * 5) : (byte)0;
            px[o + 1] = inside ? (byte)(120 + y * 5) : (byte)0;
            px[o + 2] = inside ? (byte)210 : (byte)0;
            px[o + 3] = inside ? (byte)255 : (byte)0;
        }
    }
    gifFrames.Add(new GifFrameRgba(32, 24, px));
}
byte[] gifOpaque = GifEncoder.EncodeToBytes(gifFrames, fps: 20, transparent: false);
byte[] gifTransp = GifEncoder.EncodeToBytes(gifFrames, fps: 20, transparent: true);
string gifHdr = System.Text.Encoding.ASCII.GetString(gifTransp, 0, 6);
bool hasNetscape = System.Text.Encoding.ASCII.GetString(gifTransp).Contains("NETSCAPE2.0");
Assert(gifHdr == "GIF89a" && hasNetscape && gifOpaque[^1] == 0x3B && gifTransp[^1] == 0x3B &&
       gifOpaque.Length > 900 && gifTransp.Length > 900,
    $"Pure-C# GifEncoder outputs valid animated GIF89a with NETSCAPE2.0 loop (opaque={gifOpaque.Length}B, transparent={gifTransp.Length}B)");

L.SetLanguage("pt-BR");
bool ptExp = L.T("tab.export.title") == "EXPORTAÇÃO PARA COMUNIDADE";
L.SetLanguage("en");
bool enExp = L.T("tab.export.title") == "COMMUNITY EXPORT";
L.SetLanguage("ja");
bool jaExp = L.T("tab.export.title") == "コミュニティ書き出し";
L.SetLanguage("pt-BR");
Assert(ptExp && enExp && jaExp, "Community Export tab (Tab 6) localized cleanly across pt-BR, en, and ja");

// 29. Pose Polish (Studio Furniture, PoseUndoHistory Ctrl+Z/Y & L<->R Mirror) + Looks Wardrobe Service
var furnCfg = new StudioFurnitureSettings { AutoShowForStance = true, PreferredChairKind = StudioFurnitureKind.ClassicBench, PreferredBedKind = StudioFurnitureKind.EorzeanBed };
Assert(furnCfg.ResolveEffectiveKind(true, IdleStance.SitChair, weaponsSheathed: true, hasWeapon: true) == StudioFurnitureKind.ClassicBench &&
       furnCfg.ResolveEffectiveKind(true, IdleStance.LieDown, weaponsSheathed: true, hasWeapon: false) == StudioFurnitureKind.EorzeanBed &&
       furnCfg.ResolveEffectiveKind(true, IdleStance.Standing, weaponsSheathed: true, hasWeapon: false) == StudioFurnitureKind.None &&
       furnCfg.ResolveEffectiveKind(true, IdleStance.SitChair, weaponsSheathed: false, hasWeapon: true) == StudioFurnitureKind.None,
    "StudioFurnitureSettings resolves automatic Seat/Bed props per stance and hides when standing or weapon drawn");

var hist = new PoseUndoHistory(maxDepth: 20);
var poseA = new Dictionary<string, System.Numerics.Vector3> { ["j_ude_a_l"] = new(15f, 25f, -10f) };
var poseB = new Dictionary<string, System.Numerics.Vector3> { ["j_ude_a_l"] = new(40f, 10f, 5f), ["j_kao"] = new(5f, 20f, -8f) };
hist.RecordBeforeChange(poseA);
var undone = hist.Undo(poseB);
var redone = hist.Redo(undone!);
Assert(undone is not null && MathF.Abs(undone["j_ude_a_l"].X - 15f) < 0.01f && !undone.ContainsKey("j_kao") &&
       redone is not null && MathF.Abs(redone["j_ude_a_l"].X - 40f) < 0.01f && redone.ContainsKey("j_kao"),
    "PoseUndoHistory supports clean multi-step Undo (Ctrl+Z) and Redo (Ctrl+Y)");

var mirroredFull = PoseUndoHistory.MirrorEntirePose(poseB);
Assert(mirroredFull.TryGetValue("j_ude_a_r", out var mirArm) &&
       MathF.Abs(mirArm.X - 40f) < 0.01f && MathF.Abs(mirArm.Y - (-10f)) < 0.01f && MathF.Abs(mirArm.Z - (-5f)) < 0.01f &&
       mirroredFull.TryGetValue("j_kao", out var mirHead) && MathF.Abs(mirHead.Y - (-20f)) < 0.01f,
    "PoseUndoHistory.MirrorEntirePose mirrors L<->R limbs and centerline yaw/roll cleanly");

string tmpWardDir = Path.Combine(Path.GetTempPath(), $"XivWardrobe_{Guid.NewGuid():N}");
try
{
    var sampleLook = new WardrobeLookPreset
    {
        Name = "Gala Miqo'te",
        RaceSummary = CommunityExportBuilder.FormatRaceClan(cardState.Clan, cardState.Gender),
        Character = WardrobeCharacterDto.FromState(cardState),
        Equipment = WardrobeEquipmentDto.FromState(cardState),
        Pose = new WardrobePoseDto
        {
            UseInGameIdle = true,
            IdleStance = IdleStance.SitChair,
            CposeIndex = 2,
            ManualBoneEulerDeg = new Dictionary<string, float[]> { ["j_kao"] = [5f, -12f, 0f] }
        }
    };
    sampleLook.Pose.Furniture.CopyFrom(furnCfg);
    var (jsonPath, thumbPath) = WardrobeService.SaveLook(sampleLook, [0x89, 0x50, 0x4E, 0x47], tmpWardDir);
    var listedLooks = WardrobeService.ListLooks(tmpWardDir);
    var loadedLook = WardrobeService.LoadLook(jsonPath);
    var dupLook = WardrobeService.DuplicateLook(jsonPath, "Gala Copy", tmpWardDir);
    var restoredState = new CharacterState();
    loadedLook!.Character.ApplyToState(restoredState, palettes);
    loadedLook.Equipment.ApplyToState(restoredState, equipment);

    Assert(listedLooks.Count == 1 && File.Exists(thumbPath) &&
           dupLook is not null && WardrobeService.ListLooks(tmpWardDir).Count == 2 &&
           restoredState.Clan == cardState.Clan && restoredState.EnableOddEyes && restoredState.VisorOpen &&
           restoredState.Equipment[EquipmentSlot.Body].Item?.ItemId == cardState.Equipment[EquipmentSlot.Body].Item?.ItemId &&
           restoredState.Equipment[EquipmentSlot.Body].Dye1Id == 1 &&
           loadedLook.Pose.IdleStance == IdleStance.SitChair &&
           loadedLook.Pose.Furniture.PreferredChairKind == StudioFurnitureKind.ClassicBench &&
           WardrobeService.DeleteLook(dupLook.JsonPath) && WardrobeService.ListLooks(tmpWardDir).Count == 1,
        "WardrobeService saves/lists/loads/duplicates/deletes complete Looks (Character + Glamour + Pose/Furniture + Thumbnail) cleanly");
}
finally
{
    if (Directory.Exists(tmpWardDir)) Directory.Delete(tmpWardDir, recursive: true);
}

L.SetLanguage("en");
bool enWard = L.T("cam.wardrobe") == "Wardrobe" && L.T("anim.pose.undo") == "↶ Undo";
L.SetLanguage("ja");
bool jaWard = L.T("cam.wardrobe") == "ワードローブ" && L.T("anim.pose.undo") == "↶ 元に戻す";
L.SetLanguage("pt-BR");
Assert(enWard && jaWard, "Pose Polish & Wardrobe UI strings localized cleanly across pt-BR, en, and ja");

Console.WriteLine($"\nALL {passed} CHECKS PASSED!");
