using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Records;

// The instance records only the game server registers (s_aInstanceMode2 of ShardDB.cpp, mode 2):
// item quotations, timed jobs, the object records without columns, avatars, client
// configuration, the flea market, shop stock, blocked whisperers, academy honour ranks, the
// fortress war records, storage sizes and the trijob safe trades.

/// <summary>
/// _STRUCT (CInstanceStruct: ctor 0x5231b0, dtor 0x523280, slots 2 / 3 0x523180 / 0x5231a0, table
/// description 0x638690): a structure object. No columns (registered undescribed); the reference
/// object ID is a plain member. Flags 0x5.
/// </summary>
public sealed class InstanceStruct : InstanceObj
{
    /// <summary>The table description: no columns.</summary>
    public static readonly DBRecordDescription Table = new("_STRUCT", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceStruct(), []);

    /// <summary>An empty record.</summary>
    public InstanceStruct()
        : base(Table)
    {
    }

    /// <summary>m_nRefObjID (+20).</summary>
    public int RefObjID { get; set; }

    /// <summary>0x523210: RefObjID 0, the reference object forgotten, the dirty bits cleared.</summary>
    public override void InitData()
    {
        RefObjID = 0;
        base.InitData();
    }

    /// <summary>0x523220: the reference object of RefObjID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefObjID);

    /// <summary>0x523260: RefObjID (0 asserts; every mode).</summary>
    public override void Write(ByteStream stream, int nMode)
    {
        if (RefObjID == 0)
            ServerCommonDiagnostics.AssertFail("CInstanceStruct::Write: RefObjID 0");
        stream.WriteDword(unchecked((uint)RefObjID));
    }
}

/// <summary>
/// _DUMMY (CInstanceDummy: ctor 0x523300, dtor 0x5233e0, slots 2 / 3 0x5232d0 / 0x5232f0, table
/// description 0x638910): the dummy object, reference object -1. No columns. Flags 0x5.
/// </summary>
public sealed class InstanceDummy : InstanceObj
{
    /// <summary>The table description: no columns.</summary>
    public static readonly DBRecordDescription Table = new("_DUMMY", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceDummy(), []);

    /// <summary>An empty record.</summary>
    public InstanceDummy()
        : base(Table)
    {
    }

    /// <summary>0x523360: the reference object of ID -1.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, -1);

    /// <summary>0x523390: -1 (every mode).</summary>
    public override void Write(ByteStream stream, int nMode) => stream.WriteDword(uint.MaxValue);
}

/// <summary>
/// _EVENTDAEMON (CInstanceEventDaemon: ctor 0x523460, dtor 0x523540, slots 2 / 3 0x523430 /
/// 0x523450, table description 0x638b90): the event daemon object, reference object -2. No
/// columns. Flags 0x5.
/// </summary>
public sealed class InstanceEventDaemon : InstanceObj
{
    /// <summary>The table description: no columns.</summary>
    public static readonly DBRecordDescription Table = new("_EVENTDAEMON", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceEventDaemon(), []);

    /// <summary>An empty record.</summary>
    public InstanceEventDaemon()
        : base(Table)
    {
    }

    /// <summary>0x5234c0: the reference object of ID -2.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, -2);

    /// <summary>0x5234f0: -2 (every mode).</summary>
    public override void Write(ByteStream stream, int nMode) => stream.WriteDword(unchecked((uint)-2));
}

/// <summary>
/// _SiegeFortressObject (CInstanceSiegeFortressObject: ctor 0x5314b0, dtor 0x5dd9e0, slot 2
/// 0x525400, table description 0x647490): an object of a fortress. Flags 0x15.
/// </summary>
public sealed class InstanceSiegeFortressObject : InstanceChar
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortressObject", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete,
        () => new InstanceSiegeFortressObject(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("OwnerGuildID", 1),
        DBColumnDef.Int("RefObjID", 1),
        DBColumnDef.Int("HP", 2),
        DBColumnDef.Short("Region", 3),
        DBColumnDef.Float("PosX", 3),
        DBColumnDef.Float("PosY", 3),
        DBColumnDef.Float("PosZ", 3),
        DBColumnDef.Float("Direction", 3),
        DBColumnDef.Byte("OwnerLevel", 1),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressObject()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>OwnerGuildID (group 1).</summary>
    public int OwnerGuildID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>HP (group 2).</summary>
    public int HP { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>Region (group 3).</summary>
    public short Region { get => GetInt16(5); set => SetInt16(5, value); }
    /// <summary>PosX (group 3).</summary>
    public float PosX { get => GetSingle(6); set => SetSingle(6, value); }
    /// <summary>PosY (group 3).</summary>
    public float PosY { get => GetSingle(7); set => SetSingle(7, value); }
    /// <summary>PosZ (group 3).</summary>
    public float PosZ { get => GetSingle(8); set => SetSingle(8, value); }
    /// <summary>Direction (group 3).</summary>
    public float Direction { get => GetSingle(9); set => SetSingle(9, value); }
    /// <summary>OwnerLevel (group 1).</summary>
    public byte OwnerLevel { get => GetByte(10); set => SetByte(10, value); }

    /// <summary>0x5254c0: the columns 0 through the setters, the dirty bits cleared; the reference object is kept.</summary>
    public override void InitData()
    {
        ID = 0;
        FortressID = 0;
        OwnerGuildID = 0;
        RefObjID = 0;
        HP = 0;
        Region = 0;
        PosX = 0.0f;
        PosY = 0.0f;
        PosZ = 0.0f;
        Direction = 0.0f;
        OwnerLevel = 0;
        ClearAllDirty();
    }

    /// <summary>The reference object of RefObjID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefObjID);

    /// <summary>0x5254a0: RefObjID (every mode).</summary>
    public override void Write(ByteStream stream, int nMode) => stream.WriteDword(unchecked((uint)RefObjID));

    /// <summary>The code name of the reference object (asserts without one).</summary>
    public override string GetName() => RefCodeName();

    /// <summary>Lvl of the reference character.</summary>
    public override byte GetLevel() => RefCharLevel();

    /// <summary>HP.</summary>
    public override int GetHP() => HP;

    /// <summary>No MP.</summary>
    public override int GetMP() => 0;

    /// <summary>0x525660: the HP column (group 2).</summary>
    public override void SetHP(int nHP) => HP = nHP;

    /// <summary>No MP.</summary>
    public override void SetMP(int nMP)
    {
    }
}

/// <summary>
/// ITimedJobCommonData: the columns and accessors _TIMEDJOB and _TIMEDJOBFORPET share (a timed
/// effect of a character or a pet). The setters of Category and JobID mark group 0, as the
/// original's do (the columns are group 1).
/// </summary>
public abstract class TimedJobRecord : DBRecord
{
    /// <summary>The columns of both tables.</summary>
    protected static DBColumnDef[] Columns() =>
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Byte("Category", 1),
        DBColumnDef.Int("JobID", 1),
        DBColumnDef.Int("TimeToKeep", 2),
        DBColumnDef.Int("Data1", 3),
        DBColumnDef.Int("Data2", 3),
        DBColumnDef.Int("Data3", 3),
        DBColumnDef.Int("Data4", 3),
        DBColumnDef.Int("Data5", 3),
        DBColumnDef.Int("Data6", 3),
        DBColumnDef.Int("Data7", 3),
        DBColumnDef.Int("Data8", 3),
        DBColumnDef.Int64("Serial64", 3),
        DBColumnDef.Int("JID", 3),
    ];

    /// <summary>A record of the given description.</summary>
    protected TimedJobRecord(DBRecordDescription description)
        : base(description)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Category (group 1; the setter marks group 0).</summary>
    public byte Category { get => GetByte(2); set => SetInteger(2, value, 0); }
    /// <summary>JobID (group 1; the setter marks group 0).</summary>
    public int JobID { get => GetInt32(3); set => SetInteger(3, value, 0); }
    /// <summary>TimeToKeep (group 2).</summary>
    public int TimeToKeep { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>Data1 (group 3).</summary>
    public int Data1 { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>Data2 (group 3).</summary>
    public int Data2 { get => GetInt32(6); set => SetInt32(6, value); }
    /// <summary>Data3 (group 3).</summary>
    public int Data3 { get => GetInt32(7); set => SetInt32(7, value); }
    /// <summary>Data4 (group 3).</summary>
    public int Data4 { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>Data5 (group 3).</summary>
    public int Data5 { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>Data6 (group 3).</summary>
    public int Data6 { get => GetInt32(10); set => SetInt32(10, value); }
    /// <summary>Data7 (group 3).</summary>
    public int Data7 { get => GetInt32(11); set => SetInt32(11, value); }
    /// <summary>Data8 (group 3).</summary>
    public int Data8 { get => GetInt32(12); set => SetInt32(12, value); }
    /// <summary>Serial64 (group 3).</summary>
    public long Serial64 { get => GetInt64(13); set => SetInt64(13, value); }
    /// <summary>JID (group 3).</summary>
    public int JID { get => GetInt32(14); set => SetInt32(14, value); }

    /// <summary>ITimedJobCommonData::InitData (0x524c20): every column 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        CharID = 0;
        Category = 0;
        JobID = 0;
        TimeToKeep = 0;
        Data1 = 0;
        Data2 = 0;
        Data3 = 0;
        Data4 = 0;
        Data5 = 0;
        Data6 = 0;
        Data7 = 0;
        Data8 = 0;
        Serial64 = 0;
        JID = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _TIMEDJOB (CInstanceTimedJob: ctor 0x530e80, dtor 0x530ee0, slots 2 / 3 0x5248f0 / 0x524910,
/// table description 0x642160): a timed job of a character. Flags 0x5.
/// </summary>
public sealed class InstanceTimedJob : TimedJobRecord
{
    /// <summary>The table description.</summary>
    public static readonly DBRecordDescription Table = new("_TIMEDJOB", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceTimedJob(), Columns());

    /// <summary>An empty record.</summary>
    public InstanceTimedJob()
        : base(Table)
    {
    }
}

/// <summary>
/// _TIMEDJOBFORPET (CInstanceTimedJobForPet: ctor 0x530f30, dtor 0x530f90, slots 2 / 3 0x524c30 /
/// 0x524c50, table description 0x643270): a timed job of a pet. Flags 0x5.
/// </summary>
public sealed class InstanceTimedJobForPet : TimedJobRecord
{
    /// <summary>The table description.</summary>
    public static readonly DBRecordDescription Table = new("_TIMEDJOBFORPET", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceTimedJobForPet(), Columns());

    /// <summary>An empty record.</summary>
    public InstanceTimedJobForPet()
        : base(Table)
    {
    }
}

/// <summary>
/// _ITEMQUOTATION (CInstanceQuot: ctor 0x530dd0, dtor 0x530e30, slots 2 / 3 0x523860 / 0x523880, table description 0x6352a0): the price and stock of an item an NPC sells. Flags 0x5.
/// </summary>
public sealed class InstanceQuot : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_ITEMQUOTATION", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceQuot(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("Service", 1),
        DBColumnDef.Int("AssocNPC", 1),
        DBColumnDef.Int("RefItemID", 1),
        DBColumnDef.Float("BaseQuot", 1),
        DBColumnDef.Float("Quot_LB", 1),
        DBColumnDef.Float("Quot_UB", 1),
        DBColumnDef.Int("BaseStockAmount", 1),
        DBColumnDef.Int("FluctuateAmount", 1),
        DBColumnDef.Int("CurStockAmount", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceQuot()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>Service (group 1).</summary>
    public int Service { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>AssocNPC (group 1).</summary>
    public int AssocNPC { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>RefItemID (group 1).</summary>
    public int RefItemID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>BaseQuot (group 1).</summary>
    public float BaseQuot { get => GetSingle(4); set => SetSingle(4, value); }
    /// <summary>Quot_LB (group 1).</summary>
    public float Quot_LB { get => GetSingle(5); set => SetSingle(5, value); }
    /// <summary>Quot_UB (group 1).</summary>
    public float Quot_UB { get => GetSingle(6); set => SetSingle(6, value); }
    /// <summary>BaseStockAmount (group 1).</summary>
    public int BaseStockAmount { get => GetInt32(7); set => SetInt32(7, value); }
    /// <summary>FluctuateAmount (group 1).</summary>
    public int FluctuateAmount { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>CurStockAmount (group 2).</summary>
    public int CurStockAmount { get => GetInt32(9); set => SetInt32(9, value); }

    /// <summary>0x523890: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        Service = 0;
        AssocNPC = 0;
        RefItemID = 0;
        BaseQuot = 0.0f;
        BaseStockAmount = 0;
        FluctuateAmount = 0;
        Quot_LB = 0.0f;
        Quot_UB = 0.0f;
        CurStockAmount = 0;
        ClearAllDirty();
    }

    /// <summary>sub_4CC5A0: the CurStockAmount column (group 2).</summary>
    public void SetCurStockAmount(int nAmount) => CurStockAmount = nAmount;
}

/// <summary>
/// _STATICAVATAR (CInstanceStaticAvatar: ctor 0x530fe0, dtor 0x531040, slots 2 / 3 0x524f90 / 0x524fb0, table description 0x644380). Flags 0x5.
/// </summary>
public sealed class InstanceStaticAvatar : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_STATICAVATAR", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceStaticAvatar(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("Param1", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceStaticAvatar()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>Param1 (group 2).</summary>
    public int Param1 { get => GetInt32(1); set => SetInt32(1, value); }

    /// <summary>0x524fc0: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        Param1 = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _ClientConfig (CInstanceClientConfig: ctor 0x531090, dtor 0x5310f0, slots 2 / 3 0x525d00 / 0x525d20, table description 0x64dbb0): a slot of the client configuration of a character. Flags 0x5.
/// </summary>
public sealed class InstanceClientConfig : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_ClientConfig", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceClientConfig(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Byte("ConfigType", 0),
        DBColumnDef.Byte("SlotSeq", 0),
        DBColumnDef.Byte("SlotType", 2),
        DBColumnDef.Int("Data", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceClientConfig()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>ConfigType (key).</summary>
    public byte ConfigType { get => GetByte(1); set => SetByte(1, value); }
    /// <summary>SlotSeq (key).</summary>
    public byte SlotSeq { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>SlotType (group 2).</summary>
    public byte SlotType { get => GetByte(3); set => SetByte(3, value); }
    /// <summary>Data (group 2).</summary>
    public int Data { get => GetInt32(4); set => SetInt32(4, value); }
}

/// <summary>
/// _FleaMarketNetwork (CInstanceFleaMarketNetwork: ctor 0x531140, dtor 0x5311a0, slots 2 / 3 0x5252b0 / 0x5252d0, table description 0x645e50). Flags 0x5.
/// </summary>
public sealed class InstanceFleaMarketNetwork : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_FleaMarketNetwork", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceFleaMarketNetwork(),
    [
        DBColumnDef.Byte("AbleOpen", 2),
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Byte("Slot", 0),
        DBColumnDef.Int("TidGroupID", 2),
        DBColumnDef.Byte("ItemClass", 2),
        DBColumnDef.Int("ItemCount", 2),
        DBColumnDef.Byte("MakeZone", 2),
        DBColumnDef.Int64("Cash", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceFleaMarketNetwork()
        : base(Table)
    {
    }

    /// <summary>AbleOpen (group 2).</summary>
    public byte AbleOpen { get => GetByte(0); set => SetByte(0, value); }
    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Slot (key).</summary>
    public byte Slot { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>TidGroupID (group 2).</summary>
    public int TidGroupID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>ItemClass (group 2).</summary>
    public byte ItemClass { get => GetByte(4); set => SetByte(4, value); }
    /// <summary>ItemCount (group 2).</summary>
    public int ItemCount { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>MakeZone (group 2).</summary>
    public byte MakeZone { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>Cash (group 2).</summary>
    public long Cash { get => GetInt64(7); set => SetInt64(7, value); }

    /// <summary>0x5252e0 (the original leaves the dirty bits its compares raise; they are cleared as the other records do): the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        AbleOpen = 0;
        CharID = 0;
        Slot = 0;
        TidGroupID = 0;
        ItemClass = 0;
        ItemCount = 0;
        MakeZone = 0;
        Cash = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _ShopItemStockQuantity (CInstanceShopItemStockQuantity: ctor 0x5311f0, dtor 0x531270, slots 2 / 3 0x525d30 / 0x525d50, table description 0x64e740): the stock of a package item of a shop group. Flags 0x5.
/// </summary>
public sealed class InstanceShopItemStockQuantity : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_ShopItemStockQuantity", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceShopItemStockQuantity(),
    [
        DBColumnDef.Byte("Service", 0),
        DBColumnDef.Int("Country", 0),
        DBColumnDef.String("RefShopGroupCodeName", 1),
        DBColumnDef.String("RefPackageItemCodeName", 1),
        DBColumnDef.Short("ConstStockQuantity", 1),
        DBColumnDef.Short("StockQuantity", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceShopItemStockQuantity()
        : base(Table)
    {
    }

    /// <summary>Service (key).</summary>
    public byte Service { get => GetByte(0); set => SetByte(0, value); }
    /// <summary>Country (key).</summary>
    public int Country { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RefShopGroupCodeName (group 1).</summary>
    public string RefShopGroupCodeName { get => GetString(2); set => SetString(2, value); }
    /// <summary>RefPackageItemCodeName (group 1).</summary>
    public string RefPackageItemCodeName { get => GetString(3); set => SetString(3, value); }
    /// <summary>ConstStockQuantity (group 1).</summary>
    public short ConstStockQuantity { get => GetInt16(4); set => SetInt16(4, value); }
    /// <summary>StockQuantity (group 2).</summary>
    public short StockQuantity { get => GetInt16(5); set => SetInt16(5, value); }

    /// <summary>0x525d60: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        Service = 0;
        ConstStockQuantity = 0;
        Country = 0;
        StoreText(2, string.Empty);
        StoreText(3, string.Empty);
        StockQuantity = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _BlockedWhisperers (CInstanceBlockedWhispererEntity: ctor 0x531310, dtor 0x531380, slots 2 / 3 0x525e00 / 0x525e20, table description 0x64e2f0): a name whose whispers a character blocks. Flags 0x5.
/// </summary>
public sealed class InstanceBlockedWhispererEntity : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_BlockedWhisperers", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceBlockedWhispererEntity(),
    [
        DBColumnDef.Int("OwnerID", 0),
        DBColumnDef.String("TargetName", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceBlockedWhispererEntity()
        : base(Table)
    {
    }

    /// <summary>OwnerID (key).</summary>
    public int OwnerID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>TargetName (group 2).</summary>
    public string TargetName { get => GetString(1); set => SetString(1, value); }
}

/// <summary>
/// _TRAININGCAMPHONORRANK (CInstanceTrainingCampHonorRank: ctor 0x531400, dtor 0x531460, slots 2 / 3 0x523e50 / 0x523e70, table description 0x63b7c0). Flags 0x5.
/// </summary>
public sealed class InstanceTrainingCampHonorRank : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_TRAININGCAMPHONORRANK", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceTrainingCampHonorRank(),
    [
        DBColumnDef.Int("Ranking", 0),
        DBColumnDef.Int("CampID", 3),
        DBColumnDef.Byte("Rank", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceTrainingCampHonorRank()
        : base(Table)
    {
    }

    /// <summary>Ranking (key).</summary>
    public int Ranking { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CampID (group 3).</summary>
    public int CampID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Rank (group 2).</summary>
    public byte Rank { get => GetByte(2); set => SetByte(2, value); }

    /// <summary>0x523e80: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        Ranking = 0;
        CampID = 0;
        Rank = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _SiegeFortressItemForge (CInstanceSiegeFortressItemForge: ctor 0x531560, dtor 0x5315c0, slots 2 / 3 0x5256a0 / 0x5256c0, table description 0x6481c0): an item a fortress forges. Flags 0x15.
/// </summary>
public sealed class InstanceSiegeFortressItemForge : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortressItemForge", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceSiegeFortressItemForge(),
    [
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("ItemRefID", 0),
        DBColumnDef.Short("Amount", 2),
        DBColumnDef.Byte("Finished", 3),
        DBColumnDef.Time("StartDate", 1),
        DBColumnDef.Time("FinishDate", 1),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressItemForge()
        : base(Table)
    {
    }

    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>ItemRefID (key).</summary>
    public int ItemRefID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Amount (group 2).</summary>
    public short Amount { get => GetInt16(2); set => SetInt16(2, value); }
    /// <summary>Finished (group 3).</summary>
    public byte Finished { get => GetByte(3); set => SetByte(3, value); }
    /// <summary>StartDate (group 1).</summary>
    public DBTimestamp StartDate { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>FinishDate (group 1).</summary>
    public DBTimestamp FinishDate { get => GetTimestamp(5); set => SetTimestamp(5, value); }

    /// <summary>0x5256d0 (the dates are kept): the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        FortressID = 0;
        ItemRefID = 0;
        Amount = 0;
        Finished = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _SiegeFortressBattleRecord (CInstanceSiegeFortressBattleRecord: ctor 0x531610, dtor 0x531670, slots 2 / 3 0x525800 / 0x525820, table description 0x648f60): the kills of a character in a fortress war. Flags 0x15.
/// </summary>
public sealed class InstanceSiegeFortressBattleRecord : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortressBattleRecord", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceSiegeFortressBattleRecord(),
    [
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("KillCount", 2),
        DBColumnDef.Int("KilledCount", 2),
        DBColumnDef.Time("RankUpDate", 3),
        DBColumnDef.Byte("CurRank", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressBattleRecord()
        : base(Table)
    {
    }

    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>KillCount (group 2).</summary>
    public int KillCount { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>KilledCount (group 2).</summary>
    public int KilledCount { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>RankUpDate (group 3).</summary>
    public DBTimestamp RankUpDate { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>CurRank (group 3).</summary>
    public byte CurRank { get => GetByte(5); set => SetByte(5, value); }

    /// <summary>0x525830 (RankUpDate is kept): the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        FortressID = 0;
        CharID = 0;
        KillCount = 0;
        KilledCount = 0;
        CurRank = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _SiegeFortressStoneState (CInstanceSiegeFortressStoneState: ctor 0x5316c0, dtor 0x531720, slots 2 / 3 0x5258e0 / 0x525900, table description 0x6497a0): the damage a guild did to a fortress stone. Flags 0x15.
/// </summary>
public sealed class InstanceSiegeFortressStoneState : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortressStoneState", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceSiegeFortressStoneState(),
    [
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("GuildID", 0),
        DBColumnDef.Int("AccumulateDamage", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressStoneState()
        : base(Table)
    {
    }

    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>GuildID (key).</summary>
    public int GuildID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>AccumulateDamage (group 2).</summary>
    public int AccumulateDamage { get => GetInt32(2); set => SetInt32(2, value); }

    /// <summary>0x525910: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        FortressID = 0;
        GuildID = 0;
        AccumulateDamage = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _ChestInfo (CInstanceChestInfo: ctor 0x531770, dtor 0x5317d0, slots 2 / 3 0x525980 / 0x5259a0, table description 0x649d00): the storage size of an account. Flags 0x5.
/// </summary>
public sealed class InstanceChestInfo : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_ChestInfo", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceChestInfo(),
    [
        DBColumnDef.Int("JID", 0),
        DBColumnDef.Byte("ChestSize", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceChestInfo()
        : base(Table)
    {
    }

    /// <summary>JID (key).</summary>
    public int JID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>ChestSize (group 2).</summary>
    public byte ChestSize { get => GetByte(1); set => SetByte(1, value); }

    /// <summary>0x5259b0: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        JID = 0;
        ChestSize = 0;
        ClearAllDirty();
    }

    /// <summary>Slot 9: adds to ChestSize (a BYTE that wraps).</summary>
    public void AddChestSize(byte btAdd) => ChestSize = unchecked((byte)(ChestSize + btAdd));
}

/// <summary>
/// _CharTrijobSafeTrade (CInstanceCharTrijobSafeTrade: ctor 0x531820, dtor 0x531880, slots 2 / 3 0x525e30 / 0x525e50, table description 0x64ef70). Flags 0x15.
/// </summary>
public sealed class InstanceCharTrijobSafeTrade : DBRecord
{
    /// <summary>The table description (the columns of the original column list).</summary>
    public static readonly DBRecordDescription Table = new("_CharTrijobSafeTrade", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceCharTrijobSafeTrade(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("AbleCount", 2),
        DBColumnDef.Int("Status", 2),
        DBColumnDef.Time("LastSafeTrade", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceCharTrijobSafeTrade()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>AbleCount (group 2).</summary>
    public int AbleCount { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Status (group 2).</summary>
    public int Status { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>LastSafeTrade (group 3).</summary>
    public DBTimestamp LastSafeTrade { get => GetTimestamp(3); set => SetTimestamp(3, value); }

    /// <summary>0x525e60 (the original leaves the dirty bits its compares raise; they are cleared as the other records do): the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        AbleCount = 0;
        Status = 0;
        StoreTime(3, default);
        ClearAllDirty();
    }
}
