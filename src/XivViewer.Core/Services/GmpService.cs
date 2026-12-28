using Lumina.Data;

namespace XivViewer.Core.Services;

/// <summary>
/// Represents a 5-byte entry from FFXIV's chara/xls/equipmentparameter/gimmickparameter.gmp (/visor metadata).
/// </summary>
public readonly record struct GmpEntry(
    bool Enabled,
    bool Animated,
    ushort RotationA,
    ushort RotationB,
    ushort RotationC,
    byte UnknownA,
    byte UnknownB)
{
    public static readonly GmpEntry Disabled = new(false, false, 0, 0, 0, 0, 0);

    public bool HasMechanicalRotation => RotationA != 0 || RotationB != 0 || RotationC != 0;

    public string SummaryLabel => !Enabled
        ? "Sem visor"
        : HasMechanicalRotation
            ? $"Mecânico ({RotationA}°{(RotationB > 0 ? $" / {RotationB}°" : "")}{(RotationC > 0 ? $" / {RotationC}°" : "")})"
            : "Efeito / Brilho";
}

/// <summary>
/// Read-only reader for FFXIV's gimmickparameter.gmp (/visor hinge rotations &amp; toggles)
/// and extra_met.est (maps Head equipment model IDs + race codes to extra helmet skeletons skl_cYYYYmXXXX.sklb).
/// </summary>
public sealed class GmpService
{
    private readonly GameDataService _data;
    private readonly byte[] _gmpData;
    private readonly ulong _blockMask;
    private readonly Dictionary<(ushort SetId, ushort RaceCode), ushort> _headEst = new();
    private readonly Dictionary<ushort, ushort> _headEstAnyRace = new();

    public GmpService(GameDataService data)
    {
        _data = data;
        var rawGmp = data.GetFile<FileResource>("chara/xls/equipmentparameter/gimmickparameter.gmp");
        _gmpData = rawGmp?.Data ?? [];
        _blockMask = _gmpData.Length >= 8 ? BitConverter.ToUInt64(_gmpData, 0) : 0UL;

        var rawEst = data.GetFile<FileResource>("chara/xls/charadb/extra_met.est");
        if (rawEst is not null && rawEst.Data.Length >= 4)
            ParseEst(rawEst.Data);
    }

    private void ParseEst(byte[] bytes)
    {
        uint count = BitConverter.ToUInt32(bytes, 0);
        if (count == 0 || 4L + count * 6L > bytes.Length)
            return;

        int skelOffset = (int)(4 + count * 4);
        for (int i = 0; i < count; i++)
        {
            ushort setId = BitConverter.ToUInt16(bytes, 4 + i * 4);
            ushort race = BitConverter.ToUInt16(bytes, 6 + i * 4);
            ushort skelId = BitConverter.ToUInt16(bytes, skelOffset + i * 2);
            if (skelId == 0)
                continue;

            _headEst[(setId, race)] = skelId;
            _headEstAnyRace.TryAdd(setId, skelId);
        }
    }

    /// <summary>
    /// Reads the GMP visor parameters for a Head equipment model ID (160 entries/block * 8 bytes/entry).
    /// </summary>
    public GmpEntry GetVisorEntry(int modelId)
    {
        if (modelId <= 0)
            return GmpEntry.Disabled;

        if (_data.TryGetGmpOverride((ushort)modelId, out var modGmp))
            return modGmp;

        if (_gmpData.Length < 8)
            return GmpEntry.Disabled;

        int blockIdx = modelId / 160;
        int entryIdx = modelId % 160;
        if (blockIdx >= 64 || ((_blockMask >> blockIdx) & 1UL) == 0)
            return GmpEntry.Disabled;

        int blocksBefore = 0;
        for (int b = 0; b < blockIdx; b++)
        {
            if (((_blockMask >> b) & 1UL) != 0)
                blocksBefore++;
        }

        int off = (blocksBefore * 160 + entryIdx) * 8;
        if (off + 5 > _gmpData.Length)
            return GmpEntry.Disabled;

        byte v1 = _gmpData[off];
        byte v2 = _gmpData[off + 1];
        byte v3 = _gmpData[off + 2];
        byte v4 = _gmpData[off + 3];
        byte v5 = _gmpData[off + 4];

        bool enabled = (v1 & 1) == 1;
        bool animated = (v1 & 2) == 2;
        ushort rotA = (ushort)((v1 >> 2) | ((v2 & 0x0F) << 6));
        ushort rotB = (ushort)((v2 >> 4) | ((v3 & 0x3F) << 4));
        ushort rotC = (ushort)((v3 >> 6) | (v4 << 2));
        byte unkA = (byte)(v5 & 0x0F);
        byte unkB = (byte)(v5 >> 4);

        return new GmpEntry(enabled, animated, rotA, rotB, rotC, unkA, unkB);
    }

    public bool HasVisor(int modelId) => GetVisorEntry(modelId).Enabled;

    /// <summary>
    /// Resolves the SqPack path to the extra helmet skeleton (skl_cYYYYmXXXX.sklb) via extra_met.est.
    /// Provides exact hinge pivot bones (j_ex_met_va/vb/vc, j_ex_met_a/b/c) for /visor and hat physics.
    /// </summary>
    public string? ResolveHeadExtraSkeletonPath(GameDataService data, int headModelId, int targetRaceCode)
    {
        if (headModelId <= 0)
            return null;

        ushort setId = (ushort)headModelId;
        foreach (int rc in PathResolver.GetEquipmentRaceFallbacks(targetRaceCode))
        {
            if (data.TryGetEstOverride(rc, setId, Models.EquipmentSlot.Head, out ushort modSkelId))
            {
                if (modSkelId == 0)
                    return null;
                string modPath = $"chara/human/c{rc:D4}/skeleton/met/m{modSkelId:D4}/skl_c{rc:D4}m{modSkelId:D4}.sklb";
                if (data.FileExists(modPath))
                    return modPath;
            }

            if (_headEst.TryGetValue((setId, (ushort)rc), out ushort skelId))
            {
                string path = $"chara/human/c{rc:D4}/skeleton/met/m{skelId:D4}/skl_c{rc:D4}m{skelId:D4}.sklb";
                if (data.FileExists(path))
                    return path;
            }
        }

        if (_headEstAnyRace.TryGetValue(setId, out ushort fallbackSkelId))
        {
            foreach (int rc in PathResolver.GetEquipmentRaceFallbacks(targetRaceCode))
            {
                string path = $"chara/human/c{rc:D4}/skeleton/met/m{fallbackSkelId:D4}/skl_c{rc:D4}m{fallbackSkelId:D4}.sklb";
                if (data.FileExists(path))
                    return path;
            }
        }

        return null;
    }
}
