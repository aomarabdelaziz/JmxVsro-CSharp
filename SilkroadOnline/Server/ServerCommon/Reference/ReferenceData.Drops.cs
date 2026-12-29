using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.Reference;

// The drop tables (RefDataDrop.cpp): slots 0x28..0x36, 0x56 (_RefMonster_AssignedItemDrop) and
// 0x57 (_RefCustomizingReservedItemDropForMonster).
public sealed partial class ReferenceData
{
    // The class draw map and class count of the slots 0x2A..0x33 (map 7 is never filled).
    private static readonly (byte Map, byte Count)[] s_dropClassSel =
    [
        (0, 36),    // 0x2A _RefDropClassSel_Equip
        (1, 36),    // 0x2B _RefDropClassSel_RareEquip
        (2, 7),     // 0x2C _RefDropClassSel_Recover
        (3, 14),    // 0x2D _RefDropClassSel_Cure
        (4, 6),     // 0x2E _RefDropClassSel_Ammo
        (5, 3),     // 0x2F _RefDropClassSel_Scroll
        (6, 2),     // 0x30 _RefDropClassSel_Reinforce
        (10, 12),   // 0x31 _RefDropClassSel_AlchemyTablet
        (8, 12),    // 0x32 _RefDropClassSel_AlchemyMagicStone
        (9, 12),    // 0x33 _RefDropClassSel_AlchemyATTRStone
    ];

    private readonly Dictionary<uint, List<RefDropItemGroupRow>> _dropItemGroups = [];
    private readonly List<RefMonsterAssignedItemRndDropEntry> _monsterAssignedItemRndDrops = [];

    /// <summary>m_mapDropItemGroup (slot 0x35): the rows of each group in table order.</summary>
    public IReadOnlyDictionary<uint, List<RefDropItemGroupRow>> DropItemGroups => _dropItemGroups;

    /// <summary>m_vecMonsterAssignedItemRndDrop (slot 0x36): every row in table order.</summary>
    public IReadOnlyList<RefMonsterAssignedItemRndDropEntry> MonsterAssignedItemRndDrops => _monsterAssignedItemRndDrops;

    /// <summary>CReferenceData::GetDropItemGroup: the rows of a group; null when unknown.</summary>
    public IReadOnlyList<RefDropItemGroupRow>? GetDropItemGroup(uint dwGroupID) => _dropItemGroups.GetValueOrDefault(dwGroupID);

    // RefData_AddRowRefDrop* (0x4d27e0, 0x4d2840, 0x4d2910): key 0 drops the row; a key that is
    // there asserts and fails the build.
    private static bool InsertDropUnique<T>(SortedDictionary<uint, T> map, T row, uint dwKey)
    {
        if (dwKey == 0)
            return true;
        if (!map.TryAdd(dwKey, row))
        {
            ServerCommonDiagnostics.AssertFail("RefDrop_InsertUnique duplicate " + dwKey);
            return false;
        }
        return true;
    }

    /// <summary>
    /// RefData_BuildRefDropGold (0x4cf5d0, slot 0x28), RefDropGold::Read (0x4961e0): the level
    /// (the key), the probability (* 100, truncated), GoldMin, GoldMax.
    /// </summary>
    private bool BuildDropGold(RefTableEntry table) => BuildDropRows(table, record =>
    {
        RefRowReader row = new(record);
        byte btLevel = row.ReadByte();
        float fProb = row.ReadSingle();
        RefDropGold gold = new()
        {
            Prob = unchecked((uint)(long)(fProb * 100.0)),
            GoldMin = row.ReadUInt32(),
            GoldMax = row.ReadUInt32(),
        };
        return InsertDropUnique(MagicOpt.DropGoldMap, gold, btLevel);
    });

    /// <summary>
    /// RefData_BuildRefDropOptLevelSel (0x4cf640, slot 0x29), RefDropOptLevelSel::Read (0x4962b0):
    /// the level column + 1 (the key, also stored), the probability (* 1000000), dw08.
    /// </summary>
    private bool BuildDropOptLevelSel(RefTableEntry table) => BuildDropRows(table, record =>
    {
        RefRowReader row = new(record);
        byte btLevel = row.ReadByte();
        float fProb = row.ReadSingle();
        RefDropOptLevelSel sel = new() { Dw08 = row.ReadUInt32() };
        sel.Level = unchecked((byte)(btLevel + 1));
        sel.Prob = unchecked((uint)(long)(fProb * 1000000.0));
        return InsertDropUnique(MagicOpt.DropOptLevelSelMap, sel, sel.Level);
    });

    /// <summary>
    /// RefData_BuildRefDropClassSel (0x4cf6b0, slots 0x2A..0x33), RefDropClassSel::Read (0x496360):
    /// the ID, then the probabilities of the classes; each one above 0.000001 is added to a float
    /// running total whose * 1000000 is the key of its class index (a key that is there asserts
    /// and keeps the first class).
    /// </summary>
    private bool BuildDropClassSel(RefTableEntry table, RefTableSlot slot)
    {
        (byte btMap, byte btCount) = s_dropClassSel[(int)slot - 0x2A];
        SortedDictionary<uint, SortedDictionary<uint, uint>> map = MagicOpt.DropClassSelMaps[btMap];
        return BuildDropRows(table, record =>
        {
            RefRowReader row = new(record);
            uint dwID = row.ReadUInt32();
            SortedDictionary<uint, uint> sel = [];
            float fTotal = 0.0f;
            for (uint i = 0; i < btCount; ++i)
            {
                float fProb = row.ReadSingle();
                if (fProb > 0.000001f)
                {
                    fTotal = fProb + fTotal;
                    uint dwKey = unchecked((uint)(long)(fTotal * 1000000.0));
                    if (!sel.TryAdd(dwKey, i))
                        ServerCommonDiagnostics.AssertFail("RefDropClassSel key " + dwKey);
                }
            }
            return InsertDropUnique(map, sel, dwID);
        });
    }

    /// <summary>
    /// CRefInstanceGenerator::BuildDropClassTables (0x51a050, slot 0x34): sizes the 22 drop classes,
    /// then adds every _RefDropItemAssign row (RefDropItemAssign::Read 0x4964a0) to the class of
    /// its item in the first group whose bit the row has. Always true.
    /// </summary>
    private bool BuildDropClassTables(RefTableEntry table)
    {
        MagicOpt.ResetDropClasses();
        foreach (DBRecord record in table.Rows)
        {
            RefRowReader row = new(record);
            int nGroupBits = row.ReadInt32();
            if (nGroupBits == 0)
                continue;
            int nRefObjID = row.ReadInt32();
            RefObjCommon? item = FindRefObj(nRefObjID);
            if (item == null)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000,
                    $"this item is to drop but can't find in _RefObjCommon. check it out its existance or service on/off [RefID: {nRefObjID}]");
                continue;
            }
            uint dwWeight = row.ReadUInt32();
            uint dwPercent = row.ReadUInt32();
            int nClass = row.ReadInt32();
            if (nClass < 0)
                nClass = (item as RefObjItem)?.ItemClass ?? 0;
            if (nClass <= 0)
                ServerCommonDiagnostics.AssertFail("RefDropItemAssign class " + nClass);
            --nClass;
            RefDropItemAssign assign = new() { Item = item, Weight = dwWeight, Dw08 = dwPercent, Dw0C = row.ReadUInt32() };
            if (nClass < 0)
            {
                ServerCommonDiagnostics.AssertFail("BuildDropClassTables class");
                continue;
            }

            int nGroup;
            for (nGroup = 0; nGroup < RefMagicOptTables.DropGroupCount; ++nGroup)
            {
                if (((nGroupBits >> nGroup) & 1) == 0)
                    continue;
                int nDropClass = RefMagicOptTables.GetDropClass(item);
                if (nDropClass >= 0)
                {
                    if (nClass >= RefMagicOptTables.GetDropClassIndexCount(nDropClass))
                    {
                        ServerCommonDiagnostics.AssertFail("BuildDropClassTables class index " + nClass);
                        break;
                    }
                    MagicOpt.DropClassSlots[nGroup * RefMagicOptTables.DropClassPerGroup + nDropClass].AddItem(nClass, assign);
                    break;
                }
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"unknown item of drop assign table!!! [RefID: {item.ID}]");
                ServerCommonDiagnostics.AssertFail("BuildDropClassTables unknown item");
            }
            if (nGroup == RefMagicOptTables.DropGroupCount)
            {
                ServerCommonDiagnostics.LogPrintf(0x2000000, $"can't find bound item drop group!!! [RefID: {item.ID}]");
                ServerCommonDiagnostics.AssertFail("BuildDropClassTables group");
            }
        }
        return true;
    }

    /// <summary>
    /// RefData_BuildRefDropItemGroup (0x4d0290, slot 0x35) → LoadDropItemGroup (0x4a5a20): the rows
    /// of a group in table order. RefDropItemGroup::Read (0x4925e0) reads every column, then
    /// drops a row out of service; an unknown item or magic option group (a message) or an ID
    /// of 0 fails the build.
    /// </summary>
    private bool BuildDropItemGroup(RefTableEntry table) => BuildDropRows(table, record =>
    {
        RefRowReader row = new(record);
        byte btService = row.ReadByte();
        RefDropItemGroupRow group = new()
        {
            ID = row.ReadUInt32(),
            CodeName = row.ReadString(),
            RefItemID = row.ReadUInt32(),
            SelectRatio = row.ReadSingle(),
            RefMagicGroupID = row.ReadUInt32(),
        };
        if (btService == 0)
            return true;
        if (FindRefObj(unchecked((int)group.RefItemID)) == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can`t find Item({unchecked((int)group.RefItemID)}) within _RefObjItem Table");
            ServerCommonDiagnostics.AssertFail("RefDropItemGroup::Read item");
            return false;
        }
        if (group.RefMagicGroupID != 0 && !HasMagicOptGroup(group.RefMagicGroupID))
        {
            ServerCommonDiagnostics.MessageBox($"Can`t find MagicOptGroup(ID:{unchecked((int)group.RefMagicGroupID)}) within _RefMagicOptGroup table");
            ServerCommonDiagnostics.AssertFail("RefDropItemGroup::Read magic group");
            return false;
        }
        if (group.ID == 0)
            return false;
        if (!_dropItemGroups.TryGetValue(group.ID, out List<RefDropItemGroupRow>? rows))
        {
            rows = [];
            _dropItemGroups.Add(group.ID, rows);
        }
        rows.Add(group);
        return true;
    });

    /// <summary>
    /// RefData_BuildRefMonster_AssignedItemRndDrop (0x4d0300, slot 0x36) → LoadMonsterAssignedItemRndDrop
    /// (0x4a58e0): RefMonsterAssignedItemRndDrop::Read (0x4927a0) reads every column, then drops a
    /// row out of service; an unknown monster, a minimum above the maximum or an unknown item
    /// group (a message) fails the build, so does a monster that is no character. The entry goes
    /// to the monster and to the list.
    /// </summary>
    private bool BuildMonsterAssignedItemRndDrop(RefTableEntry table) => BuildDropRows(table, record =>
    {
        RefRowReader row = new(record);
        byte btService = row.ReadByte();
        RefMonsterAssignedItemRndDropEntry e = new()
        {
            MonsterID = row.ReadUInt32(),
            ItemGroupID = row.ReadUInt32(),
            Str04 = row.ReadString(),
            B20 = row.ReadByte(),
            DropAmountMin = row.ReadByte(),
            DropAmountMax = row.ReadByte(),
            F24 = row.ReadSingle(),
            Dw28 = row.ReadUInt32(),
            Dw2C = row.ReadUInt32(),
        };
        if (btService == 0)
            return true;
        RefObjCommon? monster = FindRefObj(unchecked((int)e.MonsterID));
        if (monster == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find Monster({unchecked((int)e.MonsterID)}) within _RefObjCommon Table");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemRndDrop::Read monster");
            return false;
        }
        if (e.DropAmountMin > e.DropAmountMax)
        {
            ServerCommonDiagnostics.MessageBox($"Drop amount min value[{e.DropAmountMin}] is bigger than Drop amount max value[{e.DropAmountMax}].");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemRndDrop::Read amount");
            return false;
        }
        if (GetDropItemGroup(e.ItemGroupID) == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find ItemGroupID({unchecked((int)e.ItemGroupID)}) within _RefMonster_AssignedItemRndDrop Table");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemRndDrop::Read group");
            return false;
        }
        if (e.MonsterID == 0)
            return false;
        if (monster is not RefObjChar character || !RefTypeID.Is(monster.TypeID, 1, 1))
        {
            ServerCommonDiagnostics.AssertFail("LoadMonsterAssignedItemRndDrop no character");
            return false;
        }
        character.AddAssignedItemRndDrop(e);
        _monsterAssignedItemRndDrops.Add(e);
        return true;
    });

    /// <summary>
    /// RefDrop_BuildRows (RefData_BuildRef&lt;Table&gt;): false for an empty table; a row that fails
    /// asserts and stops the build.
    /// </summary>
    private static bool BuildDropRows(RefTableEntry table, Func<DBRecord, bool> addRow)
    {
        if (table.Rows.Count == 0)
            return false;
        foreach (DBRecord record in table.Rows)
        {
            if (!addRow(record))
            {
                ServerCommonDiagnostics.AssertFail("RefDrop_BuildRows " + table.TableName);
                return false;
            }
        }
        return true;
    }

    /// <summary>RefData_BuildRefMonster_AssignedItemDrop (0x4d0160, slot 0x56).</summary>
    private bool BuildMonsterAssignedItemDrop(RefTableEntry table) => BuildDropRows(table, LoadMonsterAssignedItemDrop);

    /// <summary>
    /// CRefInstanceGenerator::LoadMonsterAssignedItemDrop (0x4a5690): the entry goes to the monster
    /// (a character, 1/x); a rejected row (monster 0) or another object asserts and fails the build.
    /// </summary>
    private bool LoadMonsterAssignedItemDrop(DBRecord record)
    {
        RefMonsterAssignedItemDropEntry entry = new();
        RefRowReader row = new(record);
        uint dwMonsterID = ReadMonsterAssignedItemDrop(ref row, entry);
        RefObjCommon? monster = FindRefObj(unchecked((int)dwMonsterID));
        if (monster is not RefObjChar ch || !RefTypeID.Is(monster.TypeID, 1, 1))
        {
            ServerCommonDiagnostics.AssertFail("LoadMonsterAssignedItemDrop " + dwMonsterID);
            return false;
        }
        ch.AddAssignedItemDrop(entry);
        return true;
    }

    /// <summary>
    /// RefMonsterAssignedItemDrop::Read (0x491eb0): the monster; 0 for an unknown item or monster, a
    /// magic option the item does not allow, is not known or whose value is out of range, or a rent
    /// code name that is unknown or belongs to another item (all with a message box). The table
    /// has no Service column.
    /// </summary>
    private uint ReadMonsterAssignedItemDrop(ref RefRowReader row, RefMonsterAssignedItemDropEntry e)
    {
        e.RefMonsterID = row.ReadUInt32();
        e.RefItemID = row.ReadUInt32();
        e.DropGroupType = row.ReadByte();
        e.OptLevel = row.ReadByte();
        e.DropAmountMin = row.ReadByte();
        e.DropAmountMax = row.ReadByte();
        e.DropRatio = row.ReadSingle();
        RefObjCommon? item = FindRefObj(unchecked((int)e.RefItemID));
        if (item == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find Item({unchecked((int)e.RefItemID)}) within _RefObjCommon Table");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemDrop::Read item");
            return 0;
        }
        if (FindRefObj(unchecked((int)e.RefMonsterID)) == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find Monster({unchecked((int)e.RefMonsterID)}) within _RefObjCommon Table");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemDrop::Read monster");
            return 0;
        }
        for (int i = 0; i < 9; ++i)
        {
            ushort wMagicOptID = row.ReadUInt16();
            uint dwValue = row.ReadUInt32();
            if (wMagicOptID == 0)
                continue;
            if (!MagicOpt.IsMagicOptEntryAllowed(item, wMagicOptID))
            {
                ServerCommonDiagnostics.MessageBox(
                    $"error data that is a magicoption value. [ItemCode: {unchecked((int)e.RefItemID)}, MagicOptionID: {wMagicOptID}]");
                ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1425): FALSE");
                return 0;
            }
            RefMagicOptLevel? level = MagicOpt.FindMagicOptLevelEntry(wMagicOptID);
            if (level == null)
            {
                ServerCommonDiagnostics.MessageBox($"can't find {wMagicOptID} from MagOptEachLevel at checking _RefMonster_AssignedItemDrop");
                return 0;
            }
            if (level.Group == null || !level.Group.IsValueInRange(dwValue, level.MLevel))
            {
                ServerCommonDiagnostics.MessageBox($"({item.CodeName128}) error data out of range to MagicoptionValue");
                ServerCommonDiagnostics.AssertFail("ReferenceData.cpp(1460): FALSE");
                return 0;
            }
            e.AddMagicOpt(wMagicOptID, dwValue);
        }
        string strRentCodeName = row.ReadString();
        if (strRentCodeName == RefText.Unused)
        {
            e.RentItem = null;
            return e.RefMonsterID;
        }
        RefRentItem? rent = FindRentItem(strRentCodeName);
        if (rent == null)
        {
            ServerCommonDiagnostics.MessageBox($"Can't find RentTime({strRentCodeName}) within _RefRentItem");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemDrop::Read rent");
            return 0;
        }
        if (e.RefItemID != rent.RefItemID)
        {
            ServerCommonDiagnostics.MessageBox(
                $"Data input Miss!(MonsterID:{unchecked((int)e.RefMonsterID)},AssingItem:{unchecked((int)e.RefItemID)}, RentCodeName:{strRentCodeName})");
            ServerCommonDiagnostics.AssertFail("RefMonsterAssignedItemDrop::Read rent item");
            return 0;
        }
        e.RentItem = rent;
        return e.RefMonsterID;
    }

    /// <summary>RefData_BuildRefCustomizingReservedItemDropForMonster (0x4d01c0, slot 0x57).</summary>
    private bool BuildCustomizingReservedItemDrop(RefTableEntry table) => BuildDropRows(table, LoadCustomizingReservedItemDrop);

    /// <summary>
    /// CRefInstanceGenerator::LoadCustomizingReservedItemDrop (0x4a57d0): the entry goes to the
    /// vector of its group of the object (a character, 1/x); an unknown object, a group outside
    /// 0..15, b00 of 9 or more or dw04 above 4 asserts and fails the build.
    /// </summary>
    private bool LoadCustomizingReservedItemDrop(DBRecord record)
    {
        RefCustomizingReservedItemDropEntry e = new();
        RefRowReader row = new(record);
        // RefCustomizingReservedItemDrop::Read (0x492a10): a group outside 0..15 shows a box and
        // the five values are not read.
        e.RefCommonID = row.ReadUInt32();
        e.B00 = row.ReadByte();
        e.Dw04 = row.ReadUInt32();
        e.GroupID = row.ReadByte();
        uint dwRefObjID;
        if (e.GroupID >= RefObjChar.CustomizingDropGroupCount)
        {
            ServerCommonDiagnostics.MessageBox(
                $"error data that is a CustomizingReservedItemDrop Group value. [RefCommonID: {unchecked((int)e.RefCommonID)}, GroupID: {e.GroupID}]");
            dwRefObjID = uint.MaxValue;
        }
        else
        {
            for (int i = 0; i < 5; ++i)
                e.ValueArray[i] = row.ReadUInt32();
            dwRefObjID = e.RefCommonID;
        }
        RefObjCommon? refObj = e.GroupID < RefObjChar.CustomizingDropGroupCount ? FindRefObj(unchecked((int)dwRefObjID)) : null;
        if (refObj is RefObjChar ch && RefTypeID.Is(refObj.TypeID, 1, 1) && e.B00 < 9 && unchecked((int)e.Dw04) <= 4)
        {
            ch.AddCustomizingDrop(e);
            return true;
        }
        ServerCommonDiagnostics.AssertFail("LoadCustomizingReservedItemDrop " + e.RefCommonID);
        return false;
    }
}
