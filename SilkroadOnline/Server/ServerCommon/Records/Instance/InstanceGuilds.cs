using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _GUILD (CInstanceGuild: ctor 0x52f9a0, dtor 0x52fa30, slots 2 / 3 0x523fd0 / 0x523ff0, table
/// description 0x63c670). Flags 0x5.
/// </summary>
public sealed class InstanceGuild : DBRecord
{
    /// <summary>The table description (12 columns, key ID).</summary>
    public static readonly DBRecordDescription Table = new("_GUILD", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceGuild(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.String("Name", 1),
        DBColumnDef.Byte("Lvl", 2),
        DBColumnDef.Int("GatheredSP", 3),
        DBColumnDef.Time("FoundationDate", 1),
        DBColumnDef.Int("Alliance", 4),
        DBColumnDef.String("MasterCommentTitle", 5),
        DBColumnDef.String("MasterComment", 5),
        DBColumnDef.Int("Booty", 6),
        DBColumnDef.Int("LastCrestRev", 7),
        DBColumnDef.Int("CurCrestRev", 7),
        DBColumnDef.Byte("MercenaryAttr", 8),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceGuild()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>Name (group 1).</summary>
    public string Name { get => GetString(1); set => SetString(1, value); }
    /// <summary>Lvl (group 2).</summary>
    public byte Lvl { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>GatheredSP (group 3).</summary>
    public int GatheredSP { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>FoundationDate (group 1).</summary>
    public DBTimestamp FoundationDate { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>Alliance (group 4).</summary>
    public int Alliance { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>MasterCommentTitle (group 5).</summary>
    public string MasterCommentTitle { get => GetString(6); set => SetString(6, value); }
    /// <summary>MasterComment (group 5).</summary>
    public string MasterComment { get => GetString(7); set => SetString(7, value); }
    /// <summary>Booty (group 6).</summary>
    public int Booty { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>LastCrestRev (group 7).</summary>
    public int LastCrestRev { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>CurCrestRev (group 7).</summary>
    public int CurCrestRev { get => GetInt32(10); set => SetInt32(10, value); }
    /// <summary>MercenaryAttr (group 8).</summary>
    public byte MercenaryAttr { get => GetByte(11); set => SetByte(11, value); }

    /// <summary>0x524000: the values 0 through the setters, the strings cleared, FoundationDate kept; the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        StoreText(1, string.Empty);
        Lvl = 0;
        GatheredSP = 0;
        Alliance = 0;
        StoreText(6, string.Empty);
        StoreText(7, string.Empty);
        Booty = 0;
        LastCrestRev = 0;
        CurCrestRev = 0;
        MercenaryAttr = 0;
        ClearAllDirty();
    }

    /// <summary>
    /// GuildRecord_Serialize (0x445ca0, GuildCommon.cpp): the fields of <paramref name="byMask"/>:
    /// 1 ID, 2 name, 4 level, 8 gathered SP, 0x10 notice title and text, 0x20 current crest
    /// revision, 0x40 mercenary abilities.
    /// </summary>
    public void Serialize(ByteStream stream, byte byMask)
    {
        if ((byMask & 0x01) != 0)
            stream.WriteDword((uint)ID);
        if ((byMask & 0x02) != 0)
            stream.WriteString(Name);
        if ((byMask & 0x04) != 0)
            stream.WriteByte(Lvl);
        if ((byMask & 0x08) != 0)
            stream.WriteDword((uint)GatheredSP);
        if ((byMask & 0x10) != 0)
        {
            stream.WriteString(MasterCommentTitle);
            stream.WriteString(MasterComment);
        }
        if ((byMask & 0x20) != 0)
            stream.WriteDword((uint)CurCrestRev);
        if ((byMask & 0x40) != 0)
            stream.WriteByte(MercenaryAttr);
    }

    /// <summary>GuildRecord_WriteToMsg (0x445db0, GuildCommon.cpp): the fields of <see cref="Serialize"/> into a message.</summary>
    public void WriteToMsg(Msg msg, byte byMask)
    {
        if ((byMask & 0x01) != 0)
            msg.WriteInt32(ID);
        if ((byMask & 0x02) != 0)
            msg.WriteString(Name);
        if ((byMask & 0x04) != 0)
            msg.WriteByte(Lvl);
        if ((byMask & 0x08) != 0)
            msg.WriteInt32(GatheredSP);
        if ((byMask & 0x10) != 0)
        {
            msg.WriteString(MasterCommentTitle);
            msg.WriteString(MasterComment);
        }
        if ((byMask & 0x20) != 0)
            msg.WriteInt32(CurCrestRev);
        if ((byMask & 0x40) != 0)
            msg.WriteByte(MercenaryAttr);
    }
}

/// <summary>
/// _GUILDMEMBER (CInstanceGuildMember: ctor 0x52fbf0, dtor 0x52fc70, slots 2 / 3 0x524160 /
/// 0x524180, table description 0x63d480). Flags 0x5.
/// </summary>
public sealed class InstanceGuildMember : DBRecord
{
    /// <summary>The table description (14 columns, key GuildID, CharID).</summary>
    public static readonly DBRecordDescription Table = new("_GUILDMEMBER", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceGuildMember(),
    [
        DBColumnDef.Int("GuildID", 0),
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.String("CharName", 1),
        DBColumnDef.Byte("MemberClass", 3),
        DBColumnDef.Byte("CharLevel", 4),
        DBColumnDef.Int("GP_Donation", 2),
        DBColumnDef.Time("JoinDate", 1),
        DBColumnDef.Int("Permission", 5),
        DBColumnDef.Int("Contribution", 6),
        DBColumnDef.Int("GuildWarKill", 7),
        DBColumnDef.Int("GuildWarKilled", 8),
        DBColumnDef.String("Nickname", 9),
        DBColumnDef.Int("RefObjID", 1),
        DBColumnDef.Byte("SiegeAuthority", 10),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceGuildMember()
        : base(Table)
    {
    }

    /// <summary>GuildID (key).</summary>
    public int GuildID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>CharName (group 1).</summary>
    public string CharName { get => GetString(2); set => SetString(2, value); }
    /// <summary>MemberClass (group 3).</summary>
    public byte MemberClass { get => GetByte(3); set => SetByte(3, value); }
    /// <summary>CharLevel (group 4).</summary>
    public byte CharLevel { get => GetByte(4); set => SetByte(4, value); }
    /// <summary>GP_Donation (group 2).</summary>
    public int GP_Donation { get => GetInt32(5); set => SetInt32(5, value); }
    /// <summary>JoinDate (group 1).</summary>
    public DBTimestamp JoinDate { get => GetTimestamp(6); set => SetTimestamp(6, value); }
    /// <summary>Permission (group 5).</summary>
    public int Permission { get => GetInt32(7); set => SetInt32(7, value); }
    /// <summary>Contribution (group 6).</summary>
    public int Contribution { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>GuildWarKill (group 7).</summary>
    public int GuildWarKill { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>GuildWarKilled (group 8).</summary>
    public int GuildWarKilled { get => GetInt32(10); set => SetInt32(10, value); }
    /// <summary>Nickname (group 9).</summary>
    public string Nickname { get => GetString(11); set => SetString(11, value); }
    /// <summary>RefObjID (group 1).</summary>
    public int RefObjID { get => GetInt32(12); set => SetInt32(12, value); }
    /// <summary>SiegeAuthority (group 10).</summary>
    public byte SiegeAuthority { get => GetByte(13); set => SetByte(13, value); }

    /// <summary>0x524190: the values 0 through the setters, the names cleared, JoinDate kept; the dirty bits cleared.</summary>
    public override void InitData()
    {
        GuildID = 0;
        CharID = 0;
        StoreText(2, string.Empty);
        MemberClass = 0;
        CharLevel = 0;
        GP_Donation = 0;
        Permission = 0;
        Contribution = 0;
        GuildWarKill = 0;
        GuildWarKilled = 0;
        StoreText(11, string.Empty);
        RefObjID = 0;
        SiegeAuthority = 0;
        ClearAllDirty();
    }

    /// <summary>
    /// GuildMemberRecord_WriteToMsg (0x43f610, GuildCommon.cpp): CharID, name, class, level,
    /// donation, permission, contribution, war kills / deaths, nickname, RefObjID, siege authority.
    /// </summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteInt32(CharID);
        msg.WriteString(CharName);
        msg.WriteByte(MemberClass);
        msg.WriteByte(CharLevel);
        msg.WriteInt32(GP_Donation);
        msg.WriteInt32(Permission);
        msg.WriteInt32(Contribution);
        msg.WriteInt32(GuildWarKill);
        msg.WriteInt32(GuildWarKilled);
        msg.WriteString(Nickname);
        msg.WriteInt32(RefObjID);
        msg.WriteByte(SiegeAuthority);
    }

    /// <summary>GuildMemberRecord_Serialize (0x445b90, GuildCommon.cpp): the fields of <see cref="WriteToMsg"/> into a stream.</summary>
    public void Serialize(ByteStream stream)
    {
        stream.WriteDword((uint)CharID);
        stream.WriteString(CharName);
        stream.WriteByte(MemberClass);
        stream.WriteByte(CharLevel);
        stream.WriteDword((uint)GP_Donation);
        stream.WriteDword((uint)Permission);
        stream.WriteDword((uint)Contribution);
        stream.WriteDword((uint)GuildWarKill);
        stream.WriteDword((uint)GuildWarKilled);
        stream.WriteString(Nickname);
        stream.WriteDword((uint)RefObjID);
        stream.WriteByte(SiegeAuthority);
    }
}

/// <summary>
/// _ALLIEDCLANS (CInstanceAlliedClan: ctor 0x52fd10, dtor 0x52fd70, slots 2 / 3 0x524330 / 0x524350,
/// table description 0x63e470): a union of up to 8 guilds. Flags 0x5.
/// </summary>
public sealed class InstanceAlliedClan : DBRecord
{
    /// <summary>The number of Ally columns (Ally1 .. Ally8).</summary>
    public const int AllyCount = 8;

    /// <summary>The table description: ID (key), Ally1 .. Ally8 (group 2), the crest revisions (group 3).</summary>
    public static readonly DBRecordDescription Table = new("_ALLIEDCLANS", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceAlliedClan(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 1), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 2), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 3), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 4), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 5), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 6), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 7), 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Ally", 8), 2),
        DBColumnDef.Int("LastCrestRev", 3),
        DBColumnDef.Int("CurCrestRev", 3),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceAlliedClan()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>LastCrestRev (group 3).</summary>
    public int LastCrestRev { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>CurCrestRev (group 3).</summary>
    public int CurCrestRev { get => GetInt32(10); set => SetInt32(10, value); }

    /// <summary>Ally[nIndex] (Ally1 .. Ally8, nIndex 0 .. 7).</summary>
    public int GetAlly(int nIndex) => GetInt32(1 + nIndex);

    /// <summary>
    /// Ally[nIndex] through its setter (group 2; inlined in InitData). An index outside 0 .. 7
    /// asserts; the original then writes it anyway (past the array), here nothing is written.
    /// </summary>
    public void SetAlly(int nIndex, int nGuildID)
    {
        if ((uint)nIndex >= AllyCount)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceAlliedClan::SetAlly: index " + nIndex);
            return;
        }
        SetInt32(1 + nIndex, nGuildID);
    }

    /// <summary>0x524360: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        for (int i = 0; i < AllyCount; ++i)
            SetAlly(i, 0);
        LastCrestRev = 0;
        CurCrestRev = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _GUILDWAR (CInstanceGuildWar: ctor 0x52fdc0, dtor 0x52fe20, slots 2 / 3 0x524410 / 0x524430, table
/// description 0x63f3b0): a war between two guilds. Flags 0x5.
/// </summary>
public sealed class InstanceGuildWar : DBRecord
{
    /// <summary>The table description (11 columns, key ID).</summary>
    public static readonly DBRecordDescription Table = new("_GUILDWAR", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceGuildWar(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Byte("WarType", 2),
        DBColumnDef.Byte("VictoryPointIndex", 2),
        DBColumnDef.Int("LodgedGold", 2),
        DBColumnDef.Time("WarEndTime", 2),
        DBColumnDef.Int(DBColumnDef.Indexed("Guild", 1), 3),
        DBColumnDef.Int(DBColumnDef.Indexed("Guild", 2), 3),
        DBColumnDef.Int(DBColumnDef.Indexed("PointGain", 1), 3),
        DBColumnDef.Int(DBColumnDef.Indexed("PointGain", 2), 3),
        DBColumnDef.Int("Data1", 4),
        DBColumnDef.Int("Data2", 4),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceGuildWar()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>WarType (group 2).</summary>
    public byte WarType { get => GetByte(1); set => SetByte(1, value); }
    /// <summary>VictoryPointIndex (group 2).</summary>
    public byte VictoryPointIndex { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>LodgedGold (group 2).</summary>
    public int LodgedGold { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>WarEndTime (group 2).</summary>
    public DBTimestamp WarEndTime { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>Data1 (group 4).</summary>
    public int Data1 { get => GetInt32(9); set => SetInt32(9, value); }
    /// <summary>Data2 (group 4).</summary>
    public int Data2 { get => GetInt32(10); set => SetInt32(10, value); }

    /// <summary>
    /// WarEndTime written directly (no compare, no dirty bit): the plain member writes of
    /// CInstanceGuildWar::Update (SR_ShardManager 0x435a10).
    /// </summary>
    public void StoreWarEndTime(in DBTimestamp value) => StoreTime(4, value);

    /// <summary>Guild[nIndex] (Guild1 / Guild2, nIndex 0 / 1).</summary>
    public int GetGuild(int nIndex) => GetInt32(5 + nIndex);

    /// <summary>Guild[nIndex] through its setter (group 3); an index other than 0 / 1 asserts and changes nothing.</summary>
    public void SetGuild(int nIndex, int nGuildID)
    {
        if ((uint)nIndex >= 2)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceGuildWar::SetGuild: index " + nIndex);
            return;
        }
        SetInt32(5 + nIndex, nGuildID);
    }

    /// <summary>PointGain[nIndex] (PointGain1 / PointGain2, nIndex 0 / 1).</summary>
    public int GetPointGain(int nIndex) => GetInt32(7 + nIndex);

    /// <summary>
    /// GuildWarRecord::SetSlotValue (game server 0x5CF790, SR_ShardManager 0x4359D0;
    /// GuildCommon.cpp): PointGain[nIndex] through its setter (group 3). An index above 1 asserts;
    /// the original then writes past the array (Data1 / Data2), here nothing is written.
    /// </summary>
    public void SetPointGain(uint nIndex, int nValue)
    {
        if (nIndex >= 2)
        {
            ServerCommonDiagnostics.AssertFail("CInstanceGuildWar::SetPointGain: index " + nIndex);
            return;
        }
        SetInteger(7 + (int)nIndex, nValue, 3);
    }

    /// <summary>0x524440: the columns 0 through the setters (WarEndTime zeroed directly), then the dirty bits cleared.</summary>
    public override void InitData()
    {
        ID = 0;
        WarType = 0;
        StoreTime(4, default);
        VictoryPointIndex = 0;
        LodgedGold = 0;
        SetGuild(0, 0);
        SetGuild(1, 0);
        SetInteger(7, 0, 3);
        SetInteger(8, 0, 3);
        Data1 = 0;
        Data2 = 0;
        ClearAllDirty();
    }

    // Update (SR_ShardManager 0x435a10) and WriteToMsg (0x435c10) are shard manager code: see
    // SR_ShardManager Guilds\GuildWarRecords.cs and Protocol\GuildMessages.WriteGuildWar.
}

/// <summary>
/// _GPHistory (CInstanceGPHistory: ctor 0x52fb00, dtor 0x52fb70, slots 2 / 3 0x524690 / 0x5246b0,
/// table description 0x640ba0): a guild point spending. Flags 0x16 (insert, DBTABLE_04, delete):
/// no update statement, so the columns are plain member writes.
/// </summary>
public sealed class InstanceGPHistory : DBRecord
{
    /// <summary>The table description: ID (key), the rest group 2.</summary>
    public static readonly DBRecordDescription Table = new("_GPHistory", DBTableFlags.Insert | DBTableFlags.Flag04 | DBTableFlags.Delete,
        () => new InstanceGPHistory(),
    [
        DBColumnDef.Int("ID", 0),
        DBColumnDef.Int("GuildID", 2),
        DBColumnDef.Time("UsedTime", 2),
        DBColumnDef.String("CharName", 2),
        DBColumnDef.Int("UsedGP", 2),
        DBColumnDef.Byte("Reason", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceGPHistory()
        : base(Table)
    {
    }

    /// <summary>ID (key).</summary>
    public int ID { get => GetInt32(0); set => StoreInteger(0, value); }
    /// <summary>GuildID.</summary>
    public int GuildID { get => GetInt32(1); set => StoreInteger(1, value); }
    /// <summary>UsedTime.</summary>
    public DBTimestamp UsedTime { get => GetTimestamp(2); set => StoreTime(2, value); }
    /// <summary>CharName.</summary>
    public string CharName { get => GetString(3); set => StoreText(3, value); }
    /// <summary>UsedGP.</summary>
    public int UsedGP { get => GetInt32(4); set => StoreInteger(4, value); }
    /// <summary>Reason.</summary>
    public byte Reason { get => GetByte(5); set => StoreInteger(5, value); }

    /// <summary>0x5246c0: the dirty bits cleared, CharName cleared, ID, GuildID, UsedGP and Reason 0 (stored directly; UsedTime kept).</summary>
    public override void InitData()
    {
        ClearAllDirty();
        CharName = string.Empty;
        ID = 0;
        GuildID = 0;
        UsedGP = 0;
        Reason = 0;
    }

    /// <summary>
    /// GuildGPHistory_WriteToMsg (0x43fa00, GuildCommon.cpp): ID, guild ID, UsedTime as a 32-bit
    /// local time value, name, GP, reason.
    /// </summary>
    public void WriteToMsg(Msg msg)
    {
        msg.WriteInt32(ID);
        msg.WriteInt32(GuildID);
        msg.WriteInt32(InstanceRecordUtil.MkTime32(UsedTime));
        msg.WriteString(CharName);
        msg.WriteInt32(UsedGP);
        msg.WriteByte(Reason);
    }
}
