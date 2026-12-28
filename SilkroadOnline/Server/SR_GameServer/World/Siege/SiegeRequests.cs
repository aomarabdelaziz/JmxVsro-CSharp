using JmxVsro.BSLib.DB;

namespace JmxVsro.GameServer.World.Siege;

/// <summary>
/// SiegeFortressObject (GObjSiegeObject.cpp, pooled block of 500): the values of a siege object to
/// add (QUERY_SIEGE_OBJECT_ADD); the record is made when the procedure gives the new ID.
/// </summary>
public sealed class SiegeObjectRequest
{
    /// <summary>dwFortressID.</summary>
    public uint FortressID { get; init; }
    /// <summary>dwOwnerGuildID.</summary>
    public uint OwnerGuildID { get; init; }
    /// <summary>dwRefObjID.</summary>
    public uint RefObjID { get; init; }
    /// <summary>nHP.</summary>
    public int HP { get; init; }
    /// <summary>wRegion.</summary>
    public ushort Region { get; init; }
    /// <summary>fPosX.</summary>
    public float PosX { get; init; }
    /// <summary>fPosY.</summary>
    public float PosY { get; init; }
    /// <summary>fPosZ.</summary>
    public float PosZ { get; init; }
    /// <summary>fDirection.</summary>
    public float Direction { get; init; }
    /// <summary>byOwnerLevel.</summary>
    public byte OwnerLevel { get; init; }
}

/// <summary>
/// SiegeFortressStruct (GObjSiegeStruct.cpp, pooled block of 500): the values of a siege structure
/// to build or upgrade (QUERY_SIEGE_STRUCT_ADD / QUERY_SIEGE_STRUCT_UPGRADE).
/// </summary>
public sealed class SiegeStructRequest
{
    /// <summary>dwFortressID.</summary>
    public uint FortressID { get; init; }
    /// <summary>dwOwnerGuildID.</summary>
    public uint OwnerGuildID { get; init; }
    /// <summary>dwRefEventStructID: the spot.</summary>
    public uint RefEventStructID { get; init; }
    /// <summary>dwRefObjID.</summary>
    public uint RefObjID { get; init; }
    /// <summary>nHP.</summary>
    public int HP { get; init; }
    /// <summary>wState.</summary>
    public ushort State { get; init; }
    /// <summary>MakeDate (GM_GetLocalTimestamp of the request).</summary>
    public DBTimestamp MakeDate { get; init; }
}
