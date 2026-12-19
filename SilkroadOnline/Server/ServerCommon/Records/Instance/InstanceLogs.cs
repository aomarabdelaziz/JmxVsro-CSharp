using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

// The log records (_LOGEVENTCHAR, _LOGEVENTITEM, _LOGEVENTSIEGEFORTRESS, _LOGSERVEREVENT,
// _LogSchedule): flags 0x4, every column in group 2, no key, no statement but SELECT; the shard
// manager only reads them. The columns are plain member writes, InitData is the default (the
// dirty bits cleared). The property names are the column names (strDesc, dwData, ...).

/// <summary>
/// _LOGEVENTCHAR (CInstanceLogChar: ctor 0x531c80, dtor 0x531d00, slots 2 / 3 0x525c10 / 0x525c30,
/// table description 0x64ad10).
/// </summary>
public sealed class InstanceLogChar : DBRecord
{
    /// <summary>The table description (every column group 2).</summary>
    public static readonly DBRecordDescription Table = new("_LOGEVENTCHAR", DBTableFlags.Flag04, () => new InstanceLogChar(),
    [
        DBColumnDef.Time("EventTime", 2),
        DBColumnDef.Int("EventID", 2),
        DBColumnDef.Int("Data1", 2),
        DBColumnDef.Int("Data2", 2),
        DBColumnDef.String("EventPos", 2),
        DBColumnDef.String("strDesc", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceLogChar()
        : base(Table)
    {
    }

    /// <summary>EventTime.</summary>
    public DBTimestamp EventTime { get => GetTimestamp(0); set => StoreTime(0, value); }
    /// <summary>EventID.</summary>
    public int EventID { get => GetInt32(1); set => StoreInteger(1, value); }
    /// <summary>Data1.</summary>
    public int Data1 { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>Data2.</summary>
    public int Data2 { get => GetInt32(3); set => StoreInteger(3, value); }
    /// <summary>EventPos.</summary>
    public string EventPos { get => GetString(4); set => StoreText(4, value); }
    /// <summary>strDesc.</summary>
    public string strDesc { get => GetString(5); set => StoreText(5, value); }
}

/// <summary>
/// _LOGEVENTITEM (CInstanceLogItem: ctor 0x531da0, dtor 0x531e20, slots 2 / 3 0x525c40 / 0x525c60,
/// table description 0x64b540).
/// </summary>
public sealed class InstanceLogItem : DBRecord
{
    /// <summary>The table description (every column group 2).</summary>
    public static readonly DBRecordDescription Table = new("_LOGEVENTITEM", DBTableFlags.Flag04, () => new InstanceLogItem(),
    [
        DBColumnDef.Time("EventTime", 2),
        DBColumnDef.Int("ItemRefID", 2),
        DBColumnDef.Int("dwData", 2),
        DBColumnDef.Byte("TargetStorage", 2),
        DBColumnDef.Byte("Operation", 2),
        DBColumnDef.Byte("Slot_From", 2),
        DBColumnDef.Byte("Slot_To", 2),
        DBColumnDef.String("EventPos", 2),
        DBColumnDef.String("strDesc", 2),
        DBColumnDef.Int64("Serial64", 2),
        DBColumnDef.Int64("Gold", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceLogItem()
        : base(Table)
    {
    }

    /// <summary>EventTime.</summary>
    public DBTimestamp EventTime { get => GetTimestamp(0); set => StoreTime(0, value); }
    /// <summary>ItemRefID.</summary>
    public int ItemRefID { get => GetInt32(1); set => StoreInteger(1, value); }
    /// <summary>dwData.</summary>
    public int dwData { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>TargetStorage.</summary>
    public byte TargetStorage { get => GetByte(3); set => StoreInteger(3, value); }
    /// <summary>Operation.</summary>
    public byte Operation { get => GetByte(4); set => StoreInteger(4, value); }
    /// <summary>Slot_From.</summary>
    public byte Slot_From { get => GetByte(5); set => StoreInteger(5, value); }
    /// <summary>Slot_To.</summary>
    public byte Slot_To { get => GetByte(6); set => StoreInteger(6, value); }
    /// <summary>EventPos.</summary>
    public string EventPos { get => GetString(7); set => StoreText(7, value); }
    /// <summary>strDesc.</summary>
    public string strDesc { get => GetString(8); set => StoreText(8, value); }
    /// <summary>Serial64.</summary>
    public long Serial64 { get => GetInt64(9); set => StoreInteger(9, value); }
    /// <summary>Gold.</summary>
    public long Gold { get => GetInt64(10); set => StoreInteger(10, value); }
}

/// <summary>
/// _LOGEVENTSIEGEFORTRESS (CInstanceLogSiegeFortress: ctor 0x531ec0, dtor 0x531f30, slots 2 / 3
/// 0x525c70 / 0x525c90, table description 0x64c240).
/// </summary>
public sealed class InstanceLogSiegeFortress : DBRecord
{
    /// <summary>The table description (every column group 2).</summary>
    public static readonly DBRecordDescription Table = new("_LOGEVENTSIEGEFORTRESS", DBTableFlags.Flag04, () => new InstanceLogSiegeFortress(),
    [
        DBColumnDef.Int("FortressID", 2),
        DBColumnDef.Time("EventTime", 2),
        DBColumnDef.Int("EventID", 2),
        DBColumnDef.Int("CharID", 2),
        DBColumnDef.Int("Data1", 2),
        DBColumnDef.Int("Data2", 2),
        DBColumnDef.String("strDesc", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceLogSiegeFortress()
        : base(Table)
    {
    }

    /// <summary>FortressID.</summary>
    public int FortressID { get => GetInt32(0); set => StoreInteger(0, value); }
    /// <summary>EventTime.</summary>
    public DBTimestamp EventTime { get => GetTimestamp(1); set => StoreTime(1, value); }
    /// <summary>EventID.</summary>
    public int EventID { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>CharID.</summary>
    public int CharID { get => GetInt32(3); set => StoreInteger(3, value); }
    /// <summary>Data1.</summary>
    public int Data1 { get => GetInt32(4); set => StoreInteger(4, value); }
    /// <summary>Data2.</summary>
    public int Data2 { get => GetInt32(5); set => StoreInteger(5, value); }
    /// <summary>strDesc.</summary>
    public string strDesc { get => GetString(6); set => StoreText(6, value); }
}

/// <summary>
/// _LOGSERVEREVENT (CInstanceLogServerEvent: ctor 0x531fb0, dtor 0x532020, slots 2 / 3 0x525ca0 /
/// 0x525cc0, table description 0x64cb60).
/// </summary>
public sealed class InstanceLogServerEvent : DBRecord
{
    /// <summary>The table description (every column group 2).</summary>
    public static readonly DBRecordDescription Table = new("_LOGSERVEREVENT", DBTableFlags.Flag04, () => new InstanceLogServerEvent(),
    [
        DBColumnDef.Int("ID", 2),
        DBColumnDef.Time("EventTime", 2),
        DBColumnDef.Int("ServerEventID", 2),
        DBColumnDef.Int("LogType", 2),
        DBColumnDef.String("strDesc", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceLogServerEvent()
        : base(Table)
    {
    }

    /// <summary>ID.</summary>
    public int ID { get => GetInt32(0); set => StoreInteger(0, value); }
    /// <summary>EventTime.</summary>
    public DBTimestamp EventTime { get => GetTimestamp(1); set => StoreTime(1, value); }
    /// <summary>ServerEventID.</summary>
    public int ServerEventID { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>LogType.</summary>
    public int LogType { get => GetInt32(3); set => StoreInteger(3, value); }
    /// <summary>strDesc.</summary>
    public string strDesc { get => GetString(4); set => StoreText(4, value); }
}

/// <summary>
/// _LogSchedule (CInstanceLogSchedule: ctor 0x5320a0, dtor 0x532120, slots 2 / 3 0x525cd0 / 0x525cf0,
/// table description 0x64d2a0).
/// </summary>
public sealed class InstanceLogSchedule : DBRecord
{
    /// <summary>The table description (every column group 2).</summary>
    public static readonly DBRecordDescription Table = new("_LogSchedule", DBTableFlags.Flag04, () => new InstanceLogSchedule(),
    [
        DBColumnDef.Int("ID", 2),
        DBColumnDef.String("ServerType", 2),
        DBColumnDef.Int("ServerBodyID", 2),
        DBColumnDef.String("ScheduleDefine", 2),
        DBColumnDef.Int("ScheduleIdx", 2),
        DBColumnDef.String("Type", 2),
        DBColumnDef.Time("OccureTime", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceLogSchedule()
        : base(Table)
    {
    }

    /// <summary>ID.</summary>
    public int ID { get => GetInt32(0); set => StoreInteger(0, value); }
    /// <summary>ServerType.</summary>
    public string ServerType { get => GetString(1); set => StoreText(1, value); }
    /// <summary>ServerBodyID.</summary>
    public int ServerBodyID { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>ScheduleDefine.</summary>
    public string ScheduleDefine { get => GetString(3); set => StoreText(3, value); }
    /// <summary>ScheduleIdx.</summary>
    public int ScheduleIdx { get => GetInt32(4); set => StoreInteger(4, value); }
    /// <summary>Type.</summary>
    public string Type { get => GetString(5); set => StoreText(5, value); }
    /// <summary>OccureTime (the column name's spelling).</summary>
    public DBTimestamp OccureTime { get => GetTimestamp(6); set => StoreTime(6, value); }
}
