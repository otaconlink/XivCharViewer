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
int helmFaceTris = helmParts.First(p => p.PartSlot == "Face").Meshes.Sum(m => m.Indices.Length / 3);
Assert(helmParts.All(p => p.PartSlot != "Hair") && helmFaceTris == bareFaceTris - 34,
    $"Closed helmet e0003 hides Hair & Miqo'te Face ear flaps atr_top ({bareFaceTris} -> {helmFaceTris} tris)");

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

Console.WriteLine($"\nALL {passed} CHECKS PASSED!");
