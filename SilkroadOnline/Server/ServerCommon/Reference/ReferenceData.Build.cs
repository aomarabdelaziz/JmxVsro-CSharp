using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// The table builders: the switch of CRefInstanceGenerator::BuildFromTable (0x4ac550, s_apfnBuild
// of ReferenceData.cpp), the generic builders and FindRowInTable.
public sealed partial class ReferenceData
{
    // FindRowInTable of slots 0xC..0xE: the first row of each first-column key (built on first use).
    private readonly Dictionary<uint, DBRecord>?[] _rowIndexByID = new Dictionary<uint, DBRecord>?[3];

    /// <summary>
    /// The builder of one slot (s_apfnBuild). The slots the shard manager registers (s_aRefClimate
    /// + s_aRefMode1) are ported; any other slot builds nothing and succeeds (TODO: the C++ builder
    /// is named per slot).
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
                // TODO(mode 2, not registered by the shard manager): the builders of
                // ReferenceData.cpp s_apfnBuild that are not ported:
                //   0x00 BuildCopyVector<CRefLevel>, 0x06 AddRowUnique<CRefGachaNpcMap>,
                //   0x09 LoadMagicOptGroup, 0x0A AddRowUniqueStream<RefSetItemGroup>,
                //   0x11 BuildItemOptLevel (LoadByItemOptLevelTables), 0x14 AddRowUniqueStream<RefEventZoneRow>,
                //   0x15..0x26 / 0x5B BuildWithShopTables (nothing), 0x27 BuildShopTables (RefDataShop.cpp),
                //   0x28 BuildDropGold, 0x29 BuildDropOptLevelSel, 0x2A..0x33 BuildDropClassSel,
                //   0x34 BuildDropClassTables, 0x35 BuildDropItemGroup, 0x36 BuildMonsterAssignedItemRndDrop,
                //   0x38 BuildHive, 0x39 BuildKeyed<RefAISkill>, 0x3A BuildTactics, 0x3B LoadNest,
                //   0x40..0x45 LoadRankingActivity / LoadRankingContribution,
                //   0x46 AddRowUnique<CRefGachaCode>, 0x47 BuildGachaItemSet,
                //   0x49..0x52 the siege loaders (LoadSiegeByFortress, LoadSiegeVector, LoadSiegeLvlSummonMonster,
                //   LoadSiegeFortressRewards, LoadSiegeUnique, LoadSiegeQuest, LoadSiegeQuestReward),
                //   0x53 LoadIdBytePairsTable, 0x58 AddRowUniqueStream<RefDefaultQuestRow>,
                //   0x59 AddRowUniqueStream<RefOptionalTeleport>, 0x5C LoadGameWorldNPC,
                //   0x5D BuildKeyed<RefObjCharExtraSkill>, 0x5F BuildAlchemyMerit, 0x64 LoadQuestReward,
                //   0x65 BuildQuestRewardItems, 0x66 BuildEventReward, 0x67 BuildEventRewardItems,
                //   0x68 LoadCollectionBookTheme, 0x69 BuildCollectionBookItem,
                //   0x6A..0x7B BuildKeyed of the UI string / trigger / game world group tables.
                return true;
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
    /// (slot 3: the region ID its reader stored, slots 0xC..0xE: the first column; any other slot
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
            default:
                // TODO(slot 0x11): the ability row of the item option level tables.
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
    }
}
