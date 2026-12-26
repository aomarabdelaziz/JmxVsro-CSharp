using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The siege tables of mode 2 (slots 0x49..0x52, CRefInstanceGenerator::LoadSiege*, ReferenceData.cpp).
// Slot 0x48 (_RefSiegeFortress) is in ReferenceData.GameWorld.cs.
public sealed partial class ReferenceData
{
    /// <summary>The levels of a summoned siege monster (LoadSiegeLvlSummonMonster: 140 per monster).</summary>
    public const int SiegeSummonMaxLevel = 140;

    private readonly RefMultiMap<int, RefSiegeFortressGuard> _siegeFortressGuards = new();
    private readonly RefMultiMap<int, RefSiegeFortressItemForge> _siegeFortressItemForges = new();
    private readonly List<RefSiegeFortressBattleRank> _siegeFortressBattleRanks = [];
    private readonly List<RefSiegeStructUpgrade> _siegeStructUpgrades = [];
    private readonly Dictionary<int, RefSiegeLvlSummonMonster?[]> _siegeLvlSummonMonsters = [];
    private readonly RefMultiMap<int, RefSiegeFortressReward> _siegeFortressRewards = new();
    private readonly Dictionary<int, RefSiegeBlessBuff> _siegeBlessBuffs = [];
    private readonly Dictionary<int, RefSiegeDungeon> _siegeDungeons = [];
    private readonly RefMultiMap<int, RefSiegeQuest> _siegeQuests = new();
    private readonly RefMultiMap<int, RefSiegeQuestReward> _siegeQuestRewards = new();

    /// <summary>m_mmapSiegeFortressGuard (slot 0x49): the guards by FortressID.</summary>
    public RefMultiMap<int, RefSiegeFortressGuard> SiegeFortressGuards => _siegeFortressGuards;
    /// <summary>m_mmapSiegeFortressItemForge (slot 0x4A): the forge items by FortressID.</summary>
    public RefMultiMap<int, RefSiegeFortressItemForge> SiegeFortressItemForges => _siegeFortressItemForges;
    /// <summary>m_vecSiegeFortressBattleRank (slot 0x4B): the ranks in service, in table order.</summary>
    public IReadOnlyList<RefSiegeFortressBattleRank> SiegeFortressBattleRanks => _siegeFortressBattleRanks;
    /// <summary>m_vecSiegeStructUpgrade (slot 0x4C): the upgrades in service, in table order.</summary>
    public IReadOnlyList<RefSiegeStructUpgrade> SiegeStructUpgrades => _siegeStructUpgrades;
    /// <summary>m_mmapSiegeFortressRewards (slot 0x4E): the rewards in service by FortressID.</summary>
    public RefMultiMap<int, RefSiegeFortressReward> SiegeFortressRewards => _siegeFortressRewards;
    /// <summary>m_mapSiegeBlessBuff (slot 0x4F): by BlessID.</summary>
    public IReadOnlyDictionary<int, RefSiegeBlessBuff> SiegeBlessBuffs => _siegeBlessBuffs;
    /// <summary>m_mapSiegeDungeon (slot 0x50): by FortressID.</summary>
    public IReadOnlyDictionary<int, RefSiegeDungeon> SiegeDungeons => _siegeDungeons;
    /// <summary>m_mmapSiegeQuest (slot 0x51): by QuestType.</summary>
    public RefMultiMap<int, RefSiegeQuest> SiegeQuests => _siegeQuests;
    /// <summary>m_mmapSiegeQuestReward (slot 0x52): by QuestID.</summary>
    public RefMultiMap<int, RefSiegeQuestReward> SiegeQuestRewards => _siegeQuestRewards;

    /// <summary>
    /// m_mapSiegeLvlSummonMonster (slot 0x4D): the monster an original summon (RefOrgObjID) becomes
    /// at a level (1..140); null when the table has none.
    /// </summary>
    public RefSiegeLvlSummonMonster? FindSiegeSummonMonster(int nRefOrgObjID, int nLevel) =>
        nLevel is >= 1 and <= SiegeSummonMaxLevel && _siegeLvlSummonMonsters.TryGetValue(nRefOrgObjID, out RefSiegeLvlSummonMonster?[]? levels)
            ? levels[nLevel - 1]
            : null;

    /// <summary>LoadSiegeByFortress&lt;CRefSiegeFortressGuard&gt; (0x4a4b50): rows in service with a FortressID.</summary>
    private bool LoadSiegeFortressGuard(DBRecord record)
    {
        RefSiegeFortressGuard guard = new();
        RefRowReader row = new(record);
        int nFortressID = guard.Read(ref row);
        if (guard.Service != 0 && nFortressID != 0)
            _siegeFortressGuards.Add(nFortressID, guard);
        return true;
    }

    /// <summary>LoadSiegeByFortress&lt;CRefSiegeFortressItemForge&gt; (0x4a4bf0): rows in service with a FortressID.</summary>
    private bool LoadSiegeFortressItemForge(DBRecord record)
    {
        RefSiegeFortressItemForge forge = new();
        RefRowReader row = new(record);
        int nFortressID = forge.Read(ref row);
        if (forge.Service != 0 && nFortressID != 0)
            _siegeFortressItemForges.Add(nFortressID, forge);
        return true;
    }

    /// <summary>LoadSiegeVector&lt;CRefSiegeFortressBattleRank&gt; (0x4a4ca0): rows in service are appended.</summary>
    private bool LoadSiegeFortressBattleRank(DBRecord record)
    {
        RefSiegeFortressBattleRank rank = new();
        RefRowReader row = new(record);
        if (rank.Read(ref row) != 0)
            _siegeFortressBattleRanks.Add(rank);
        return true;
    }

    /// <summary>LoadSiegeVector&lt;CRefSiegeStructUpgrade&gt; (0x4a4dd0): rows in service are appended.</summary>
    private bool LoadSiegeStructUpgrade(DBRecord record)
    {
        RefSiegeStructUpgrade upgrade = new();
        RefRowReader row = new(record);
        if (upgrade.Read(ref row) != 0)
            _siegeStructUpgrades.Add(upgrade);
        return true;
    }

    /// <summary>
    /// LoadSiegeLvlSummonMonster (0x4a4f10): per original monster 140 slots, one per level of the
    /// summoned monster (a character's Lvl). A row in service without RefOrgObjID, whose monster
    /// is unknown or out of 1..140, or whose level is taken asserts and fails the build.
    /// </summary>
    private bool LoadSiegeLvlSummonMonster(DBRecord record)
    {
        RefSiegeLvlSummonMonster summon = new();
        RefRowReader row = new(record);
        int nOrgObjID = summon.Read(ref row);
        if (summon.Service == 0)
            return true;
        RefObjCommon? obj = FindRefObj(summon.RefObjID);
        int nLevel = obj is RefObjChar character && RefTypeID.Is(obj.TypeID, 1, 1) ? character.Lvl : 0;
        if (nOrgObjID == 0 || nLevel < 1 || nLevel > SiegeSummonMaxLevel)
        {
            ServerCommonDiagnostics.AssertFail("LoadSiegeLvlSummonMonster " + summon.RefObjID);
            return false;
        }
        if (!_siegeLvlSummonMonsters.TryGetValue(nOrgObjID, out RefSiegeLvlSummonMonster?[]? levels))
        {
            levels = new RefSiegeLvlSummonMonster?[SiegeSummonMaxLevel];
            _siegeLvlSummonMonsters.Add(nOrgObjID, levels);
        }
        if (levels[nLevel - 1] is not null)
        {
            ServerCommonDiagnostics.AssertFail("LoadSiegeLvlSummonMonster level taken " + nLevel);
            return false;
        }
        levels[nLevel - 1] = summon;
        return true;
    }

    /// <summary>LoadSiegeFortressRewards (0x4a50b0): rows in service by FortressID.</summary>
    private bool LoadSiegeFortressReward(DBRecord record)
    {
        RefSiegeFortressReward reward = new();
        RefRowReader row = new(record);
        reward.Read(ref row);
        if (reward.Service != 0)
            _siegeFortressRewards.Add(reward.FortressID, reward);
        return true;
    }

    /// <summary>LoadSiegeUnique&lt;CRefSiegeBlessBuff&gt; (0x4a5170): rows in service by BlessID; a duplicate fails the build.</summary>
    private bool LoadSiegeBlessBuff(DBRecord record)
    {
        RefSiegeBlessBuff bless = new();
        RefRowReader row = new(record);
        return !bless.Read(ref row) || _siegeBlessBuffs.TryAdd(bless.BlessID, bless);
    }

    /// <summary>LoadSiegeUnique&lt;CRefSiegeDungeon&gt; (0x4a5250): rows in service by FortressID; a duplicate fails the build.</summary>
    private bool LoadSiegeDungeon(DBRecord record)
    {
        RefSiegeDungeon dungeon = new();
        RefRowReader row = new(record);
        return !dungeon.Read(ref row) || _siegeDungeons.TryAdd(dungeon.FortressID, dungeon);
    }

    /// <summary>LoadSiegeQuest (0x4a5330): rows in service by QuestType.</summary>
    private bool LoadSiegeQuest(DBRecord record)
    {
        RefSiegeQuest quest = new();
        RefRowReader row = new(record);
        if (quest.Read(ref row))
            _siegeQuests.Add(quest.QuestType, quest);
        return true;
    }

    /// <summary>LoadSiegeQuestReward (0x4a53e0): rows in service by QuestID.</summary>
    private bool LoadSiegeQuestReward(DBRecord record)
    {
        RefSiegeQuestReward reward = new();
        RefRowReader row = new(record);
        if (reward.Read(ref row))
            _siegeQuestRewards.Add(reward.QuestID, reward);
        return true;
    }
}
