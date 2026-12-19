using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _OpenMarket (CInstanceOpenMarket: ctor 0x530ce0, dtor 0x530d50, slots 2 / 3 0x525f80 / 0x525fa0,
/// table description 0x651050): an item of the consignment market. Flags 0x5.
/// </summary>
public sealed class InstanceOpenMarket : DBRecord
{
    /// <summary>The table description: JID, PersnalID, CharName16 (key), the rest group 2.</summary>
    public static readonly DBRecordDescription Table = new("_OpenMarket", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceOpenMarket(),
    [
        DBColumnDef.Int("JID", 0),
        DBColumnDef.Int("PersnalID", 0),
        DBColumnDef.String("CharName16", 0),
        DBColumnDef.Byte("Status", 2),
        DBColumnDef.Int("RefItemID", 2),
        DBColumnDef.Int("TidGroupID", 2),
        DBColumnDef.Byte("ItemClass", 2),
        DBColumnDef.Int64("ItemID", 2),
        DBColumnDef.Int("SellCnt", 2),
        DBColumnDef.Time("RegDate", 2),
        DBColumnDef.Time("EndDate", 2),
        DBColumnDef.Int64("Price", 2),
        DBColumnDef.Int64("Deposit", 2),
        DBColumnDef.Int64("SellFee", 2),
        DBColumnDef.Int("UseCash", 2),
        DBColumnDef.Int64("Serial64", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceOpenMarket()
        : base(Table)
    {
    }

    /// <summary>JID (key).</summary>
    public int JID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>PersnalID (key; the column name's spelling).</summary>
    public int PersnalID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>CharName16 (key).</summary>
    public string CharName16 { get => GetString(2); set => SetString(2, value); }
    /// <summary>Status (group 2).</summary>
    public byte Status { get => GetByte(3); set => SetByte(3, value); }
    /// <summary>RefItemID (group 2).</summary>
    public int RefItemID { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>TidGroupID (group 2).</summary>
    public int TidGroupID { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>ItemClass (group 2).</summary>
    public byte ItemClass { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>ItemID (group 2).</summary>
    public long ItemID { get => GetInt64(7); set => SetInt64(7, value); }
    /// <summary>SellCnt (group 2).</summary>
    public int SellCnt { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>RegDate (group 2).</summary>
    public DBTimestamp RegDate { get => GetTimestamp(9); set => SetTimestamp(9, value); }
    /// <summary>EndDate (group 2).</summary>
    public DBTimestamp EndDate { get => GetTimestamp(10); set => SetTimestamp(10, value); }
    /// <summary>Price (group 2).</summary>
    public long Price { get => GetInt64(11); set => SetInt64(11, value); }
    /// <summary>Deposit (group 2).</summary>
    public long Deposit { get => GetInt64(12); set => SetInt64(12, value); }
    /// <summary>SellFee (group 2).</summary>
    public long SellFee { get => GetInt64(13); set => SetInt64(13, value); }
    /// <summary>UseCash (group 2).</summary>
    public int UseCash { get => GetInt32(14); set => SetInt32(14, value); }
    /// <summary>Serial64 (group 2).</summary>
    public long Serial64 { get => GetInt64(15); set => SetInt64(15, value); }

    /// <summary>
    /// 0x525fb0: the values but UseCash and Serial64 0 through the setters, CharName16 cleared, the
    /// dates zeroed, then the dirty bits cleared (not in the original, a fix of the C++).
    /// </summary>
    public override void InitData()
    {
        JID = 0;
        PersnalID = 0;
        Status = 0;
        RefItemID = 0;
        TidGroupID = 0;
        ItemClass = 0;
        ItemID = 0;
        SellCnt = 0;
        Price = 0;
        Deposit = 0;
        SellFee = 0;
        StoreText(2, string.Empty);
        StoreTime(9, default);
        StoreTime(10, default);
        ClearAllDirty();
    }
}

/// <summary>
/// _ServerEvent (CInstanceServerEvent: ctor 0x5318d0, dtor 0x531930, slots 2 / 3 0x525a30 / 0x525a50,
/// table description 0x64a170): the progress of a server event. Flags 0x5.
/// </summary>
public sealed class InstanceServerEvent : DBRecord
{
    /// <summary>The table description: ID (key), the rest group 2.</summary>
    public static readonly DBRecordDescription Table = new("_ServerEvent", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceServerEvent(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("CompletionValue", 2),
        DBColumnDef.Int("AchievementCondition", 2),
        DBColumnDef.Int("ProgressCount", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceServerEvent()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CompletionValue (group 2).</summary>
    public int CompletionValue { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>AchievementCondition (group 2).</summary>
    public int AchievementCondition { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>ProgressCount (group 2).</summary>
    public int ProgressCount { get => GetInt32(3); set => SetInt32(3, value); }

    /// <summary>0x525a60: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        CompletionValue = 0;
        AchievementCondition = 0;
        ProgressCount = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _ServerEventReward (CInstanceServerEventReward: ctor 0x531980, dtor 0x5319e0, slots 2 / 3
/// 0x525b00 / 0x525b20, table description 0x64a7c0). Flags 0x17 (update, insert, DBTABLE_04,
/// delete).
/// </summary>
public sealed class InstanceServerEventReward : DBRecord
{
    /// <summary>The table description: ServerEventID (key), RewardID and RemainRewardTime (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_ServerEventReward",
        DBTableFlags.Update | DBTableFlags.Insert | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceServerEventReward(),
    [
        DBColumnDef.Int("ServerEventID", 0),
        DBColumnDef.Int("RewardID", 2),
        DBColumnDef.Int("RemainRewardTime", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceServerEventReward()
        : base(Table)
    {
    }

    /// <summary>ServerEventID (key).</summary>
    public int ServerEventID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>RewardID (group 2).</summary>
    public int RewardID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RemainRewardTime (group 2; the setter is 0x525b70, SetValue_32 of the analysis).</summary>
    public int RemainRewardTime { get => GetInt32(2); set => SetInt32(2, value); }

    /// <summary>0x525ba0: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ServerEventID = 0;
        RewardID = 0;
        RemainRewardTime = 0;
        ClearAllDirty();
    }
}
