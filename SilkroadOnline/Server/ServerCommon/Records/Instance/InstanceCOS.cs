using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _CHARCOS (CInstanceCOS: ctor 0x52f8b0, dtor 0x52f920, slots 2 / 3 0x522a70 / 0x522a90, table
/// description 0x633260): a COS (pet, vehicle, transport) of a character. Flags 0x5.
/// </summary>
public sealed class InstanceCOS : InstanceChar
{
    /// <summary>The table description (13 columns, key ID).</summary>
    public static readonly DBRecordDescription Table = new("_CHARCOS", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceCOS(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("OwnerCharID", 3),
        DBColumnDef.Int("RefCharID", 5),
        DBColumnDef.Int("HP", 2),
        DBColumnDef.Int("MP", 2),
        DBColumnDef.Int("KeeperNPC", 4),
        DBColumnDef.Byte("State", 6),
        DBColumnDef.String("CharName", 7),
        DBColumnDef.Byte("Lvl", 8),
        DBColumnDef.Int64("ExpOffset", 8),
        DBColumnDef.Short("HGP", 9),
        DBColumnDef.Int("PetOption", 10),
        DBColumnDef.Time("RentEndTime", 11),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceCOS()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>OwnerCharID (group 3).</summary>
    public int OwnerCharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>RefCharID (group 5).</summary>
    public int RefCharID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>HP (group 2).</summary>
    public int HP { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>MP (group 2).</summary>
    public int MP { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>KeeperNPC (group 4).</summary>
    public int KeeperNPC { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>State (group 6).</summary>
    public byte State { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>CharName (group 7; the setter is SetName 0x522aa0).</summary>
    public string CharName { get => GetString(7); set => SetString(7, value); }
    /// <summary>Lvl (group 8).</summary>
    public byte Lvl { get => GetByte(8); set => SetByte(8, value); }
    /// <summary>ExpOffset (group 8).</summary>
    public long ExpOffset { get => GetInt64(9); set => SetInt64(9, value); }
    /// <summary>HGP (group 9).</summary>
    public short HGP { get => GetInt16(10); set => SetInt16(10, value); }
    /// <summary>PetOption (group 10).</summary>
    public int PetOption { get => GetInt32(11); set => SetInt32(11, value); }
    /// <summary>RentEndTime (group 11; the setter is SetTime_112 0x522b50).</summary>
    public DBTimestamp RentEndTime { get => GetTimestamp(12); set => SetTimestamp(12, value); }

    /// <summary>
    /// 0x522d20: the columns through the setters, CharName cleared, RentEndTime 0-0-0 0:0:0 (the
    /// fraction kept), then <see cref="InstanceObj.InitData"/>.
    /// </summary>
    public override void InitData()
    {
        ID = 0;
        OwnerCharID = 0;
        RefCharID = 0;
        HP = 0;
        MP = 0;
        KeeperNPC = 0;
        State = 0;
        ExpOffset = 0;
        HGP = 0;
        Lvl = 0;
        PetOption = 0;
        StoreText(7, string.Empty);
        StoreTime(12, InstanceRecordUtil.WithDate(GetTimestamp(12), 0, 0, 0));
        base.InitData();
    }

    /// <summary>0x522ee0: the columns through the setters of <paramref name="dest"/> (its dirty bits).</summary>
    public override void CopyTo(DBRecord dest)
    {
        InstanceCOS p = (InstanceCOS)dest;
        CopyColumn(p, 0, 0);
        CopyColumn(p, 1, 3);
        CopyColumn(p, 2, 5);
        CopyColumn(p, 3, 2);
        CopyColumn(p, 4, 2);
        CopyColumn(p, 5, 4);
        CopyColumn(p, 6, 6);
        CopyColumn(p, 9, 8);
        CopyColumn(p, 10, 9);
        CopyColumn(p, 8, 8);
        CopyColumn(p, 11, 10);
        p.CharName = CharName;
        p.RentEndTime = RentEndTime;
    }

    /// <summary>0x521320 (shared): the reference object of RefCharID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefCharID);

    /// <summary>
    /// 0x522c10: RefCharID; mode 1 and a COS (TypeID 1-2-3): HP, MP, for TypeID4 3 the experience,
    /// level and HGP, for TypeID4 3 or 4 the pet option.
    /// </summary>
    /// <remarks>Without a reference object the original asserts and crashes; here it asserts and uses TypeID 0.</remarks>
    public override void Write(ByteStream stream, int nMode)
    {
        stream.WriteDword((uint)RefCharID);
        if (RefObj == null)
            ServerCommonDiagnostics.AssertFail("CInstanceCOS::Write: no reference object");
        ushort wTypeID = RefObj?.TypeID ?? 0;
        if (nMode != 1)
            return;
        // TypeID1 1 (character), TypeID2 2 (NPC), TypeID3 3 (COS)
        if ((wTypeID & 2) == 0 || (wTypeID & 0x1C) != 4 || (wTypeID & 0x60) != 0x40 || (wTypeID & 0x780) != 0x180)
            return;
        stream.WriteDword((uint)HP).WriteDword((uint)MP);
        if (InstanceRecordUtil.IsCOSTypeID4_3(wTypeID))
            stream.WriteInt64(ExpOffset).WriteByte(Lvl).WriteWord((ushort)HGP);
        if (InstanceRecordUtil.IsCOSTypeID4_3or4(wTypeID))
            stream.WriteDword((uint)PetOption);
    }

    /// <summary>0x522bd0: the name, or the code name of the reference object when there is none.</summary>
    public override string GetName()
    {
        string name = CharName;
        return name.Length != 0 ? name : RefCodeName();
    }

    /// <summary>0x5235c0 (shared): Lvl of the reference character.</summary>
    public override byte GetLevel() => RefCharLevel();

    /// <summary>0x524f20.</summary>
    public override int GetHP() => HP;

    /// <summary>0x524f30.</summary>
    public override int GetMP() => MP;

    /// <summary>0x523120: HP (group 2).</summary>
    public override void SetHP(int nHP) => HP = nHP;

    /// <summary>0x523150: MP (group 2).</summary>
    public override void SetMP(int nMP) => MP = nMP;
}
