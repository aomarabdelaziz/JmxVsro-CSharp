using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _CHAR (CInstancePC: ctor 0x52f5d0, dtor 0x5dca20, slots 2 / 3 0x520cb0 / 0x520cd0, table
/// description 0x630470): a player character. Flags 0x5 (update, DBTABLE_04).
/// </summary>
public sealed class InstancePC : InstanceChar
{
    /// <summary>The table description (43 columns, key CharID, update groups 2 .. 13).</summary>
    public static readonly DBRecordDescription Table = new("_CHAR", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstancePC(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Byte("Deleted", 1),
        DBColumnDef.Int("RefObjID", 1),
        DBColumnDef.String("CharName16", 1),
        DBColumnDef.String("NickName16", 7),
        DBColumnDef.Byte("Scale", 1),
        DBColumnDef.Byte("CurLevel", 2),
        DBColumnDef.Byte("MaxLevel", 2),
        DBColumnDef.Int64("ExpOffset", 2),
        DBColumnDef.Int("SExpOffset", 2),
        DBColumnDef.Short("Strength", 2),
        DBColumnDef.Short("Intellect", 2),
        DBColumnDef.Int64("RemainGold", 3),
        DBColumnDef.Int("RemainSkillPoint", 4),
        DBColumnDef.Short("RemainStatPoint", 4),
        DBColumnDef.Byte("RemainHwanCount", 4),
        DBColumnDef.Int("GatheredExpPoint", 4),
        DBColumnDef.Int("HP", 6),
        DBColumnDef.Int("MP", 6),
        DBColumnDef.Short("LatestRegion", 5),
        DBColumnDef.Float("PosX", 5),
        DBColumnDef.Float("PosY", 5),
        DBColumnDef.Float("PosZ", 5),
        DBColumnDef.Int("AppointedTeleport", 7),
        DBColumnDef.Byte("AutoInvestExp", 7),
        DBColumnDef.Int("InventorySize", 8),
        DBColumnDef.Byte("DailyPK", 9),
        DBColumnDef.Short("TotalPK", 9),
        DBColumnDef.Int("PKPenaltyPoint", 9),
        DBColumnDef.Int("GuildID", 1),
        DBColumnDef.Time("LastLogout", 10),
        DBColumnDef.Short("TelRegion", 11),
        DBColumnDef.Float("TelPosX", 11),
        DBColumnDef.Float("TelPosY", 11),
        DBColumnDef.Float("TelPosZ", 11),
        DBColumnDef.Short("DiedRegion", 12),
        DBColumnDef.Float("DiedPosX", 12),
        DBColumnDef.Float("DiedPosY", 12),
        DBColumnDef.Float("DiedPosZ", 12),
        DBColumnDef.Short("WorldID", 5),
        DBColumnDef.Short("TelWorldID", 11),
        DBColumnDef.Short("DiedWorldID", 12),
        DBColumnDef.Byte("HwanLevel", 13),
    ]);

    /// <summary>An empty record (use <see cref="DBTable.CreateRecord{T}"/> for a record of a table).</summary>
    public InstancePC()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>Deleted (group 1).</summary>
    public byte Deleted { get => GetByte(1); set => SetByte(1, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>CharName16 (group 1).</summary>
    public string CharName16 { get => GetString(3); set => SetString(3, value); }
    /// <summary>NickName16 (group 7).</summary>
    public string NickName16 { get => GetString(4); set => SetString(4, value); }
    /// <summary>Scale (group 1).</summary>
    public byte Scale { get => GetByte(5); set => SetByte(5, value); }
    /// <summary>CurLevel (group 2).</summary>
    public byte CurLevel { get => GetByte(6); set => SetByte(6, value); }
    /// <summary>MaxLevel (group 2).</summary>
    public byte MaxLevel { get => GetByte(7); set => SetByte(7, value); }
    /// <summary>ExpOffset (group 2).</summary>
    public long ExpOffset { get => GetInt64(8); set => SetInt64(8, value); }
    /// <summary>SExpOffset (group 2).</summary>
    public int SExpOffset { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>Strength (group 2).</summary>
    public short Strength { get => GetInt16(10); set => SetInt16(10, value); }
    /// <summary>Intellect (group 2).</summary>
    public short Intellect { get => GetInt16(11); set => SetInt16(11, value); }
    /// <summary>RemainGold (group 3).</summary>
    public long RemainGold { get => GetInt64(12); set => SetInt64(12, value); }
    /// <summary>RemainSkillPoint (group 4).</summary>
    public int RemainSkillPoint { get => GetInt32(13); set => SetInt32(13, value); }
    /// <summary>RemainStatPoint (group 4).</summary>
    public short RemainStatPoint { get => GetInt16(14); set => SetInt16(14, value); }
    /// <summary>RemainHwanCount (group 4).</summary>
    public byte RemainHwanCount { get => GetByte(15); set => SetByte(15, value); }
    /// <summary>GatheredExpPoint (group 4).</summary>
    public int GatheredExpPoint { get => GetInt32(16); set => SetInt32(16, value); }
    /// <summary>HP (group 6).</summary>
    public int HP { get => GetInt32(17); set => SetInt32(17, value); }
    /// <summary>MP (group 6).</summary>
    public int MP { get => GetInt32(18); set => SetInt32(18, value); }
    /// <summary>LatestRegion (group 5).</summary>
    public short LatestRegion { get => GetInt16(19); set => SetInt16(19, value); }
    /// <summary>PosX (group 5).</summary>
    public float PosX { get => GetSingle(20); set => SetSingle(20, value); }
    /// <summary>PosY (group 5).</summary>
    public float PosY { get => GetSingle(21); set => SetSingle(21, value); }
    /// <summary>PosZ (group 5).</summary>
    public float PosZ { get => GetSingle(22); set => SetSingle(22, value); }
    /// <summary>AppointedTeleport (group 7).</summary>
    public int AppointedTeleport { get => GetInt32(23); set => SetInt32(23, value); }
    /// <summary>AutoInvestExp (group 7).</summary>
    public byte AutoInvestExp { get => GetByte(24); set => SetByte(24, value); }
    /// <summary>InventorySize (group 8).</summary>
    public int InventorySize { get => GetInt32(25); set => SetInt32(25, value); }
    /// <summary>DailyPK (group 9).</summary>
    public byte DailyPK { get => GetByte(26); set => SetByte(26, value); }
    /// <summary>TotalPK (group 9).</summary>
    public short TotalPK { get => GetInt16(27); set => SetInt16(27, value); }
    /// <summary>PKPenaltyPoint (group 9).</summary>
    public int PKPenaltyPoint { get => GetInt32(28); set => SetInt32(28, value); }
    /// <summary>GuildID (group 1).</summary>
    public int GuildID { get => GetInt32(29); set => SetInt32(29, value); }
    /// <summary>LastLogout (group 10).</summary>
    public DBTimestamp LastLogout { get => GetTimestamp(30); set => SetTimestamp(30, value); }
    /// <summary>TelRegion (group 11).</summary>
    public short TelRegion { get => GetInt16(31); set => SetInt16(31, value); }
    /// <summary>TelPosX (group 11).</summary>
    public float TelPosX { get => GetSingle(32); set => SetSingle(32, value); }
    /// <summary>TelPosY (group 11).</summary>
    public float TelPosY { get => GetSingle(33); set => SetSingle(33, value); }
    /// <summary>TelPosZ (group 11).</summary>
    public float TelPosZ { get => GetSingle(34); set => SetSingle(34, value); }
    /// <summary>DiedRegion (group 12).</summary>
    public short DiedRegion { get => GetInt16(35); set => SetInt16(35, value); }
    /// <summary>DiedPosX (group 12).</summary>
    public float DiedPosX { get => GetSingle(36); set => SetSingle(36, value); }
    /// <summary>DiedPosY (group 12).</summary>
    public float DiedPosY { get => GetSingle(37); set => SetSingle(37, value); }
    /// <summary>DiedPosZ (group 12).</summary>
    public float DiedPosZ { get => GetSingle(38); set => SetSingle(38, value); }
    /// <summary>WorldID (group 5).</summary>
    public short WorldID { get => GetInt16(39); set => SetInt16(39, value); }
    /// <summary>TelWorldID (group 11).</summary>
    public short TelWorldID { get => GetInt16(40); set => SetInt16(40, value); }
    /// <summary>DiedWorldID (group 12).</summary>
    public short DiedWorldID { get => GetInt16(41); set => SetInt16(41, value); }
    /// <summary>HwanLevel (group 13).</summary>
    public byte HwanLevel { get => GetByte(42); set => SetByte(42, value); }

    /// <summary>
    /// 0x520cf0: the columns through the setters (the names cleared directly; LastLogout and the
    /// teleport / death positions other than their regions are kept), then
    /// <see cref="InstanceObj.InitData"/>.
    /// </summary>
    public override void InitData()
    {
        CharID = 0;
        Deleted = 0;
        RefObjID = 0;
        StoreText(3, string.Empty);
        StoreText(4, string.Empty);
        Scale = 0;
        CurLevel = 0;
        MaxLevel = 0;
        ExpOffset = 0;
        SExpOffset = 0;
        Strength = 0;
        Intellect = 0;
        RemainGold = 0;
        RemainSkillPoint = 0;
        RemainStatPoint = 0;
        RemainHwanCount = 0;
        GatheredExpPoint = 0;
        HP = 0;
        MP = 0;
        LatestRegion = 0;
        PosX = 0.0f;
        PosY = 0.0f;
        PosZ = 0.0f;
        AppointedTeleport = 0;
        AutoInvestExp = 0;
        InventorySize = 0;
        DailyPK = 0;
        TotalPK = 0;
        PKPenaltyPoint = 0;
        GuildID = 0;
        TelRegion = 0;
        DiedRegion = 0;
        WorldID = 0;
        TelWorldID = 0;
        DiedWorldID = 0;
        HwanLevel = 0;
        base.InitData();
    }

    /// <summary>0x520ce0: a PC record is never copied (asserts, nothing copied).</summary>
    public override void CopyTo(DBRecord dest) => ServerCommonDiagnostics.AssertFail("CInstancePC::CopyTo");

    /// <summary>0x521320 (shared): the reference object of RefObjID.</summary>
    public override void ResolveRefObj(ReferenceData refData) => ResolveRefObjOf(refData, RefObjID);

    /// <summary>
    /// 0x633070: RefObjID; mode 1 the scale, levels, experience, gold, points, HP / MP, auto
    /// invest, PK values; other modes the scale only; then HwanLevel.
    /// </summary>
    public override void Write(ByteStream stream, int nMode)
    {
        stream.WriteDword((uint)RefObjID);
        if (nMode == 1)
        {
            stream.WriteByte(Scale).WriteByte(CurLevel).WriteByte(MaxLevel)
                  .WriteInt64(ExpOffset).WriteDword((uint)SExpOffset).WriteInt64(RemainGold)
                  .WriteDword((uint)RemainSkillPoint).WriteWord((ushort)RemainStatPoint)
                  .WriteByte(RemainHwanCount).WriteDword((uint)GatheredExpPoint).WriteDword((uint)HP)
                  .WriteDword((uint)MP).WriteByte(AutoInvestExp).WriteByte(DailyPK)
                  .WriteWord((ushort)TotalPK).WriteDword((uint)PKPenaltyPoint);
        }
        else
        {
            stream.WriteByte(Scale);
        }
        stream.WriteByte(HwanLevel);
    }

    /// <summary>0x521270.</summary>
    public override string GetName() => CharName16;

    /// <summary>0x521290: CurLevel.</summary>
    public override byte GetLevel() => CurLevel;

    /// <summary>0x5212a0.</summary>
    public override int GetHP() => HP;

    /// <summary>0x5212b0.</summary>
    public override int GetMP() => MP;

    /// <summary>0x5212c0: HP (group 6).</summary>
    public override void SetHP(int nHP) => HP = nHP;

    /// <summary>0x5212f0: MP (group 6).</summary>
    public override void SetMP(int nMP) => MP = nMP;

    /// <summary>Slot 18 (0x521280).</summary>
    public string GetNickName() => NickName16;
}
