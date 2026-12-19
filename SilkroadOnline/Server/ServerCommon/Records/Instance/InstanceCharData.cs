using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ServerCommon.Records;

/// <summary>
/// _CHARSKILL (CInstanceSkill: ctor 0x52fe70, dtor 0x52fed0, slots 2 / 3 0x5239c0 / 0x5239e0, table
/// description 0x637bd0). Flags 0x5.
/// </summary>
public sealed class InstanceSkill : DBRecord
{
    /// <summary>The table description: CharID, SkillID (key), Enable (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_CHARSKILL", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceSkill(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("SkillID", 0),
        DBColumnDef.Byte("Enable", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSkill()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>SkillID (key).</summary>
    public int SkillID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Enable (group 2).</summary>
    public byte Enable { get => GetByte(2); set => SetByte(2, value); }

    /// <summary>0x5239f0: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        SkillID = 0;
        Enable = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _CHARSKILLMASTERY (CInstanceSkillMastery: ctor 0x52ff20, dtor 0x52ff80, slots 2 / 3 0x523a60 /
/// 0x523a80, table description 0x638130). Flags 0x5.
/// </summary>
public sealed class InstanceSkillMastery : DBRecord
{
    /// <summary>The table description: CharID, MasteryID (key), Level (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_CHARSKILLMASTERY", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new InstanceSkillMastery(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("MasteryID", 0),
        DBColumnDef.Byte("Level", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceSkillMastery()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>MasteryID (key).</summary>
    public int MasteryID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Level (group 2).</summary>
    public byte Level { get => GetByte(2); set => SetByte(2, value); }

    /// <summary>0x523a90: the columns 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        MasteryID = 0;
        Level = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _CHARQUEST (CInstanceQuest: ctor 0x530290, dtor 0x5302f0, slots 2 / 3 0x523b00 / 0x523b20, table
/// description 0x639760). Flags 0x5.
/// </summary>
public sealed class InstanceQuest : DBRecord
{
    /// <summary>The table description: CharID, QuestID (key), the rest group 2.</summary>
    public static readonly DBRecordDescription Table = new("_CHARQUEST", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceQuest(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("QuestID", 0),
        DBColumnDef.Byte("Status", 2),
        DBColumnDef.Short("AchievementCount", 2),
        DBColumnDef.Time("StartTime", 2),
        DBColumnDef.Time("EndTime", 2),
        DBColumnDef.Int64("QuestData1", 2),
        DBColumnDef.Int64("QuestData2", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceQuest()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>QuestID (key).</summary>
    public int QuestID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>Status (group 2).</summary>
    public byte Status { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>AchievementCount (group 2).</summary>
    public short AchievementCount { get => GetInt16(3); set => SetInt16(3, value); }
    /// <summary>StartTime (group 2).</summary>
    public DBTimestamp StartTime { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>EndTime (group 2).</summary>
    public DBTimestamp EndTime { get => GetTimestamp(5); set => SetTimestamp(5, value); }
    /// <summary>QuestData1 (group 2).</summary>
    public long QuestData1 { get => GetInt64(6); set => SetInt64(6, value); }
    /// <summary>QuestData2 (group 2).</summary>
    public long QuestData2 { get => GetInt64(7); set => SetInt64(7, value); }

    /// <summary>0x523b30: the columns but the times 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        QuestID = 0;
        Status = 0;
        AchievementCount = 0;
        QuestData1 = 0;
        QuestData2 = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _CharInstanceWorldData (CCharInstanceGameWorldData: ctor 0x5304a0, dtor 0x530500, slots 2 / 3
/// 0x525010 / 0x525030, table description 0x6447f0): a character's instance world (dungeon).
/// Flags 0x5.
/// </summary>
public sealed class CharInstanceGameWorldData : DBRecord
{
    /// <summary>The table description: CharID, WorldID (key), update groups 2 .. 6.</summary>
    public static readonly DBRecordDescription Table = new("_CharInstanceWorldData", DBTableFlags.Update | DBTableFlags.Flag04,
        () => new CharInstanceGameWorldData(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("DungeonKeyID", 2),
        DBColumnDef.Int("WorldID", 0),
        DBColumnDef.Int("LayerID", 2),
        DBColumnDef.Time("OpenedTime", 1),
        DBColumnDef.Short("RegionID", 3),
        DBColumnDef.Int("PosX", 3),
        DBColumnDef.Int("PosY", 3),
        DBColumnDef.Int("PosZ", 3),
        DBColumnDef.Byte("IsActivated", 4),
        DBColumnDef.Int("EnterCount", 5),
        DBColumnDef.Time("LastEnterTime", 6),
    ]);

    /// <summary>An empty record.</summary>
    public CharInstanceGameWorldData()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>DungeonKeyID (group 2).</summary>
    public int DungeonKeyID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>WorldID (key).</summary>
    public int WorldID { get => GetInt32(2); set => SetInt32(2, value); }
    /// <summary>LayerID (group 2).</summary>
    public int LayerID { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>OpenedTime (group 1).</summary>
    public DBTimestamp OpenedTime { get => GetTimestamp(4); set => SetTimestamp(4, value); }
    /// <summary>RegionID (group 3).</summary>
    public short RegionID { get => GetInt16(5); set => SetInt16(5, value); }
    /// <summary>PosX (group 3).</summary>
    public int PosX { get => GetInt32(6); set => SetInt32(6, value); }
    /// <summary>PosY (group 3).</summary>
    public int PosY { get => GetInt32(7); set => SetInt32(7, value); }
    /// <summary>PosZ (group 3).</summary>
    public int PosZ { get => GetInt32(8); set => SetInt32(8, value); }
    /// <summary>IsActivated (group 4).</summary>
    public byte IsActivated { get => GetByte(9); set => SetByte(9, value); }
    /// <summary>EnterCount (group 5).</summary>
    public int EnterCount { get => GetInt32(10); set => SetInt32(10, value); }
    /// <summary>LastEnterTime (group 6).</summary>
    public DBTimestamp LastEnterTime { get => GetTimestamp(11); set => SetTimestamp(11, value); }

    /// <summary>0x525040: the columns 0 through the setters, LastEnterTime zeroed, the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        DungeonKeyID = 0;
        WorldID = 0;
        LayerID = 0;
        RegionID = 0;
        PosX = 0;
        PosY = 0;
        PosZ = 0;
        IsActivated = 0;
        EnterCount = 0;
        StoreTime(11, default);
        ClearAllDirty();
    }
}

/// <summary>
/// _CharTrijob (CInstanceCharTrijob: ctor 0x530550, dtor 0x5305b0, slots 2 / 3 0x5251b0 / 0x5251d0,
/// table description 0x645610): a character's trade / hunter / thief job. Flags 0x5.
/// </summary>
public sealed class InstanceCharTrijob : DBRecord
{
    /// <summary>The table description: CharID (key), JobType (3), Level / Exp / Contribution (2), Reward (4).</summary>
    public static readonly DBRecordDescription Table = new("_CharTrijob", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceCharTrijob(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Byte("JobType", 3),
        DBColumnDef.Byte("Level", 2),
        DBColumnDef.Int("Exp", 2),
        DBColumnDef.Int("Contribution", 2),
        DBColumnDef.Int("Reward", 4),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceCharTrijob()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>JobType (group 3).</summary>
    public byte JobType { get => GetByte(1); set => SetByte(1, value); }
    /// <summary>Level (group 2).</summary>
    public byte Level { get => GetByte(2); set => SetByte(2, value); }
    /// <summary>Exp (group 2).</summary>
    public int Exp { get => GetInt32(3); set => SetInt32(3, value); }
    /// <summary>Contribution (group 2).</summary>
    public int Contribution { get => GetInt32(4); set => SetInt32(4, value); }
    /// <summary>Reward (group 4).</summary>
    public int Reward { get => GetInt32(5); set => SetInt32(5, value); }

    /// <summary>
    /// 0x5251e0: the columns 0 through the setters, then the dirty bits cleared (not in the
    /// original, a fix of the C++: the original keeps the bits the compares raise).
    /// </summary>
    public override void InitData()
    {
        CharID = 0;
        JobType = 0;
        Level = 0;
        Exp = 0;
        Contribution = 0;
        Reward = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _DELETEDCHAR (CInstanceDeletedChar: ctor 0x531ae0, dtor 0x531b40, slots 2 / 3 0x5247b0 /
/// 0x5247d0, table description 0x641c10): a character waiting for its deletion. Flags 0x5.
/// </summary>
public sealed class InstanceDeletedChar : DBRecord
{
    /// <summary>The table description: CharID (key), UserJID and DeletedDate (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_DELETEDCHAR", DBTableFlags.Update | DBTableFlags.Flag04, () => new InstanceDeletedChar(),
    [
        DBColumnDef.Int("CharID", 0),
        DBColumnDef.Int("UserJID", 2),
        DBColumnDef.Time("DeletedDate", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceDeletedChar()
        : base(Table)
    {
    }

    /// <summary>CharID (key).</summary>
    public int CharID { get => GetInt32(0); set => SetInt32(0, value); }
    /// <summary>UserJID (group 2; the setter is 0x40bb30, DBRecord_SetField1C_Dirty4 of the analysis).</summary>
    public int UserJID { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>DeletedDate (group 2).</summary>
    public DBTimestamp DeletedDate { get => GetTimestamp(2); set => SetTimestamp(2, value); }

    /// <summary>0x5247e0: CharID and UserJID 0 through the setters, then the dirty bits cleared.</summary>
    public override void InitData()
    {
        CharID = 0;
        UserJID = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _AssociationReputation (CInstanceAssociatedReputation: ctor 0x531b90, dtor 0x531c00, slots 2 / 3
/// 0x525ef0 / 0x525f10, table description 0x64f5c0). Flags 0x15 (update, DBTABLE_04, delete).
/// </summary>
public sealed class InstanceAssociatedReputation : DBRecord
{
    /// <summary>The table description: AssociationCodeName (key), Reputation and PriorOccupation (group 2).</summary>
    public static readonly DBRecordDescription Table = new("_AssociationReputation",
        DBTableFlags.Update | DBTableFlags.Flag04 | DBTableFlags.Delete, () => new InstanceAssociatedReputation(),
    [
        DBColumnDef.String("AssociationCodeName", 0),
        DBColumnDef.Int("Reputation", 2),
        DBColumnDef.Int("PriorOccupation", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceAssociatedReputation()
        : base(Table)
    {
    }

    /// <summary>AssociationCodeName (key).</summary>
    public string AssociationCodeName { get => GetString(0); set => SetString(0, value); }
    /// <summary>Reputation (group 2).</summary>
    public int Reputation { get => GetInt32(1); set => SetInt32(1, value); }
    /// <summary>PriorOccupation (group 2).</summary>
    public int PriorOccupation { get => GetInt32(2); set => SetInt32(2, value); }

    /// <summary>
    /// 0x525f20: the code name cleared, the values 0 through the setters, then the dirty bits
    /// cleared (not in the original, a fix of the C++).
    /// </summary>
    public override void InitData()
    {
        StoreText(0, string.Empty);
        Reputation = 0;
        PriorOccupation = 0;
        ClearAllDirty();
    }
}

/// <summary>
/// _CharCollectionBook (CInstanceCollectionBook: ctor 0x531a30, dtor 0x531a90, slots 2 / 3 0x526190 /
/// 0x5261b0, table description 0x652210). Flags 0x6 (insert, DBTABLE_04): no key and no update
/// statement; the columns are plain member writes. InitData is the default (dirty bits cleared).
/// </summary>
public sealed class InstanceCollectionBook : DBRecord
{
    /// <summary>The table description: every column in group 2.</summary>
    public static readonly DBRecordDescription Table = new("_CharCollectionBook", DBTableFlags.Insert | DBTableFlags.Flag04,
        () => new InstanceCollectionBook(),
    [
        DBColumnDef.Int("CharID", 2),
        DBColumnDef.Int("ThemeID", 2),
        DBColumnDef.Int("SlotIndex", 2),
        DBColumnDef.Time("RegDate", 2),
    ]);

    /// <summary>An empty record.</summary>
    public InstanceCollectionBook()
        : base(Table)
    {
    }

    /// <summary>CharID.</summary>
    public int CharID { get => GetInt32(0); set => StoreInteger(0, value); }
    /// <summary>ThemeID.</summary>
    public int ThemeID { get => GetInt32(1); set => StoreInteger(1, value); }
    /// <summary>SlotIndex.</summary>
    public int SlotIndex { get => GetInt32(2); set => StoreInteger(2, value); }
    /// <summary>RegDate.</summary>
    public DBTimestamp RegDate { get => GetTimestamp(3); set => StoreTime(3, value); }
}
