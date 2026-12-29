namespace JmxVsro.ServerCommon.Reference;

// The rows of the siege tables (slots 0x49..0x52, RefRecords.h): the record classes have the
// layout of the row, so RefRec_Read (ReferenceData.cpp 0x497ea0 ..) copies every column.

/// <summary>_RefSiegeFortressGuard (slot 0x49): a guard monster of a fortress.</summary>
public sealed class RefSiegeFortressGuard
{
    public byte Service { get; internal set; }
    public int FortressID { get; internal set; }
    public int GuardRefObjID { get; internal set; }

    /// <summary>RefRec_Read: the columns; FortressID.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        FortressID = row.ReadInt32();
        GuardRefObjID = row.ReadInt32();
        return FortressID;
    }
}

/// <summary>_RefSiegeFortressItemForge (slot 0x4A): an item a fortress can forge.</summary>
public sealed class RefSiegeFortressItemForge
{
    public byte Service { get; internal set; }
    public int FortressID { get; internal set; }
    public int RefItemID { get; internal set; }
    public int ReqGold { get; internal set; }
    public int ReqGP { get; internal set; }
    public int ForgeTimeMin { get; internal set; }

    /// <summary>RefRec_Read: the columns; FortressID.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        FortressID = row.ReadInt32();
        RefItemID = row.ReadInt32();
        ReqGold = row.ReadInt32();
        ReqGP = row.ReadInt32();
        ForgeTimeMin = row.ReadInt32();
        return FortressID;
    }
}

/// <summary>_RefSiegeFortressBattleRank (slot 0x4B, 68 bytes, InitMembers 0x514f00).</summary>
public sealed class RefSiegeFortressBattleRank
{
    public byte Service { get; internal set; }
    public byte RankLvl { get; internal set; }
    public string RankName { get; internal set; } = string.Empty;
    public int ReqPKCount { get; internal set; }
    public int BindedSkillID { get; internal set; }
    public string CrestPath128 { get; internal set; } = string.Empty;

    /// <summary>RefRec_Read: the columns; Service.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        RankLvl = row.ReadByte();
        RankName = row.ReadString();
        ReqPKCount = row.ReadInt32();
        BindedSkillID = row.ReadInt32();
        CrestPath128 = row.ReadString();
        return Service;
    }
}

/// <summary>_RefSiegeStructUpgrade (slot 0x4C, 172 bytes, InitMembers 0x514e70).</summary>
public sealed class RefSiegeStructUpgrade
{
    private readonly string[] _upgradeStructNames = [string.Empty, string.Empty, string.Empty, string.Empty];

    public byte Service { get; internal set; }
    public string StructName { get; internal set; } = string.Empty;
    public string BaseStructCodeName { get; internal set; } = string.Empty;
    /// <summary>UpgradeStructname1..UpgradeStructname4.</summary>
    public IReadOnlyList<string> UpgradeStructNames => _upgradeStructNames;

    /// <summary>RefRec_Read (RefSiegeStructUpgrade::CopyFrom 0x498020): the columns; Service.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        StructName = row.ReadString();
        BaseStructCodeName = row.ReadString();
        for (int i = 0; i < _upgradeStructNames.Length; i++)
            _upgradeStructNames[i] = row.ReadString();
        return Service;
    }
}

/// <summary>_RefSiegeLvlSummonMonster (slot 0x4D): the monster a summon becomes at a level.</summary>
public sealed class RefSiegeLvlSummonMonster
{
    public byte Service { get; internal set; }
    public int RefObjID { get; internal set; }
    public int RefOrgObjID { get; internal set; }

    /// <summary>RefRec_Read: the columns; RefOrgObjID.</summary>
    internal int Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        RefObjID = row.ReadInt32();
        RefOrgObjID = row.ReadInt32();
        return RefOrgObjID;
    }
}

/// <summary>_RefSiegeFortressRewards (slot 0x4E).</summary>
public sealed class RefSiegeFortressReward
{
    public byte Service { get; internal set; }
    public int FortressID { get; internal set; }
    public byte RewardTypeID { get; internal set; }
    public int RewardValue { get; internal set; }
    public byte RewardCount { get; internal set; }

    /// <summary>RefRec_Read: the columns.</summary>
    internal void Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        FortressID = row.ReadInt32();
        RewardTypeID = row.ReadByte();
        RewardValue = row.ReadInt32();
        RewardCount = row.ReadByte();
    }
}

/// <summary>_RefSiegeBlessBuff (slot 0x4F): a blessing a fortress owner can buy.</summary>
public sealed class RefSiegeBlessBuff
{
    public byte Service { get; internal set; }
    public int BlessID { get; internal set; }
    public int FortressID { get; internal set; }
    public int RefBlessBuffID { get; internal set; }
    public long NeedGold { get; internal set; }
    public int NeedGP { get; internal set; }

    /// <summary>RefRec_Read: the columns; Service != 0.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        BlessID = row.ReadInt32();
        FortressID = row.ReadInt32();
        RefBlessBuffID = row.ReadInt32();
        NeedGold = row.ReadInt64();
        NeedGP = row.ReadInt32();
        return Service != 0;
    }
}

/// <summary>_RefSiegeDungeon (slot 0x50): the dungeon of a fortress.</summary>
public sealed class RefSiegeDungeon
{
    public byte Service { get; internal set; }
    public int FortressID { get; internal set; }
    public int WorldID { get; internal set; }
    public byte MaxCreateCount { get; internal set; }
    public long EntryGold { get; internal set; }
    public int EntryGP { get; internal set; }

    /// <summary>RefRec_Read: the columns; Service != 0.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        FortressID = row.ReadInt32();
        WorldID = row.ReadInt32();
        MaxCreateCount = row.ReadByte();
        EntryGold = row.ReadInt64();
        EntryGP = row.ReadInt32();
        return Service != 0;
    }
}

/// <summary>_RefSiegeQuest (slot 0x51, 40 bytes, InitMembers 0x514d40).</summary>
public sealed class RefSiegeQuest
{
    public byte Service { get; internal set; }
    public int QuestID { get; internal set; }
    public string QuestName { get; internal set; } = string.Empty;
    public byte QuestType { get; internal set; }
    public byte RewardConditionTargetCount { get; internal set; }
    public byte IsAccumulation { get; internal set; }

    /// <summary>RefRec_Read: the columns; Service != 0.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        QuestID = row.ReadInt32();
        QuestName = row.ReadString();
        QuestType = row.ReadByte();
        RewardConditionTargetCount = row.ReadByte();
        IsAccumulation = row.ReadByte();
        return Service != 0;
    }
}

/// <summary>_RefSiegeQuestReward (slot 0x52).</summary>
public sealed class RefSiegeQuestReward
{
    public byte Service { get; internal set; }
    public int QuestID { get; internal set; }
    public byte RewardType { get; internal set; }
    public int RewardRefID { get; internal set; }
    public int RewardValue { get; internal set; }

    /// <summary>RefRec_Read: the columns; Service != 0.</summary>
    internal bool Read(ref RefRowReader row)
    {
        Service = row.ReadByte();
        QuestID = row.ReadInt32();
        RewardType = row.ReadByte();
        RewardRefID = row.ReadInt32();
        RewardValue = row.ReadInt32();
        return Service != 0;
    }
}
