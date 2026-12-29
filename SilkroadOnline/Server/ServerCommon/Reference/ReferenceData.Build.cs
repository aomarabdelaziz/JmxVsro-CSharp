using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The table builders: the switch of CRefInstanceGenerator::BuildFromTable (0x4ac550, s_apfnBuild
// of ReferenceData.cpp), the generic builders and FindRowInTable.
public sealed partial class ReferenceData
{
    // FindRowInTable of slots 0xC..0xE: the first row of each first-column key (built on first use).
    private readonly Dictionary<uint, DBRecord>?[] _rowIndexByID = new Dictionary<uint, DBRecord>?[3];

    /// <summary>
    /// The builder of one slot (s_apfnBuild of ReferenceData.cpp): the slots the shard manager
    /// registers (s_aRefClimate + s_aRefMode1) here, the game server's others in
    /// <see cref="BuildMode2Slot"/>.
    /// </summary>
    private bool BuildSlot(RefTableEntry table, RefTableSlot slot)
    {
        switch (slot)
        {
            case RefTableSlot.Climate:
                return BuildLoaded(table, LoadClimate);
            case RefTableSlot.RegionBindAssocServer:
                return BuildRegionBindAssocServer(table);
            case RefTableSlot.Region:
                return BuildRegion(table);
            case RefTableSlot.SkillMastery:
                return BuildRefSkillMastery(table);
            case RefTableSlot.Skill:
                return BuildRefSkill(table);
            case RefTableSlot.MagicOpt:
                return BuildMagicOpt(table);
            case RefTableSlot.MagicOptAssign:
                return BuildMagicOptAssign(table);
            case RefTableSlot.ObjCommon:
                return BuildRefObjCommon(table);
            case RefTableSlot.ObjItem:
            case RefTableSlot.ObjChar:
            case RefTableSlot.ObjStruct:
            case RefTableSlot.MagicOptByItemOptLevel:
            case RefTableSlot.SkillByItemOptLevel:
                // BuildPending: slot 0xB reads 0xC..0xE, slot 0x11 reads 0xF / 0x10.
                return true;
            case RefTableSlot.Teleport:
                return BuildTeleport(table);
            case RefTableSlot.TeleLink:
                return BuildTeleLink(table);
            case RefTableSlot.CharGenData:
                return BuildRefCharGenData(table);
            case RefTableSlot.Quest:
                return BuildLoaded(table, LoadQuest);
            case RefTableSlot.GameWorld:
                return BuildGameWorld(table);
            case RefTableSlot.InstanceWorldRegion:
                return BuildInstanceWorldRegion(table);
            case RefTableSlot.InstanceWorldStartPos:
                return BuildInstanceWorldStartPos(table);
            case RefTableSlot.SiegeFortress:
                return BuildLoaded(table, LoadSiegeFortress);
            case RefTableSlot.Event:
                return BuildLoaded(table, LoadEvent);
            case RefTableSlot.RentItem:
                return BuildLoaded(table, LoadRentItem);
            case RefTableSlot.Monster_AssignedItemDrop:
                return BuildMonsterAssignedItemDrop(table);
            case RefTableSlot.CustomizingReservedItemDropForMonster:
                return BuildCustomizingReservedItemDrop(table);
            case RefTableSlot.ShardContentConfig:
                return BuildShardContentConfig(table);
            case RefTableSlot.GameWorldConfig:
                return BuildGameWorldConfig(table);
            case RefTableSlot.ServerEvent:
                return BuildLoaded(table, LoadServerEvent);
            case RefTableSlot.ServerEventReward:
            case RefTableSlot.ServerEventReward_ExpUPForPlayers:
            case RefTableSlot.ServerEventReward_SpawnMonster:
                return BuildServerEventReward(table, slot);
            default:
                return BuildMode2Slot(table, slot);
        }
    }

    /// <summary>The builders of the slots only the game server registers (s_aRefAll, mode 2).</summary>
    private bool BuildMode2Slot(RefTableEntry table, RefTableSlot slot)
    {
        if (TryBuildTriggerSlot(table, slot, out bool bTriggerResult))
            return bTriggerResult;
        switch (slot)
        {
            case RefTableSlot.Level:
                return BuildLevel(table);
            case RefTableSlot.GachaNpcMap:
                return BuildLoaded(table, LoadGachaNpcMap);
            case RefTableSlot.MagicOptGroup:
                return BuildLoaded(table, LoadMagicOptGroup);
            case RefTableSlot.SetItemGroup:
                return BuildLoaded(table, LoadSetItemGroup);
            case RefTableSlot.AbilityByItemOptLevel:
                return BuildItemOptLevel();
            case RefTableSlot.EventZone:
                return BuildLoaded(table, LoadEventZone);
            case >= RefTableSlot.MappingShopWithTab and <= RefTableSlot.ShopTab:
            case RefTableSlot.ShopItemStockPeriod:
                // BuildWithShopTables: slot 0x27 builds them all.
                return true;
            case RefTableSlot.Shop:
                return BuildShopTables();
            case RefTableSlot.DropGold:
                return BuildDropGold(table);
            case RefTableSlot.DropOptLevelSel:
                return BuildDropOptLevelSel(table);
            case >= RefTableSlot.DropClassSel_Equip and <= RefTableSlot.DropClassSel_AlchemyATTRStone:
                return BuildDropClassSel(table, slot);
            case RefTableSlot.DropItemAssign:
                return BuildDropClassTables(table);
            case RefTableSlot.DropItemGroup:
                return BuildDropItemGroup(table);
            case RefTableSlot.Monster_AssignedItemRndDrop:
                return BuildMonsterAssignedItemRndDrop(table);
            case RefTableSlot.Hive:
                return BuildHive(table);
            case RefTableSlot.AISkill:
                return BuildAISkill(table);
            case RefTableSlot.Tactics:
                return BuildTactics(table);
            case RefTableSlot.Nest:
                return LoadNest(table);
            case RefTableSlot.RankingTraderActivity:
            case RefTableSlot.RankingRobberActivity:
            case RefTableSlot.RankingHunterActivity:
                return LoadRankingActivity(table, slot);
            case RefTableSlot.RankingTraderContribution:
            case RefTableSlot.RankingRobberContribution:
            case RefTableSlot.RankingHunterContribution:
                return LoadRankingContribution(table, slot);
            case RefTableSlot.GachaCode:
                return BuildLoaded(table, LoadGachaCode);
            case RefTableSlot.GachaItemSet:
                return BuildGachaItemSet(table);
            case RefTableSlot.SiegeFortressGuard:
                return BuildLoaded(table, LoadSiegeFortressGuard);
            case RefTableSlot.SiegeFortressItemForge:
                return BuildLoaded(table, LoadSiegeFortressItemForge);
            case RefTableSlot.SiegeFortressBattleRank:
                return BuildLoaded(table, LoadSiegeFortressBattleRank);
            case RefTableSlot.SiegeStructUpgrade:
                return BuildLoaded(table, LoadSiegeStructUpgrade);
            case RefTableSlot.SiegeLvlSummonMonster:
                return BuildLoaded(table, LoadSiegeLvlSummonMonster);
            case RefTableSlot.SiegeFortressRewards:
                return BuildLoaded(table, LoadSiegeFortressReward);
            case RefTableSlot.SiegeBlessBuff:
                return BuildLoaded(table, LoadSiegeBlessBuff);
            case RefTableSlot.SiegeDungeon:
                return BuildLoaded(table, LoadSiegeDungeon);
            case RefTableSlot.SiegeQuest:
                return BuildLoaded(table, LoadSiegeQuest);
            case RefTableSlot.SiegeQuestReward:
                return BuildLoaded(table, LoadSiegeQuestReward);
            case RefTableSlot.HWANLevel:
                return BuildLoaded(table, LoadHwanLevel);
            case RefTableSlot.DefaultQuest:
                return BuildLoaded(table, LoadDefaultQuest);
            case RefTableSlot.OptionalTeleport:
                return BuildLoaded(table, LoadOptionalTeleport);
            case RefTableSlot.GameWorldNPC:
                return BuildLoaded(table, LoadGameWorldNpc);
            case RefTableSlot.ObjCharExtraSkill:
                return BuildObjCharExtraSkill(table);
            case RefTableSlot.AlchemyMerit:
                return BuildAlchemyMerit(table);
            case RefTableSlot.QuestReward:
                return BuildLoaded(table, LoadQuestReward);
            case RefTableSlot.QuestRewardItems:
                return BuildQuestRewardItems(table);
            case RefTableSlot.EventReward:
                return BuildEventReward(table);
            case RefTableSlot.EventRewardItems:
                return BuildEventRewardItems(table);
            case RefTableSlot.CollectionBook_Theme:
                return BuildLoaded(table, LoadCollectionBookTheme);
            case RefTableSlot.CollectionBook_Item:
                return BuildCollectionBookItem(table);
            default:
                ServerCommonDiagnostics.AssertFail("BuildFromTable: no builder for slot " + slot);
                return false;
        }
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildLoaded (RefData_BuildRef&lt;Table&gt;, e.g. 0x4cfc70): false for an
    /// empty table; a row the loader fails asserts and stops the build.
    /// </summary>
    private static bool BuildLoaded(RefTableEntry table, Func<DBRecord, bool> load)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord row in table.Rows)
        {
            if (!load(row))
            {
                ServerCommonDiagnostics.AssertFail("BuildLoaded " + table.TableName);
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// CRefInstanceGenerator::InsertUnique (RefData_AddRow&lt;Table&gt;, e.g. 0x4d2ad0): a row with key 0
    /// is dropped (true); a key that is already in the map drops the row, asserts and fails.
    /// </summary>
    private static bool InsertUnique<TKey, T>(IDictionary<TKey, T> map, T row, TKey key) where TKey : notnull
    {
        if (EqualityComparer<TKey>.Default.Equals(key, default!))
            return true;
        if (map.ContainsKey(key))
        {
            ServerCommonDiagnostics.AssertFail("InsertUnique duplicate " + key);
            return false;
        }
        map.Add(key, row);
        return true;
    }

    /// <summary>
    /// CReferenceData::FindRowInTable (0x4a9830): the row of a registered table with this key
    /// (slot 3: the region ID its reader stored, slots 0xC..0xE: the first column, slot 0x11: the
    /// ability ID its reader stored; any other slot
    /// asserts). Null when there is none, or outside <see cref="BuildAllTables"/> (asserts).
    /// </summary>
    internal DBRecord? FindRowInTable(int nSlot, uint dwKey)
    {
        IReadOnlyList<RefTableEntry?>? tables = _tables;
        if (tables == null || nSlot < 0 || nSlot >= tables.Count || tables[nSlot] == null)
        {
            ServerCommonDiagnostics.AssertFail("FindRowInTable slot " + nSlot);
            return null;
        }
        switch (nSlot)
        {
            case 3:
                return _regionRows.TryGetValue(dwKey, out (DBRecord Row, int Position) region) ? region.Row : null;
            case 12:
            case 13:
            case 14:
            {
                Dictionary<uint, DBRecord>? index = _rowIndexByID[nSlot - 12];
                if (index == null)
                {
                    index = [];
                    foreach (DBRecord row in tables[nSlot]!.Rows)
                    {
                        if (row.CellCount == 0)
                        {
                            ServerCommonDiagnostics.AssertFail("FindRowInTable empty row");
                            continue;
                        }
                        index.TryAdd(unchecked((uint)row.Cell(0).Int), row);
                    }
                    _rowIndexByID[nSlot - 12] = index;
                }
                return index.GetValueOrDefault(dwKey);
            }
            case 17:
                return _abilityRowsByStoredID.GetValueOrDefault(dwKey);
            default:
                ServerCommonDiagnostics.AssertFail("FindRowInTable slot " + nSlot);
                return null;
        }
    }

    /// <summary>CRefInstanceGenerator::FindRowInTableByID: <see cref="FindRowInTable"/> with an int key.</summary>
    internal DBRecord? FindRowInTableByID(int nSlot, int nID) => FindRowInTable(nSlot, unchecked((uint)nID));

    /// <summary>Drops the row indexes of the build (the entries go back to their tables after it).</summary>
    private void ClearBuildState()
    {
        _tables = null;
        Array.Clear(_rowIndexByID);
        _regionRows.Clear();
        _abilityRowsByStoredID.Clear();
    }
}
