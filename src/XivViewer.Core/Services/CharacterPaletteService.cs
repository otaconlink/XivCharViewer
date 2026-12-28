using System.Numerics;
using Lumina.Data;
using XivViewer.Core.Models;

namespace XivViewer.Core.Services;

public readonly record struct RacialScalingParams(
    float MinHeight,
    float MaxHeight,
    float MinTailOrMuscle,
    float MaxTailOrMuscle,
    Vector3 BustMin,
    Vector3 BustMax);

/// <summary>
/// Reads official FFXIV character creation color palettes and racial body scaling curves
/// from chara/xls/charamake/human.cmp (Read-Only).
/// </summary>
public sealed class CharacterPaletteService
{
    public const int PaletteColorCount = 192;
    public const int CompactPaletteColorCount = 96;
    public const int PaletteColumns = 8;

    private const int BlockStrideBytes = 256 * 4; // 1024 bytes per block
    private const int EyeColorBlock = 0;
    private const int HairHighlightBlock = 1;
    private const int LipDarkBlock = 2;
    private const int TattooColorBlock = 3;
    private const int LipLightBlock = 4;
    private const int FacePaintDarkBlock = 5;
    private const int FacePaintLightBlock = 6;
    private const int ScalingTableOffset = (18 + 32 * 5) * BlockStrideBytes; // 182,272 bytes

    private readonly byte[] _cmpData;

    public CharacterPaletteService(GameDataService data)
    {
        var raw = data.GetFile<FileResource>("chara/xls/charamake/human.cmp");
        _cmpData = raw?.Data ?? [];
    }

    public RgbaColor[] GetEyePalette() => ReadBlock(EyeColorBlock, PaletteColorCount);

    public RgbaColor[] GetHairHighlightPalette() => ReadBlock(HairHighlightBlock, PaletteColorCount);

    public RgbaColor[] GetTattooPalette() => ReadBlock(TattooColorBlock, PaletteColorCount);

    public RgbaColor[] GetLipPalette(bool dark) => ReadBlock(dark ? LipDarkBlock : LipLightBlock, CompactPaletteColorCount);

    public RgbaColor[] GetFacePaintPalette(bool dark) => ReadBlock(dark ? FacePaintDarkBlock : FacePaintLightBlock, CompactPaletteColorCount);

    public RgbaColor[] GetSkinPalette(XivClan clan, XivGender gender)
    {
        int baseBlock = GetTribeGenderBaseBlock(clan, gender);
        return ReadBlock(baseBlock + 3, PaletteColorCount);
    }

    public RgbaColor[] GetHairPalette(XivClan clan, XivGender gender)
    {
        int baseBlock = GetTribeGenderBaseBlock(clan, gender);
        return ReadBlock(baseBlock + 4, PaletteColorCount);
    }

    /// <summary>
    /// Reads official per-clan min/max height, tail/ear scale, and female bust scale vectors from human.cmp.
    /// </summary>
    public RacialScalingParams GetRacialScaling(XivClan clan, XivGender gender)
    {
        int clanIdx = Math.Clamp((int)clan - 1, 0, 15);
        int off = ScalingTableOffset + clanIdx * 56; // 14 floats per clan
        if (off + 56 > _cmpData.Length)
        {
            return new RacialScalingParams(0.95f, 1.05f, 0.70f, 1.30f, new(0.92f, 0.80f, 0.82f), new(1.08f, 1.20f, 1.18f));
        }

        float f(int i) => BitConverter.ToSingle(_cmpData, off + i * 4);
        bool isFemale = gender == XivGender.Female;
        float minH = isFemale ? f(4) : f(0);
        float maxH = isFemale ? f(5) : f(1);
        float minT = isFemale ? f(6) : f(2);
        float maxT = isFemale ? f(7) : f(3);
        var bustMin = new Vector3(f(8), f(9), f(10));
        var bustMax = new Vector3(f(11), f(12), f(13));

        // Guard against unusual values on races without tails/busts
        if (minH <= 0.1f || maxH <= 0.1f) { minH = 0.96f; maxH = 1.04f; }
        if (bustMin.X <= 0.1f || bustMax.X <= 0.1f) { bustMin = new(0.92f, 0.80f, 0.82f); bustMax = new(1.08f, 1.20f, 1.18f); }

        return new RacialScalingParams(minH, maxH, minT, maxT, bustMin, bustMax);
    }

    /// <summary>
    /// Computes normalized uniform character scale relative to the default 50% height (so 50 = 1.0x).
    /// </summary>
    public float ComputeHeightScale(XivClan clan, XivGender gender, int heightSlider0To100)
    {
        var p = GetRacialScaling(clan, gender);
        float t = Math.Clamp(heightSlider0To100 / 100f, 0f, 1f);
        float mid = (p.MinHeight + p.MaxHeight) * 0.5f;
        float target = p.MinHeight + (p.MaxHeight - p.MinHeight) * t;
        return mid > 0.01f ? target / mid : 1f;
    }

    /// <summary>
    /// Computes the official bone scale for j_mune_l / j_mune_r from BustSize (0..100).
    /// </summary>
    public Vector3 ComputeBustScale(XivClan clan, XivGender gender, int bustSlider0To100)
    {
        if (gender != XivGender.Female)
            return Vector3.One;

        var p = GetRacialScaling(clan, gender);
        float t = Math.Clamp(bustSlider0To100 / 100f, 0f, 1f);
        return Vector3.Lerp(p.BustMin, p.BustMax, t);
    }

    /// <summary>
    /// Computes segment-length multiplier for tail (n_sippo_b..e) or Viera ears (j_zer*_b_l/r) from TailOrEarLength (0..100).
    /// Applied to child-segment local positions so only length changes (thickness stays 1.0x with zero emote shear).
    /// </summary>
    public float ComputeTailOrEarScale(XivClan clan, XivGender gender, int lengthSlider0To100)
    {
        float t = Math.Clamp(lengthSlider0To100 / 100f, 0f, 1f);
        if (PathResolver.HasVieraEars(clan))
            return 0.65f + 0.70f * t; // 0.65x .. 1.35x segment length (~80%..120% visual Viera ear length)

        return 0.55f + 0.90f * t; // 0.55x .. 1.45x segment length (~66%..134% visual tail length)
    }

    private static int GetTribeGenderBaseBlock(XivClan clan, XivGender gender)
    {
        int tribeIndex = (int)clan - 1; // 0..15
        int genderIndex = (int)gender;  // 0..1
        return 18 + (tribeIndex * 2 + genderIndex) * 5;
    }

    private RgbaColor[] ReadBlock(int blockIndex, int count)
    {
        var colors = new RgbaColor[count];
        int byteOffset = blockIndex * BlockStrideBytes;

        if (byteOffset < 0 || byteOffset + count * 4 > _cmpData.Length)
            return colors;

        for (int i = 0; i < count; i++)
        {
            int o = byteOffset + i * 4;
            colors[i] = new RgbaColor(_cmpData[o], _cmpData[o + 1], _cmpData[o + 2], 255);
        }

        return colors;
    }
}
