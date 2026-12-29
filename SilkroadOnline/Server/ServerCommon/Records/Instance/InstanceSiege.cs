using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Records;

/// <summary>
/// _SiegeFortress (CInstanceSiegeFortress: ctor 0x401500, slots 2 / 3 0x401180 / 0x4011a0, table
/// description 0x646880). Flags 0x5.
/// </summary>
public sealed class InstanceSiegeFortress : DBRecord
{
    /// <summary>The table description: FortressID (key), one update group per column (2 .. 10).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortress", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceSiegeFortress(),
    [
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("GuildID", 2),
        DBColumnDef.Short("TaxRatio", 3),
        DBColumnDef.Int64("Tax", 4),
        DBColumnDef.Byte("NPCHired", 5),
        DBColumnDef.Int("TempGuildID", 6),
        DBColumnDef.String("Introduction", 7),
        DBColumnDef.Time("CreatedDungeonTime", 8),
        DBColumnDef.Byte("CreatedDungeonCount", 9),
        DBColumnDef.Byte("IntroductionModificationPermission", 10),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortress()
        : base(Table)
    {
    }

    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>GuildID (group 2).</summary>
    public int GuildID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>TaxRatio (group 3).</summary>
    public short TaxRatio { get => GetInt16(2); set => SetInt16(2, value); }
    /// <summary>Tax (group 4).</summary>
    public long Tax { get => GetInt64(3); set => SetInt64(3, value); }
    /// <summary>NPCHired (group 5).</summary>
    public byte NPCHired { get => GetByte(4); set => SetByte(4, value); }
    /// <summary>TempGuildID (group 6).</summary>
    public int TempGuildID { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>Introduction (group 7).</summary>
    public string Introduction { get => GetString(6); set => SetString(6, value); }
    /// <summary>CreatedDungeonTime (group 8).</summary>
    public DBTimestamp CreatedDungeonTime { get => GetTimestamp(7); set => SetTimestamp(7, value); }
    /// <summary>CreatedDungeonCount (group 9).</summary>
    public byte CreatedDungeonCount { get => GetByte(8); set => SetByte(8, value); }
    /// <summary>IntroductionModificationPermission (group 10).</summary>
    public byte IntroductionModificationPermission { get => GetByte(9); set => SetByte(9, value); }

    /// <summary>
    /// CInstanceSiegeFortress::SetIntroduction (0x4011b0) as AQ_SiegeDataUpdater uses it: the text
    /// stored and the dirty bit of group 7 set (no compare).
    /// </summary>
    public void SetIntroduction(string text)
    {
        StoreText(6, text);
        MarkDirty(7);
    }

    /// <summary>
    /// CInstanceSiegeFortress::SetIntroModifyPermission (0x401260) as AQ_SiegeDataUpdater uses it:
    /// the value stored and the dirty bit of group 10 set (no compare).
    /// </summary>
    public void SetIntroModifyPermission(byte byPermission)
    {
        StoreInteger(9, byPermission);
        MarkDirty(10);
    }

    /// <summary>0x401290: the values 0 through the setters, Introduction cleared (CreatedDungeonTime kept), then the dirty bits cleared.</summary>
    public override void InitData()
    {
        FortressID = 0;
        GuildID = 0;
        TaxRatio = 0;
        Tax = 0;
        NPCHired = 0;
        TempGuildID = 0;
        StoreText(6, string.Empty);
        CreatedDungeonCount = 0;
        IntroductionModificationPermission = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _SiegeFortressRequest (CInstanceSiegeFortressRequest: ctor 0x5308c0, dtor 0x530920, slots 2 / 3
/// 0x525760 / 0x525780, table description 0x648a00). Flags 0x15 (update, DBTABLE_04, delete).
/// </summary>
public sealed class InstanceSiegeFortressRequest : DBRecord
{
    /// <summary>The table description: FortressID, GuildID (key), RequestType (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_SiegeFortressRequest", DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete,
        () => new InstanceSiegeFortressRequest(),
    [
        DBColumnDef.Int("FortressID", 0),
        DBColumnDef.Int("GuildID", 0),
        DBColumnDef.Byte("RequestType", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressRequest()
        : base(Table)
    {
    }

    /// <summary>FortressID (key).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>GuildID (key).</summary>
    public int GuildID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RequestType (group 2).</summary>
    public byte RequestType { get => GetByte(2); set => SetByte(2, value); }

    /// <summary>0x525790: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        FortressID = 0;
        GuildID = 0;
        RequestType = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _SIEGEFORTRESSSTRUCT (CInstanceSiegeFortressStruct: ctor 0x530970, slots 2 / 3 0x523590 /
/// 0x5235b0, table description 0x638e10): a structure (gate, tower, guard) of a fortress. Flags 0x5.
/// </summary>
public sealed class InstanceSiegeFortressStruct : InstanceChar
{
    /// <summary>The table description: RefEventStructID, RefObjID (key), FortressID (2), the rest group 3.</summary>
    public static readonly DBRecordDescription Table = new("_SIEGEFORTRESSSTRUCT", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceSiegeFortressStruct(),
    [
        DBColumnDef.Int("FortressID", 2),
        DBColumnDef.Int("OwnerGuildID", 3),
        DBColumnDef.Int("RefEventStructID", 0),
        DBColumnDef.Int("RefObjID", 0),
        DBColumnDef.Int("HP", 3),
        DBColumnDef.Time("MakeDate", 3),
        DBColumnDef.Short("State", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSiegeFortressStruct()
        : base(Table)
    {
    }

    /// <summary>FortressID (group 2).</summary>
    public int FortressID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>OwnerGuildID (group 3).</summary>
    public int OwnerGuildID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RefEventStructID (key).</summary>
    public int RefEventStructID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>RefObjID (key).</summary>
    public int RefObjID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>HP (group 3).</summary>
    public int HP { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>MakeDate (group 3).</summary>
    public DBTimestamp MakeDate { get => GetTimestamp(5); set => SetTimestamp(5, value); }
    /// <summary>State (group 3).</summary>
    public short State { get => GetInt16(6); set => SetInt16(6, value); }

    /// <summary>0x5235f0: the columns but MakeDate 0 through the setters, then <see cref="InstanceObj.InitData"/>.</summary>
    public override void InitData()
    {
        FortressID = 0;
        OwnerGuildID = 0;
        RefEventStructID = 0;
        RefObjID = 0;
        HP = 0;
        State = 0;
        base.InitData();
    }

    /// <summary>0x525460 (shared): the reference object of RefObjID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefObjID);

    /// <summary>0x5235d0: RefObjID and HP (every mode).</summary>
    public override void Write(ByteStream stream, int nMode)
    {
        stream.WriteDword((uint)RefObjID);
        stream.WriteDword((uint)HP);
    }

    /// <summary>0x525430 (shared): the code name of the reference object.</summary>
    public override string GetName() => RefCodeName();

    /// <summary>0x5235c0 (shared): Lvl of the reference character.</summary>
    public override byte GetLevel() => RefCharLevel();

    /// <summary>0x524f30 (shared).</summary>
    public override int GetHP() => HP;

    /// <summary>0x525690 (shared): no MP.</summary>
    public override int GetMP() => 0;

    /// <summary>0x523720: HP (group 3).</summary>
    public override void SetHP(int nHP) => HP = nHP;

    /// <summary>0x41a890 (shared empty function).</summary>
    public override void SetMP(int nMP)
    {
    }

    /// <summary>Slot 18 (0x5236d0).</summary>
    public short GetState() => State;

    /// <summary>Slot 19 (0x5236e0): State (group 3).</summary>
    public void SetState(byte byState) => State = byState;

    // Game server only: SetStateColumn (sub_4D17F0) is the State assignment of
    // SR_GameServer\Objects\Siege\SiegeStructObject.SetState; the column setters of
    // SR_GameServer\SiegeFortressCommon.cpp (0x6277E0 .. 0x6278D0) are plain property sets.
}
