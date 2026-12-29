using System.Globalization;
using System.Text;
using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Login;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items;

/// <summary>
/// The items a storage update adds to or removes from the player's inventory
/// (AQ_StorageUpdater::BuildAddItem / BuildDeleteItem, AsyncQuery_Storage.cpp:821-990) and what
/// the original writes after a new item got its ID64: its binding options and rent info
/// (Execute, AsyncQuery_Storage.cpp:1520-1660).
/// </summary>
public sealed partial class StorageUpdateJob
{
    /// <summary>The source file the stored procedure errors name (STORAGE_SOURCE_FILE).</summary>
    private const string SourceFile = @"D:\WORK2005\Source\SilkroadOnline\Server\SR_GameServer\AsyncQuery_Storage.cpp";

    private readonly List<string> _bindQueries = [];
    private readonly List<InstanceBindingOptionWithItem> _bindOptions = [];
    private readonly List<string> _rentQueries = [];

    // INIT_FAILED: "AQ_StorageUpdater::Init() Failed - Line: %d" (no '!').
    private static void LogInitFailed(int nLine) =>
        Diagnostics.Log(LogFlags.Fatal, $"AQ_StorageUpdater::Init() Failed - Line: {nLine}");

    /// <summary>
    /// AQ_StorageUpdater::BuildDeleteItem (AsyncQuery_Storage.cpp:821): the item of the source slot
    /// is already gone; _STRG_DEL_ITEM with the owner, the slot and the player's gold. The serial
    /// of the job is the update's. A slot of 0xFF, no owner or an item still in the slot is logged
    /// and asserted.
    /// </summary>
    private bool BuildDeleteItem(PlayerCharacter player, ItemStorage storage, long nOwnerID)
    {
        byte bySlot = Update.SrcSlot;
        int nLine;
        if (bySlot == 0xFF)
            nLine = 406;
        else if (nOwnerID == 0)
            nLine = 417;
        else if (storage[bySlot] != null)
            nLine = 427;
        else
        {
            _serial = Update.ItemSerial;
            _queries.Add(Format($"{{?=CALL _STRG_DEL_ITEM ({Update.Operation}, {nOwnerID},{Update.SrcSlot}, {player.Record.RemainGold})}}"));
            return true;
        }
        LogInitFailed(nLine);
        Diagnostics.AssertFail("AQ_StorageUpdater::BuildDeleteItem: line " + nLine);
        return false;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildAddItem (AsyncQuery_Storage.cpp:852): the item of the target slot
    /// (without an ID64 yet) becomes the job's new item: its plus is checked, then by its kind
    /// _STRG_ADD_SPECIALTY (a creator name of 1 .. 12 characters), _STRG_ADD_ALCHEMYSTONE,
    /// _STRG_ADD_ITEM_MAGIC (a 3/3/14/2 item, or equipment with magic parameters),
    /// _STRG_ADD_EXPENDABLE or _STRG_ADD_EQUIP_NORMAL. Its first two parameters return the ID64 and
    /// the serial.
    /// </summary>
    private bool BuildAddItem(PlayerCharacter player, ItemStorage storage)
    {
        InventoryItem? item = storage[Update.Slot];
        if (item == null)
            return AddItemFailed(460);
        if (CharID == 0)
            return AddItemFailed(467);
        CheckOptLevel(item, player);
        _newItem = item;
        if (item.IsGold)
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildAddItem: gold");
        _serial = item.Record.Serial64;
        if (item.ID64 != 0)
        {
            LogInitFailed(602);
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildAddItem: item in the database");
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
                // The creator name must have 1 .. 12 characters (an empty one wraps the unsigned test).
                if ((uint)(record.CreaterName.Length - 1) > 11)
                {
                    LogInitFailed(517);
                    return false;
                }
                sql = Format($"{{CALL _STRG_ADD_SPECIALTY (?, ?, {Update.Operation},{CharID},{Update.Slot},{nRefID},{record.Data}, '{record.CreaterName}')}}");
            }
            else if (IsAlchemyStone(item))
                sql = Format($"{{CALL _STRG_ADD_ALCHEMYSTONE (?, ?, {Update.Operation},{CharID}, {Update.Slot},{nRefID},{record.OptLevel},{record.Data})}}");
            else if (RefTypeID.Is(item.TypeID, 0, 3, 3, 14, 2))
            {
                if (!BuildAddItemMagic(item, out sql))
                    return false;
            }
            else
                sql = Format($"{{CALL _STRG_ADD_EXPENDABLE (?, ?, {Update.Operation},{CharID}, {Update.Slot},{nRefID},{record.Data})}}");
        }
        else if (item.IsEquip)
        {
            if (HasMagParam(item))
            {
                if (!BuildAddItemMagic(item, out sql))
                    return false;
            }
            else
                sql = Format($"{{CALL _STRG_ADD_EQUIP_NORMAL (?, ?, {Update.Operation},{CharID},{Update.Slot}, {nRefID},{record.OptLevel},{record.Variance},{record.Data})}}");
        }
        else
            return AddItemFailed(595);
        _queries.Add(sql);
        return true;
    }

    // LogFailure of BuildAddItem: INIT_FAILED, asserted.
    private static bool AddItemFailed(int nLine)
    {
        LogInitFailed(nLine);
        Diagnostics.AssertFail("AQ_StorageUpdater::BuildAddItem: line " + nLine);
        return false;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildAddItemMagic (AsyncQuery_Storage.cpp:966): _STRG_ADD_ITEM_MAGIC with
    /// the count and the twelve magic parameters (0 past the count); no parameters is logged.
    /// </summary>
    private bool BuildAddItemMagic(InventoryItem item, out string sql)
    {
        sql = string.Empty;
        byte byCount = item.GetMagParamNum();
        if (byCount == 0)
        {
            LogInitFailed(619);
            return false;
        }
        if (byCount > InstanceItem.MagParamCount)
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildAddItemMagic: count");
        InstanceItem record = item.Record;
        StringBuilder sb = new(Format($"{{CALL _STRG_ADD_ITEM_MAGIC (?, ?, {Update.Operation}, {CharID},{Update.Slot}, {record.RefItemID},{record.OptLevel},{record.Variance},{record.Data}, {byCount}"));
        AppendMagParams(sb, record, byCount);
        sb.Append(")}");
        sql = sb.ToString();
        return true;
    }

    /// <summary>AppendMagParams: ",&lt;value&gt;" for each of the twelve magic parameters, ",0" past the count.</summary>
    private static void AppendMagParams(StringBuilder sb, InstanceItem record, int nCount)
    {
        for (int i = 0; i < InstanceItem.MagParamCount; ++i)
        {
            if (i < nCount)
                sb.Append(',').Append(record.GetMagParam(i).ToString(CultureInfo.InvariantCulture));
            else
                sb.Append(",0");
        }
    }

    /// <summary>CGItemEquip::HasMagParam (vf300): MagParamNum is not 0 (above 12 is logged and asserted).</summary>
    private static bool HasMagParam(InventoryItem item) => item.GetMagParamNum() != 0;

    /// <summary>CGItem::IsAlchemyStone: an item of type 3/3/11/2 or 3/3/11/1.</summary>
    private static bool IsAlchemyStone(InventoryItem item) =>
        RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 2) || RefTypeID.Is(item.TypeID, 0, 3, 3, 11, 1);

    /// <summary>CheckOptLevel: a plus above 250 is logged, asserted and set to 250.</summary>
    private static void CheckOptLevel(InventoryItem item, PlayerCharacter player)
    {
        byte byOptLevel = item.Record.OptLevel;
        if (byOptLevel <= 0xFA)
            return;
        Diagnostics.Log(LogFlags.Fatal, $"Invalid Item!!! - Owner: {player.Name}, RefID: {item.Record.RefItemID}, OptLevel: {byOptLevel}");
        Diagnostics.AssertFail("CheckOptLevel: above 250");
        item.Record.OptLevel = 0xFA;
    }

    /// <summary>LogAddItemFailure: the log of an item that already has a database ID.</summary>
    private static void LogAddItemFailure(InventoryItem item, byte bySlot)
    {
        int nCount = item.IsExpendable ? item.Record.Data : 1;
        string name = item.Record.RefObj?.CodeName128 ?? string.Empty;
        Diagnostics.Log(LogFlags.Fatal,
            $"BuildQuery_AddItem():: TargetSlot: {bySlot}, ItemName: {name}, stock_count: {nCount}, CreaterName: {item.Record.CreaterName}");
    }

    /// <summary>AQ_StorageUpdater::NeedsBindingOptions: the operations 6, 17, 28 and 34.</summary>
    private bool NeedsBindingOptions => Update.Operation is 6 or 17 or 28 or 34;

    /// <summary>AQ_StorageUpdater::NeedsRentInfo: a split of operation 0, the operations 6, 14, 17, 21 and 28.</summary>
    private bool NeedsRentInfo => Update.Operation switch
    {
        0 => Update.Move == StorageUpdate.MoveType.Split,
        6 or 14 or 17 or 21 or 28 => true,
        _ => false,
    };

    /// <summary>
    /// The part of AQ_StorageUpdater::Execute after the new item got its ID64 (on the overlap
    /// task, as the original): equipment of <see cref="NeedsBindingOptions"/> gets the ID64 in its
    /// binding options and writes them (_Bind_Option_Manager); a rented item of
    /// <see cref="NeedsRentInfo"/> gets it in its rent info and writes it (_Rent_Info_Manager).
    /// The item is the one in the target slot of the holder's inventory.
    /// </summary>
    private bool AddItemExtras()
    {
        if (NeedsBindingOptions)
        {
            InventoryItem? item = HolderItem(1787, 1794);
            if (item == null)
                return false;
            if (item.IsEquip)
            {
                item.Record.SetBindingOptionsDBID(Result);
                if (BuildBindingOptions(item) && !DoWorkAddBindingOption())
                    return false;
            }
        }
        if (NeedsRentInfo)
        {
            InventoryItem? item = HolderItem(1839, 1846);
            if (item == null)
                return false;
            if (item.Record.GetRentType() != 0)
            {
                if (item.Record.SetRentItemDBID(Result) == 0)
                    return DoWorkFailed(1856);
                _rentQueries.Add(FormatRentInfo(item.Record));
                if (!ExecRentInfo(_db, _rentQueries[0], "AQ_StorageUpdater::DoWork_AddRentInfo", 1449))
                    return false;
            }
        }
        return true;
    }

    // The item of the target slot of the holder's inventory (m_pPC2, the player or a COS):
    // DOWORK_FAILED with the line of a missing holder / item.
    private InventoryItem? HolderItem(int nNoHolderLine, int nNoItemLine)
    {
        ItemStorage? inventory = Update.PC2 switch
        {
            PlayerCharacter holder => holder.Inventory,
            Objects.Cos.CosObject cos => cos.Inventory,
            _ => null,
        };
        if (inventory == null)
        {
            DoWorkFailed(nNoHolderLine);
            return null;
        }
        InventoryItem? item = inventory[Update.Slot];
        if (item == null)
            DoWorkFailed(nNoItemLine);
        return item;
    }

    // DOWORK_FAILED: "AQ_StorageUpdater::DoWork() Failed!! - Line: %d", asserted.
    private static bool DoWorkFailed(int nLine)
    {
        Diagnostics.Log(LogFlags.Fatal, $"AQ_StorageUpdater::DoWork() Failed!! - Line: {nLine}");
        Diagnostics.AssertFail("AQ_StorageUpdater::DoWork: line " + nLine);
        return false;
    }

    /// <summary>
    /// AQ_StorageUpdater::BuildBindingOptions: a _Bind_Option_Manager statement (mode 3) for each
    /// binding option of the types 1 and 2; false when there is none.
    /// </summary>
    private bool BuildBindingOptions(InventoryItem item)
    {
        for (byte byType = 1; byType < 3; ++byType)
        {
            var list = item.Record.FindBindingOptions(byType);
            if (list == null)
                continue;
            foreach (InstanceBindingOptionWithItem? option in list)
            {
                if (option == null)
                    continue;
                _bindQueries.Add(Format(
                    $"{{?=CALL _Bind_Option_Manager ({3}, {option.nItemDBID}, {option.bOptType}, ?, {option.nOptID}, {option.nOptLvl}, {option.nOptValue}, {option.nParam1}, {option.nParam2})}}"));
                _bindOptions.Add(option);
            }
        }
        return _bindQueries.Count != 0;
    }

    /// <summary>
    /// AQ_StorageUpdater::DoWorkAddBindingOption: each statement with the return value (int
    /// output) and the option's slot (tinyint in/out); an ODBC error or a negative return value is
    /// logged and fails the job.
    /// </summary>
    private bool DoWorkAddBindingOption()
    {
        for (int i = 0; i < _bindQueries.Count; ++i)
        {
            string sql = _bindQueries[i];
            DBParam[] parameters =
            [
                new() { Type = DBParamType.Integer, IOType = DBParamIO.Output },
                new() { Type = DBParamType.TinyInt, IOType = DBParamIO.InputOutput, Value = _bindOptions[i].nSlot },
            ];
            int nResult = _db.ExecuteWithParams(sql, parameters);
            if ((nResult & ~1) != 0)
            {
                Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
                return false;
            }
            int nValue = (int)parameters[0].Value;
            if (nValue < 0)
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"## Stored procedure Error({nValue}): {sql} ## {SourceFile} AQ_StorageUpdater::DoWork_AddBindingOption 1366");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// AQ_FormatRentInfo (AsyncQuery_Storage.cpp:210): _Rent_Info_Manager (mode 0) with the rent
    /// info of the record: the item, type, can-delete / can-recharge, the period, the meter rate
    /// time ('y-m-d h:m:s', no padding) and the packing state and time.
    /// </summary>
    public static string FormatRentInfo(InstanceItem record)
    {
        record.GetRentPeriod(out DBTimestamp first, out DBTimestamp second);
        DBTimestamp meter = record.GetRentMeterRateTime();
        record.GetRentPacking(out short nPackingState, out int nPackingTime);
        static string Time(DBTimestamp t) => string.Create(CultureInfo.InvariantCulture, $"{t.Year}-{t.Month}-{t.Day} {t.Hour}:{t.Minute}:{t.Second}");
        return Format(
            $"{{?=CALL _Rent_Info_Manager ({0}, {record.GetRentItemDBID()}, {record.GetRentType()}, {(ushort)record.GetRentCanDelete()}, {(ushort)record.GetRentCanRecharge()}, '{Time(first)}', '{Time(second)}', '{Time(meter)}', {(ushort)nPackingState}, {nPackingTime} )}}");
    }

    /// <summary>
    /// AQ_ExecRentInfo (AsyncQuery_Storage.cpp:240): the statement with an int output; an ODBC
    /// error or a negative value is logged and fails.
    /// </summary>
    public static bool ExecRentInfo(IShardQueries db, string sql, string function, int nLine)
    {
        DBParam[] parameters = [new() { Type = DBParamType.Integer, IOType = DBParamIO.Output }];
        int nResult = db.ExecuteWithParams(sql, parameters);
        if ((nResult & ~1) != 0)
        {
            Diagnostics.Log(LogFlags.Fatal, $"DB Query Error({nResult}): {sql}");
            return false;
        }
        int nValue = (int)parameters[0].Value;
        if (nValue < 0)
        {
            Diagnostics.Log(LogFlags.Warning, $"## Stored procedure Error({nValue}): {sql} ## {SourceFile} {function} {nLine}");
            return false;
        }
        return true;
    }
}
