using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _Friend (CInstanceFriend: ctor 0x530080, dtor 0x5300f0, slots 2 / 3 0x5245f0 / 0x524610, table
/// description 0x640560). Flags 0x5.
/// </summary>
public sealed class InstanceFriend : DBRecord
{
    /// <summary>The table description: CharID (key), FriendCharID and FriendCharName (group 2), RefObjID (group 1).</summary>
    public static readonly DBRecordDescription Table = new("_Friend", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceFriend(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("FriendCharID", 2),
        DBColumnDef.String("FriendCharName", 2),
        DBColumnDef.Int("RefObjID", 1),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceFriend()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>FriendCharID (group 2).</summary>
    public int FriendCharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>FriendCharName (group 2).</summary>
    public string FriendCharName { get => GetString(2); set => SetString(2, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(3); set => SetInt32(3, value); }

    /// <summary>0x524620: the values 0 through the setters, the name cleared, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        FriendCharID = 0;
        StoreText(2, string.Empty);
        RefObjID = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _Memo (CInstanceMemo: ctor 0x530170, dtor 0x5301f0, slots 2 / 3 0x5246f0 / 0x524710, table
/// description 0x6413d0): a mail. Flags 0x5. Message declares the size 1000 (GS 0x84fdb0 /
/// SM 0x6413d0), which the initializer carries to the columns after it.
/// </summary>
public sealed class InstanceMemo : DBRecord
{
    /// <summary>The table description: ID64 (key), Status (group 2), the rest group 1.</summary>
    public static readonly DBRecordDescription Table = new("_Memo", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceMemo(),
    [
        DBColumnDef.Int64("ID64", 0),
        DBColumnDef.String("FromCharName", 1),
        DBColumnDef.String("Message", 1, 1000),
        DBColumnDef.Time("Date", 1),
        DBColumnDef.Byte("Status", 2),
        DBColumnDef.Int("RefObjID", 1),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceMemo()
        : base(Table)
    {
    }

    /// <summary>ID64 (key).</summary>
    public long ID64 { get => GetInt64(0); set => SetInt64(0, value); }
    /// <summary>FromCharName (group 1).</summary>
    public string FromCharName { get => GetString(1); set => SetString(1, value); }
    /// <summary>Message (group 1).</summary>
    public string Message { get => GetString(2); set => SetString(2, value); }
    /// <summary>Date (group 1).</summary>
    public DBTimestamp Date { get => GetTimestamp(3); set => SetTimestamp(3, value); }
    /// <summary>Status (group 2).</summary>
    public byte Status { get => GetByte(4); set => SetByte(4, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(5); set => SetInt32(5, value); }

    /// <summary>0x524720: the values 0 through the setters, the texts cleared (Date kept), then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID64 = 0;
        StoreText(1, string.Empty);
        StoreText(2, string.Empty);
        Status = 0;
        RefObjID = 0;
        ClearAllDirty();
    }
}
