namespace OpenVSRO.ServerCommon.Reference;

/// <summary>A _RefGame_World row (RefGameWorld, 80 bytes, the CRefGameWorld record columns; slot 0x3D).</summary>
public sealed class RefGameWorld
{
    /// <summary>ID (+0): the key.</summary>
    public int ID { get; internal set; }
    /// <summary>WorldCodeName128 (+4): the key of the code name index.</summary>
    public string WorldCodeName128 { get; internal set; } = string.Empty;
    /// <summary>Type (+20).</summary>
    public byte Type { get; internal set; }
    /// <summary>WorldMaxCount (+22).</summary>
    public short WorldMaxCount { get; internal set; }
    /// <summary>WorldMaxUserCount (+24).</summary>
    public short WorldMaxUserCount { get; internal set; }
    /// <summary>WorldEntryType (+26).</summary>
    public byte WorldEntryType { get; internal set; }
    /// <summary>WorldEntranceType (+27).</summary>
    public byte WorldEntranceType { get; internal set; }
    /// <summary>WorldLeaveType (+28).</summary>
    public byte WorldLeaveType { get; internal set; }
    /// <summary>WorldDurationTime (+2C).</summary>
    public int WorldDurationTime { get; internal set; }
    /// <summary>WorldEmptyRemainTime (+30).</summary>
    public int WorldEmptyRemainTime { get; internal set; }
    /// <summary>ConfigGroupCodeName128 (+34): the group of its _RefGame_World_Config rows.</summary>
    public string ConfigGroupCodeName128 { get; internal set; } = string.Empty;

    /// <summary>RefGameWorld_CopyRow (0x4976d0): the columns; the ID.</summary>
    internal int Read(ref RefRowReader row)
    {
        ID = row.ReadInt32();
        WorldCodeName128 = row.ReadString();
        Type = row.ReadByte();
        WorldMaxCount = row.ReadInt16();
        WorldMaxUserCount = row.ReadInt16();
        WorldEntryType = row.ReadByte();
        WorldEntranceType = row.ReadByte();
        WorldLeaveType = row.ReadByte();
        WorldDurationTime = row.ReadInt32();
        WorldEmptyRemainTime = row.ReadInt32();
        ConfigGroupCodeName128 = row.ReadString();
        return ID;
    }

    /// <inheritdoc/>
    public override string ToString() => $"{ID} {WorldCodeName128}";
}

/// <summary>A _RefInstance_World_Region row (RefInstanceWorldRegionData; slot 0x3E).</summary>
public sealed class RefInstanceWorldRegion
{
    /// <summary>WorldID (rows without one are not kept).</summary>
    public int WorldID { get; internal set; }
    /// <summary>RegionID.</summary>
    public short RegionID { get; internal set; }
}

/// <summary>A _RefInstance_World_Start_Pos row (RefInstanceWorldStartPosData; slot 0x3F).</summary>
public sealed class RefInstanceWorldStartPos
{
    /// <summary>WorldID.</summary>
    public int WorldID { get; internal set; }
    /// <summary>RegionID.</summary>
    public short RegionID { get; internal set; }
    /// <summary>PosX.</summary>
    public int PosX { get; internal set; }
    /// <summary>PosY.</summary>
    public int PosY { get; internal set; }
    /// <summary>PosZ.</summary>
    public int PosZ { get; internal set; }
    /// <summary>Param.</summary>
    public int Param { get; internal set; }
}

/// <summary>A _RefGame_World_Config row (RefGameWorldConfig, 116 bytes; slot 0x5E), by GroupCodeName128.</summary>
public sealed class RefGameWorldConfig
{
    /// <summary>ID (+0).</summary>
    public int ID { get; internal set; }
    /// <summary>GroupCodeName128 (+4): the key.</summary>
    public string GroupCodeName128 { get; internal set; } = string.Empty;
    /// <summary>ValueCodeName128 (+20).</summary>
    public string ValueCodeName128 { get; internal set; } = string.Empty;
    /// <summary>Value (+3C).</summary>
    public string Value { get; internal set; } = string.Empty;
    /// <summary>Type (+58).</summary>
    public string Type { get; internal set; } = string.Empty;

    /// <summary>CRefRow::Read (0x498930): the ID, 0 out of service.</summary>
    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.ReadInt32();
        GroupCodeName128 = row.ReadString();
        ValueCodeName128 = row.ReadString();
        Value = row.ReadString();
        Type = row.ReadString();
        return ID;
    }
}

/// <summary>
/// A _RefShardContentConfig row (RefShardContentConfig, 116 bytes, RefKeyValue4Str::Read
/// 0x49a680; slot 0x5A), by CodeName128 (one row per code name).
/// </summary>
public sealed class RefShardContentConfig
{
    /// <summary>ID (+0).</summary>
    public int ID { get; internal set; }
    /// <summary>CodeName128 (+4): the key.</summary>
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>CodeDesc128 (+20).</summary>
    public string CodeDesc128 { get; internal set; } = string.Empty;
    /// <summary>Value (+3C).</summary>
    public string Value { get; internal set; } = string.Empty;
    /// <summary>Type (+58).</summary>
    public string Type { get; internal set; } = string.Empty;

    /// <summary>RefKeyValue4Str::Read (0x49a680): Service, ID (0 asserts), four strings; the ID, 0 out of service.</summary>
    internal int Read(ref RefRowReader row)
    {
        if (!row.Service())
            return 0;
        ID = row.Id();
        CodeName128 = row.ReadString();
        CodeDesc128 = row.ReadString();
        Value = row.ReadString();
        Type = row.ReadString();
        return ID;
    }
}

/// <summary>A _RefSiegeFortress row (RefSiegeFortress, 188 bytes; slot 0x48).</summary>
public sealed class RefSiegeFortress
{
    /// <summary>Service (+0): rows out of service are not kept.</summary>
    public byte Service { get; internal set; }
    /// <summary>FortressID (+4).</summary>
    public int FortressID { get; internal set; }
    /// <summary>CodeName128 (+8).</summary>
    public string CodeName128 { get; internal set; } = string.Empty;
    /// <summary>Name (+24).</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>NameID128 (+40).</summary>
    public string NameID128 { get; internal set; } = string.Empty;
    /// <summary>LinkedTeleportCodeName (+5C).</summary>
    public string LinkedTeleportCodeName { get; internal set; } = string.Empty;
    /// <summary>Scale (+78).</summary>
    public byte Scale { get; internal set; }
    /// <summary>MaxAdmission (+7A).</summary>
    public short MaxAdmission { get; internal set; }
    /// <summary>MaxGuard (+7C).</summary>
    public byte MaxGuard { get; internal set; }
    /// <summary>MaxBarricade (+7D).</summary>
    public byte MaxBarricade { get; internal set; }
    /// <summary>TaxTargets (+7E).</summary>
    public short TaxTargets { get; internal set; }
    /// <summary>RequestFee (+80).</summary>
    public int RequestFee { get; internal set; }
    /// <summary>CrestPath128 (+84).</summary>
    public string CrestPath128 { get; internal set; } = string.Empty;
    /// <summary>RequestNPCName128 (+A0).</summary>
    public string RequestNPCName128 { get; internal set; } = string.Empty;

    /// <summary>RefRec_Read(CRefSiegeFortress) (0x497ea0): the columns; Service.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        FortressID = row.ReadInt32();
        CodeName128 = row.ReadString();
        Name = row.ReadString();
        NameID128 = row.ReadString();
        LinkedTeleportCodeName = row.ReadString();
        Scale = row.ReadByte();
        MaxAdmission = row.ReadInt16();
        MaxGuard = row.ReadByte();
        MaxBarricade = row.ReadByte();
        TaxTargets = row.ReadInt16();
        RequestFee = row.ReadInt32();
        CrestPath128 = row.ReadString();
        RequestNPCName128 = row.ReadString();
        return Service;
    }
}
