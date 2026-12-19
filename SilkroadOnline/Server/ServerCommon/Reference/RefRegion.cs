using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

/// <summary>A _RefClimate row (RefClimateData, the CRefClimate record columns; slot 1).</summary>
public sealed class RefClimate
{
    /// <summary>ID: the key.</summary>
    public int ID { get; internal set; }
    /// <summary>InitialWeather.</summary>
    public byte InitialWeather { get; internal set; }
    /// <summary>InitialAmount.</summary>
    public byte InitialAmount { get; internal set; }
    /// <summary>ChangeWeather.</summary>
    public byte ChangeWeather { get; internal set; }
    /// <summary>Division.</summary>
    public byte Division { get; internal set; }
    /// <summary>Duration.</summary>
    public int Duration { get; internal set; }
    /// <summary>DurationVariance.</summary>
    public int DurationVariance { get; internal set; }
    /// <summary>Snowfall.</summary>
    public byte Snowfall { get; internal set; }
    /// <summary>SnowfallVariance.</summary>
    public byte SnowfallVariance { get; internal set; }
    /// <summary>ProbSnow.</summary>
    public byte ProbSnow { get; internal set; }
    /// <summary>Rainfall.</summary>
    public byte Rainfall { get; internal set; }
    /// <summary>RainfallVariance.</summary>
    public byte RainfallVariance { get; internal set; }
    /// <summary>ProbRain.</summary>
    public byte ProbRain { get; internal set; }

    /// <summary>RefRec_Read(CRefClimate) (RefData_CopyRowHeader_497760): the columns; the ID.</summary>
    internal int Read(ref RefRowReader row)
    {
        ID = row.ReadInt32();
        InitialWeather = row.ReadByte();
        InitialAmount = row.ReadByte();
        ChangeWeather = row.ReadByte();
        Division = row.ReadByte();
        Duration = row.ReadInt32();
        DurationVariance = row.ReadInt32();
        Snowfall = row.ReadByte();
        SnowfallVariance = row.ReadByte();
        ProbSnow = row.ReadByte();
        Rainfall = row.ReadByte();
        RainfallVariance = row.ReadByte();
        ProbRain = row.ReadByte();
        return ID;
    }
}

/// <summary>A _RefRegionBindAssocServer row (RefRegionBindAssocServerData; slot 2).</summary>
public sealed class RefRegionBindAssocServer
{
    /// <summary>AreaName.</summary>
    public string AreaName { get; internal set; } = string.Empty;
    /// <summary>AssocServer (rows without one are not kept).</summary>
    public int AssocServer { get; internal set; }
}

/// <summary>
/// A _RefRegion row (RefRegionRow, 176 bytes, RefData_RecCtor_RefRegion 0x4dd630; slot 3), read
/// by RefData_ReadRegionLinkRow (0x48eb80) and linked by CRefInstanceGenerator::LinkRegions
/// (0x4a9930).
/// </summary>
public sealed class RefRegion
{
    private readonly RefRegion?[] _linkedRegions = new RefRegion?[10];
    private readonly List<RefObjCommon> _structs = [];

    /// <summary>wRegionID (+0).</summary>
    public ushort RegionID { get; internal set; }
    /// <summary>IsBattleField (+2).</summary>
    public byte IsBattleField { get; internal set; }
    /// <summary>pClimate (+4): null without Climate (or an unknown one).</summary>
    public RefClimate? Climate { get; internal set; }
    /// <summary>MaxCapacity (+8).</summary>
    public uint MaxCapacity { get; internal set; }
    /// <summary>AssocObjID (+C).</summary>
    public uint AssocObjID { get; internal set; }
    /// <summary>AssocServer (+10): from _RefRegionBindAssocServer by ContinentName.</summary>
    public int AssocServer { get; internal set; }
    /// <summary>AssocFile256 (+14).</summary>
    public string AssocFile256 { get; internal set; } = string.Empty;
    /// <summary>AreaName (+30).</summary>
    public string AreaName { get; internal set; } = string.Empty;
    /// <summary>ContinentName (+4C).</summary>
    public string ContinentName { get; internal set; } = string.Empty;
    /// <summary>apLinkedRegion (+68): LinkedRegion_1..10, null for 0 or an unknown region.</summary>
    public IReadOnlyList<RefRegion?> LinkedRegions => _linkedRegions;
    /// <summary>vecStruct (+90): the structures of the region (RefObj_AddUniqueLinkedID).</summary>
    public IReadOnlyList<RefObjCommon> Structs => _structs;
    // vecEventZone (+A0) is filled by the game server's CMap::Initialize only.

    /// <summary>
    /// RefData_ReadRegionLinkRow (0x48eb80): the region ID; 0 for a region whose ContinentName has
    /// no AssocServer.
    /// </summary>
    internal int Read(ref RefRowReader row, ReferenceData data)
    {
        RegionID = row.ReadUInt16();
        row.ReadByte(); // X
        row.ReadByte(); // Z
        ContinentName = row.ReadString();
        AreaName = row.ReadString();
        IsBattleField = row.ReadByte();
        uint dwClimate = row.ReadUInt32();
        MaxCapacity = row.ReadUInt32();
        AssocObjID = row.ReadUInt32();
        AssocServer = row.ReadInt32();
        AssocFile256 = row.ReadString();
        AssocServer = data.FindAssocServerByAreaName(ContinentName);
        if (AssocServer == 0)
            return 0;
        Climate = dwClimate != 0 ? data.FindClimate((int)dwClimate) : null;
        return RegionID;
    }

    /// <summary>RefData_ReadRegionIdArray10 (0x48ed10): the ten linked regions; 0 for a region without ID.</summary>
    internal int ReadLinkedRegions(ref RefRowReader row, ReferenceData data)
    {
        if (RegionID == 0)
            return 0;
        for (int i = 0; i < 10; ++i)
        {
            uint dwID = row.ReadUInt32();
            // An unknown region goes to a log call that does nothing; the link is null.
            _linkedRegions[i] = dwID != 0 ? data.FindRegion(dwID) : null;
        }
        return 1;
    }

    /// <summary>RefObj_AddUniqueLinkedID: a structure that is already there asserts and is not added again.</summary>
    internal void AddUniqueStruct(RefObjCommon obj)
    {
        if (_structs.Contains(obj))
        {
            ServerCommonDiagnostics.AssertFail("RefObj_AddUniqueLinkedID duplicate " + obj.ID);
            return;
        }
        _structs.Add(obj);
    }

    /// <inheritdoc/>
    public override string ToString() => $"{RegionID} {AreaName}";
}
