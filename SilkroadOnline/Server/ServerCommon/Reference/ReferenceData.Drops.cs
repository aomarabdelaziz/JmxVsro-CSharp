using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Db;
using OpenVSRO.ServerCommon.Util;

namespace OpenVSRO.ServerCommon.Reference;

// Slots 0x56 (_RefMonster_AssignedItemDrop) and 0x57 (_RefCustomizingReservedItemDropForMonster):
// RefDataDrop.cpp. The other drop tables are mode 2 (see BuildSlot).
public sealed partial class ReferenceData
{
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
