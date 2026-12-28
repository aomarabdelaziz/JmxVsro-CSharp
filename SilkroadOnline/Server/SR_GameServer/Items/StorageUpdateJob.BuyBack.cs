using System.Text;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

// The statement of a buy back (operation 34, AsyncQuery_Storage.cpp:1177 BuildRestoreSoldItem).
public sealed partial class StorageUpdateJob
{
    /// <summary>
    /// AQ_StorageUpdater::BuildRestoreSoldItem (AsyncQuery_Storage.cpp:1177): the item of the
    /// target slot (none: line 1138; no CharID: 1145; already in the database: 1289) becomes the
    /// job's new item; its plus is checked, then by its kind _STRG_RESTORE_SOLDITEM_SPECIALTY (a
    /// creator name of 1 .. 12 characters, else 1190), _ALCHEMYSTONE, _ITEM_MAGIC (a 3/3/14/2
    /// item, or equipment with magic parameters), _EXPENDABLE or _EQUIP_NORMAL (anything else:
    /// 1282), each with the gold of the player after the payment.
    /// </summary>
    /// <remarks>
    /// The old item number of _EQUIP_NORMAL and _ITEM_MAGIC goes out as 0: the GS-222 fix of the
    /// C++ source (the original passed the sold item's number, m_nValue).
    /// </remarks>
    private bool BuildRestoreSoldItem(PlayerCharacter player, ItemStorage storage, uint dwCharID)
    {
        InventoryItem? item = storage[Update.Slot];
        if (item == null)
            return AddItemFailed(1138);
        if (dwCharID == 0)
            return AddItemFailed(1145);
        CheckOptLevel(item, player);
        _newItem = item;
        if (item.IsGold)
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildRestoreSoldItem: gold");
        long nGold = player.Record.RemainGold;
        _serial = item.Record.Serial64;
        if (item.ID64 != 0)
        {
            LogInitFailed(1289);
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildRestoreSoldItem: item in the database");
            LogAddItemFailure(item, Update.Slot);
            return false;
        }
        InstanceItem record = item.Record;
        int nRefID = record.RefItemID;
        string sql;
        if (item.IsExpendable || RefTypeID.Is(item.TypeID, 0, 3, 2))
        {
            if (item.IsSpecialty)
            {
                if ((uint)(record.CreaterName.Length - 1) > 11)
                {
                    LogInitFailed(1190);
                    return false;
                }
                sql = Format($"{{CALL _STRG_RESTORE_SOLDITEM_SPECIALTY (?, ?, {Update.Operation},{dwCharID},{Update.Slot},{nRefID},{record.Data},{nGold}, '{record.CreaterName}')}}");
            }
            else if (IsAlchemyStone(item))
                sql = Format($"{{CALL _STRG_RESTORE_SOLDITEM_ALCHEMYSTONE (?, ?, {Update.Operation},{dwCharID}, {Update.Slot},{nRefID},{record.OptLevel},{record.Data}, {nGold})}}");
            else if (RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 2))
            {
                if (!BuildRestoreSoldItemMagic(item, dwCharID, nGold, out sql))
                    return false;
            }
            else
                sql = Format($"{{CALL _STRG_RESTORE_SOLDITEM_EXPENDABLE (?, ?, {Update.Operation},{dwCharID}, {Update.Slot},{nRefID},{record.Data}, {nGold})}}");
        }
        else if (item.IsEquip)
        {
            if (HasMagParam(item))
            {
                if (!BuildRestoreSoldItemMagic(item, dwCharID, nGold, out sql))
                    return false;
            }
            else
                sql = Format($"{{CALL _STRG_RESTORE_SOLDITEM_EQUIP_NORMAL ({0L}, ?, ?, {Update.Operation},{dwCharID},{Update.Slot}, {nRefID},{record.OptLevel},{record.Variance},{record.Data}, {nGold})}}");
        }
        else
            return AddItemFailed(1282);
        _queries.Add(sql);
        return true;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildRestoreSoldItemMagic (AsyncQuery_Storage.cpp:1294):
    /// _STRG_RESTORE_SOLDITEM_ITEM_MAGIC with the old number 0 (GS-222), the count, the twelve
    /// magic parameters and the gold; no parameters logs line 1057.
    /// </summary>
    private bool BuildRestoreSoldItemMagic(InventoryItem item, uint dwCharID, long nGold, out string sql)
    {
        sql = string.Empty;
        byte byCount = item.GetMagParamNum();
        if (byCount == 0)
        {
            LogInitFailed(1057);
            return false;
        }
        if (byCount > InstanceItem.MagParamCount)
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildRestoreSoldItemMagic: count");
        InstanceItem record = item.Record;
        StringBuilder sb = new(Format($"{{CALL _STRG_RESTORE_SOLDITEM_ITEM_MAGIC ({0L}, ?, ?, {Update.Operation}, {dwCharID},{Update.Slot}, {record.RefItemID},{record.OptLevel},{record.Variance},{record.Data}, {byCount}"));
        AppendMagParams(sb, record, byCount);
        sb.Append(',').Append(Format($"{nGold}")).Append(")}");
        sql = sb.ToString();
        return true;
    }
}
