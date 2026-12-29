using System.Globalization;
using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// The item log of <see cref="LogBuilder"/> (CLogBuilder::LogItem / LogStorageUpdate /
/// FillItemLog, Transaction.cpp:1041-2062): an item row filled from the update or the call and
/// posted to the fourth overlap task.
/// </summary>
/// <remarks>
/// FillItemLog switches over about 170 log operations. The ones the ported storage operations
/// make are here (10 .. 16, 20 .. 23, 30 .. 35, 40, 41, 42, 73, 114, 117 .. 120, 146, 147 and the
/// trade, alchemy and COS ones); each feature adds its own cases with its storage operations. An operation without its case is logged once ("Not ported yet") and
/// writes no row, where the original would write a row with only the common fields.
/// </remarks>
public sealed partial class LogBuilder
{
    private readonly HashSet<byte> _notPortedItemOps = [];
    // s_apszRemainTokenFormat (Transaction.cpp:178): "Remain <name> : %d ==> %d" of the token kinds 6 .. 10.
    private static readonly string[] s_remainTokenNames = ["TokenBrass", "TokenSteel", "TokenSilver", "TokenGold", "TokenMedal"];

    /// <summary>
    /// CMainProcess::PostJobToTask to m_apOverlapTask[3]: posts an item row's job; false without the
    /// task. Null: nothing is posted.
    /// </summary>
    public Func<LogWriteJob, bool>? ItemPoster { get; set; }
    /// <summary>The reference data (the magic options of the item texts); null: the texts leave the magic parameters out.</summary>
    public ReferenceData? RefData { get; set; }
    /// <summary>CGame::FindObjectByID: the object of a game ID (the owner of a storage).</summary>
    public Func<uint, GameObject?>? FindObject { get; set; }

    /// <summary>
    /// CLogBuilder::LogItem: an item row of the player <paramref name="player"/> (nothing for no
    /// player): no storage (0xFF), the operation, slots and values of the call, then FillItemLog
    /// (an exception writes the row with "could not write by exception").
    /// </summary>
    public void LogItem(PlayerCharacter? player, GameObject? other, byte byOperation, byte byFrom, byte byTo,
                        uint dw64, long n68, object? item, object? param, long n70)
    {
        if (player == null)
            return;
        ItemLogEntry entry = new()
        {
            Operation = byOperation,
            Storage = 0xFF,
            CharID = player.CharID,
            From = byFrom,
            To = byTo,
            Dw64 = unchecked((int)dw64),
            N68 = n68,
            N70 = n70,
        };
        bool bFilled;
        try
        {
            bFilled = FillItemLog(item, param, entry, player, player, other, 0);
        }
        catch (Exception)
        {
            entry.Description = "could not write by exception";
            bFilled = true;
        }
        if (bFilled)
            PostItemLog(entry);
    }

    /// <summary>
    /// CLogBuilder::LogStorageUpdate (Transaction.cpp:1072): the item row of a storage update
    /// (nothing without both players): its log operation and storage, the slots, the count, the
    /// first cost, Params[4..5], By08 and the serial, the owner's CharID, then FillItemLog with the
    /// update's item, parameter and Params[3].
    /// </summary>
    public void LogStorageUpdate(StorageUpdate update)
    {
        PlayerCharacter? pc = update.PC;
        GameObject? pc2 = update.PC2;
        GameObject? owner = update.OwnerID != 0 ? FindObject?.Invoke(update.OwnerID) : null;
        if (pc == null || pc2 == null)
            return;
        GetStorageLogOperation(out byte byLogOp, out byte byStorage, update.Move, update.Operation);
        ItemLogEntry entry = new()
        {
            Operation = byLogOp,
            Storage = byStorage,
            CharID = pc.CharID,
            From = update.SrcSlot,
            To = update.Slot,
            Dw64 = (short)update.Count,
            N68 = update.Costs[0],
            N70 = (long)(((ulong)update.Params[5] << 32) | update.Params[4]),
            Dw78 = update.By08,
            Serial = update.ItemSerial,
            UpdateOperation = update.Operation,
        };
        if (owner is PlayerCharacter ownerPC)
            entry.OwnerCharID = ownerPC.CharID;
        bool bFilled;
        try
        {
            bFilled = FillItemLog(update.ParamItem, update.ParamObject, entry, pc, pc2, null, update.Params[3]);
        }
        catch (Exception)
        {
            entry.Description = "could not write by exception";
            bFilled = true;
        }
        if (bFilled)
            PostItemLog(entry);
    }

    /// <summary>
    /// CLogBuilder::GetStorageLogOperation (Transaction.cpp:341): the log operation and the storage
    /// byte of a storage operation and move type (both 0xFF for an operation without a log).
    /// </summary>
    public static void GetStorageLogOperation(out byte byLogOp, out byte byStorage, byte byMove, byte byOperation)
    {
        byLogOp = 0xFF;
        byStorage = 0xFF;
        switch (byOperation)
        {
            case 0:
            case 1:
            case 16:
                byStorage = byOperation switch { 0 => 0, 16 => 2, _ => 3 };
                byLogOp = byMove switch { 0 => 10, 1 => 11, 2 => 13, 3 => 14, 4 => 15, _ => 0xFF };
                break;
            case 2: byLogOp = 20; byStorage = 3; break;
            case 3: byLogOp = 21; byStorage = 0; break;
            case 4: byLogOp = 54; break;
            case 5: byLogOp = 55; break;
            case 6: byLogOp = 30; byStorage = 0; break;
            case 28: byLogOp = 114; byStorage = 0; break;
            case 17: byLogOp = 114; byStorage = 2; break;
            case 7: byLogOp = 31; byStorage = 0; break;
            case 18: byLogOp = 31; byStorage = 2; break;
            case 8:
            case 43: byLogOp = 32; byStorage = 0; break;
            case 19: byLogOp = 32; byStorage = 2; break;
            case 9: byLogOp = 33; byStorage = 0; break;
            case 20: byLogOp = 33; byStorage = 2; break;
            case 10: byLogOp = 34; break;
            case 11: byLogOp = 23; break;
            case 12: byLogOp = 22; break;
            case 13: byLogOp = 56; break;
            case 14: byLogOp = 40; byStorage = 0; break;
            case 21: byLogOp = 40; byStorage = 2; break;
            case 15: byLogOp = 41; byStorage = 0; break;
            case 22: byLogOp = 41; byStorage = 2; break;
            case 24: byLogOp = 35; byStorage = 0; break;
            case 29:
                byStorage = 4;
                byLogOp = byMove switch { 0 => 10, 1 => 11, 3 => 14, _ => 0xFF };
                break;
            case 30: byLogOp = 119; byStorage = 4; break;
            case 31: byLogOp = 120; byStorage = 0; break;
            case 32: byLogOp = 117; break;
            case 33: byLogOp = 118; break;
            case 34: byLogOp = 42; break;
            case 35: byLogOp = 0x92; byStorage = 0; break;
            case 36: byLogOp = 0x93; byStorage = 5; break;
            case 39:
                if (byMove <= 1) { byLogOp = 0x9B; byStorage = 6; }
                else { byLogOp = 0x9A; byStorage = 0; }
                break;
            case 40:
                byLogOp = byMove <= 2 ? (byte)0x9C : (byte)0x9A;
                byStorage = 0;
                break;
            case 41: byLogOp = 0x9E; byStorage = 6; break;
            case 42: byLogOp = 0x9D; byStorage = 0; break;
        }
    }

    /// <summary>
    /// CLogBuilder::FillItemLog (Transaction.cpp:1315): the storage of the slots (3 chest, 4 guild
    /// chest, 5 avatar inventory, otherwise the holder's inventory), the items of the from / to
    /// slots, the serial (FillItemSerial) when the row has none, the case of the log operation, the
    /// text when the case left the description empty, then the rent info. False: no row.
    /// </summary>
    /// <remarks>
    /// The port keeps no token map of the player (CGObjPC +m_mapToken), so the ", RemainToken :"
    /// part of case 32 is never written (the original writes it only when the player has tokens).
    /// </remarks>
    private bool FillItemLog(object? item, object? param, ItemLogEntry entry, PlayerCharacter? pc, GameObject? holder, GameObject? other, uint dwValue)
    {
        if (pc == null || holder == null)
            return false;

        ItemStorage? storage;
        switch (entry.Storage)
        {
            case 3:
            case 4:
            case 5:
                if (holder is not PlayerCharacter)
                    return AssertFalse("FillItemLog: storage of no player");
                storage = entry.Storage switch { 5 => pc.AvatarInventory, 3 => pc.Chest, _ => pc.GuildChest };
                if (entry.Storage is 3 or 4 && !storage.HasOwner)
                    return AssertFalse("FillItemLog: invalid storage");
                break;
            default:
                storage = holder switch
                {
                    PlayerCharacter holderPC => holderPC.Inventory,
                    Objects.Cos.CosObject cos => cos.Inventory,
                    _ => null,
                };
                if (storage == null)
                    return false;
                break;
        }

        string text = string.Empty;
        InventoryItem? from = storage[entry.From];
        InventoryItem? to = storage[entry.To];
        InventoryItem? itemArg = item as InventoryItem;
        if (entry.Serial == 0)
            FillItemSerial(entry, itemArg, from, to);

        byte byOperation = entry.Operation;
        switch (byOperation)
        {
            case 10:
                if (IsInsideBag(entry))
                    return false;
                goto case 20;
            case 20:
            case 21:
            case 119:
            case 120:
            case 146:
            case 147:
                if (to == null)
                    return AssertFalse("FillItemLog: no destination item");
                SetEquipmentData(entry, to);
                break;

            case 11:
            {
                long nFromSerial = 0;
                long nToSerial = 0;
                if (to == null)
                    return AssertFalse("FillItemLog: no destination item");
                if (from == null)
                    entry.Data = MakeLong((ushort)GetStockCount(to), 0);
                else
                {
                    entry.Data = MakeLong((ushort)GetStockCount(to), (ushort)GetStockCount(from));
                    nFromSerial = from.Record.Serial64;
                    nToSerial = to.Record.Serial64;
                }
                entry.RefItemID = (uint)to.Record.RefItemID;
                text = string.Create(CultureInfo.InvariantCulture, $"{entry.Dw64} : Serial Change {nFromSerial} -> {nToSerial}");
                break;
            }

            case 12:
                Diagnostics.AssertFail("FillItemLog: operation 12");
                break;

            case 13:
                if (from == null || to == null)
                    return AssertFalse("FillItemLog: no item");
                entry.Data = MakeLong((ushort)GetStockCount(to), (ushort)GetStockCount(from));
                entry.RefItemID = (uint)from.Record.RefItemID;
                break;

            case 14:
                if (IsInsideBag(entry))
                    return false;
                break;

            case 15:
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                SetItemRefAndData(entry, from);
                break;

            case 40:
            case 41:
                // Case 41 (a deleted item, e.g. the last one of a used stack): m_adwParam[1] holds
                // the RefObjID itself, which the port passes boxed as the item argument; with
                // By08 8 and the value 2 the parameter is the token kind (low WORD) and the old
                // count (high WORD).
                if (byOperation == 40)
                {
                    if (to == null)
                        return AssertFalse("FillItemLog: no destination item");
                    entry.RefItemID = (uint)to.Record.RefItemID;
                }
                else
                {
                    entry.RefItemID = item is uint dwRefID ? dwRefID : 0;
                    if (entry.Dw78 == 8 && dwValue == 2)
                    {
                        uint dwToken = param is uint dwParam ? dwParam : 0;
                        ushort wKind = (ushort)dwToken;
                        if (wKind is >= 6 and <= 10)
                            text = string.Create(CultureInfo.InvariantCulture,
                                $"Remain {s_remainTokenNames[wKind - 6]} : {(ushort)(dwToken >> 16)} ==> {entry.Dw64}");
                        entry.Description = text;
                    }
                }
                entry.Data = MakeLong((ushort)entry.Dw64, (ushort)entry.Dw78);
                break;

            case 16:
                entry.Data = unchecked((uint)entry.Dw64);
                goto case 73;
            case 73:
                entry.RefItemID = (uint)entry.N68;
                break;

            case 50: case 51: case 52: case 53: case 54: case 55: case 56: case 57: case 58: case 59: case 60:
            case 70: case 71: case 72: case 74: case 75: case 77: case 80: case 141: case 143:
                if (!FillTradeItemLog(entry, pc, other, itemArg, ref from, to, ref text))
                    return false;
                break;

            // The enchantments: 90 / 91 reinforce, 130 / 131 / 132 / 134 magic and attribute stones,
            // 148 avatar bless (and 113, 136, 137 of the same case).
            case 90: case 91: case 130: case 131: case 132: case 134: case 136: case 137: case 148:
            case 113:
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                entry.Description = RefData != null
                    ? from.GetText(RefData, byOperation == 113 ? InventoryItem.TextParts.Detail | InventoryItem.TextParts.Count : InventoryItem.TextParts.Detail)
                    : string.Empty;
                entry.RefItemID = (uint)from.Record.RefItemID;
                entry.Data = unchecked((uint)entry.Dw64);
                break;

            // 112: a gacha ticket of the slot became a capsule; "desc,RefItemID" of the reward.
            case 112:
            {
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                string strDesc = RefData != null ? from.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
                entry.RefItemID = (uint)from.Record.RefItemID;
                entry.Data = unchecked((uint)entry.Dw64);
                text = string.Create(CultureInfo.InvariantCulture, $"{strDesc},{(int)(uint)entry.N68}");
                entry.Description = string.Empty;
                break;
            }

            // 138 / 139: the make-stuff of materials; the item is the DWORD block (four counts, the
            // reference ID [4], the rondo [5]), the parameter the four names.
            case 138:
            case 139:
                if (item is uint[] { Length: >= 6 } adwRondo && param is string[] { Length: >= 4 } names)
                {
                    entry.RefItemID = adwRondo[4];
                    text = string.Create(CultureInfo.InvariantCulture,
                        $"Rondo : -{(int)adwRondo[5]}, Add : {names[0]}({(int)adwRondo[0]}) {names[1]}({(int)adwRondo[1]}) {names[2]}({(int)adwRondo[2]}) {names[3]}({(int)adwRondo[3]})");
                    entry.Description = string.Empty;
                }
                entry.Data = unchecked((uint)entry.Dw64);
                break;

            // 133 / 135: the attribute stone and its assimilation, the values before and after.
            case 133:
            case 135:
            {
                if (from == null)
                    return AssertFalse("FillItemLog: no source item");
                string strDesc = RefData != null ? from.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
                entry.RefItemID = (uint)from.Record.RefItemID;
                text = string.Create(CultureInfo.InvariantCulture, $"{strDesc}#{entry.Dw64}#{(uint)entry.N68}");
                entry.Description = string.Empty;
                break;
            }

            // 159: a socket change; the parameter is the kind (1 socket, 2 / 3 a stone inserted / erased).
            case 159:
            {
                if (item == null)
                    break;
                if (from != null)
                    entry.RefItemID = (uint)from.Record.RefItemID;
                uint dwKind = param is int nKind ? (uint)nKind : 0;
                entry.Data = dwKind;
                if (dwKind == 1)
                {
                    uint dwMax = (uint)(to!.RefItem?.Params[19].Param ?? 0);
                    text = string.Create(CultureInfo.InvariantCulture, $"Remain hole :({to.GetBindingOption1()}/{dwMax})");
                }
                else if (dwKind == 2 || dwKind == 3)
                {
                    RefSkill? skill = RefData?.FindSkill(unchecked((uint)entry.Dw64));
                    if (skill == null)
                    {
                        string strVerb = dwKind == 2 ? "Insert" : "Erased";
                        text = string.Create(CultureInfo.InvariantCulture, $"{strVerb} Skill is Invalid!! [SkillID:{entry.Dw64}][Lvl:{(uint)entry.N68}]");
                    }
                    else
                    {
                        string strVerb = dwKind == 2 ? "Insert" : "Erased";
                        text = string.Create(CultureInfo.InvariantCulture, $"{strVerb} Skill Info [SkillName:{skill.BasicName}][Lvl:{(uint)entry.N68}]");
                    }
                }
                break;
            }

            // 160: the upper reinforcement; the "item" is the total plus before | after << 16.
            case 160:
                if (to == null)
                    return AssertFalse("FillItemLog: no destination item");
                entry.Description = RefData != null ? to.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
                entry.RefItemID = (uint)to.Record.RefItemID;
                entry.Data = item is uint dwPlus ? dwPlus : 0;
                break;

            case 22:
            case 23:
            case 117:
            case 118:
                // The chest / guild chest gold moves: "%I64d,%I64d" with the chest gold (22 / 23) or
                // the guild chest gold (117 / 118) and the player's gold, the amount as the gold
                // (CopyValueToGold); the data is 0 (the reference's fix: the original leaves the
                // update's address there).
                text = string.Create(CultureInfo.InvariantCulture,
                    $"{(byOperation <= 23 ? pc.ChestGold : pc.GuildChestGold)},{pc.Record.RemainGold}");
                entry.Gold = entry.N68;
                entry.Data = 0;
                break;

            case 30:
            case 31:
            case 114:
                if (!FillDropLog(entry, pc, item, param, to, dwValue, ref text))
                    return false;
                break;

            case 32:
            {
                // A purchase: the item paid with (the parameter) and the bought item. A specialty
                // good "%I64d, Trader JobLvl: %d", else "RemainGold : %I64d" (with ", RemainToken :
                // .." for a package purchase, 43, when the player has tokens); the data is the paid
                // item's RefObjID (low WORD) and the count (high WORD).
                if (to == null)
                    return AssertFalse("FillItemLog: no bought item");
                uint dwPaidRefID = param is InventoryItem paid ? (uint)paid.Record.RefItemID : 0;
                if (to.IsSpecialty)
                    text = string.Create(CultureInfo.InvariantCulture, $"{pc.Record.RemainGold}, Trader JobLvl: {pc.Trijob?.Level ?? 0}");
                else
                    text = string.Create(CultureInfo.InvariantCulture, $"RemainGold : {pc.Record.RemainGold}");
                entry.Data = MakeLong((ushort)dwPaidRefID, (ushort)entry.Dw64);
                entry.RefItemID = (uint)to.Record.RefItemID;
                break;
            }

            case 33:
            {
                // A sale: "%I64d" with the player's gold, then ", " and the equipment text of the
                // sold item (the from slot); the item argument is the RefObjID itself, the data the
                // paid item's RefObjID (low WORD) and the value (high WORD).
                uint dwPaidRefID = param is InventoryItem paid ? (uint)paid.Record.RefItemID : 0;
                text = string.Create(CultureInfo.InvariantCulture, $"{pc.Record.RemainGold}");
                entry.Data = MakeLong((ushort)dwPaidRefID, (ushort)dwValue);
                entry.RefItemID = item is uint dwSoldRefID ? dwSoldRefID : 0;
                if (from == null)
                    return AssertFalse("FillItemLog: no sold item");
                entry.Description = text + ", " + (RefData != null ? from.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty);
                break;
            }

            case 42:
                // A bought back item: its reference ID and Data (the reference's fix: the original
                // sets only the reference ID and leaves the update's address in the data).
                if (to == null)
                    return AssertFalse("FillItemLog: no bought back item");
                SetItemRefAndData(entry, to);
                break;

            case 34:
                if (!FillDropGoldLog(entry, pc, ref text))
                    return false;
                break;

            case 35:
                // An item mall purchase: the silk amounts "%d/%d,%d", the count, the bought item.
                text = string.Create(CultureInfo.InvariantCulture,
                    $"{unchecked((int)pc.GetSilk(0))}/{unchecked((int)pc.GetSilk(1))},{unchecked((int)pc.GetSilk(2))}");
                entry.Data = unchecked((uint)entry.Dw64);
                if (to == null)
                    return AssertFalse("FillItemLog: no bought item");
                entry.RefItemID = (uint)to.Record.RefItemID;
                break;

            case 100:
            case 102:
            case 103:
            case 104:
                // A timed job (the item argument): its job ID, Data1, and the count of Dw64 in the from slot.
                if (item is not ServerCommon.Records.TimedJobRecord job100)
                    break;
                entry.RefItemID = unchecked((uint)job100.JobID);
                entry.Data = unchecked((uint)job100.Data1);
                entry.From = unchecked((byte)entry.Dw64);
                break;

            case 101:
            {
                // A timed job: Data2 and the packed days of the job's item (its Params[2] / 1000)
                // after the from slot's first day, the days gone into the to slot.
                if (item is not ServerCommon.Records.TimedJobRecord job101)
                    break;
                RefObjItem? jobRef = RefData?.FindRefObj(job101.JobID) as RefObjItem;
                entry.RefItemID = unchecked((uint)job101.JobID);
                entry.Data = unchecked((uint)job101.Data1);
                uint dwPacked = entry.From <= 1
                    ? MakeLong(unchecked((ushort)job101.Data2), 0)
                    : MakeLong(unchecked((ushort)job101.Data2), unchecked((ushort)((jobRef?.Params[2].Param ?? 0) / 1000)));
                entry.To = entry.From > entry.Dw64 ? unchecked((byte)(entry.From - (byte)entry.Dw64)) : (byte)0;
                text = string.Create(CultureInfo.InvariantCulture, $"{job101.Data2},{dwPacked}({entry.N68})");
                break;
            }

            case 110:
            case 121:
            case 122:
            case 123:
                // Dw64 is the reference ID, N68 the data; the text the item argument as a number.
                entry.RefItemID = unchecked((uint)entry.Dw64);
                entry.Data = unchecked((uint)entry.N68);
                text = string.Create(CultureInfo.InvariantCulture, $"{LogNumber(item)}");
                break;

            case 111:
                // A skill timed job: N68 is the reference ID (then 0), the data its end time.
                if (item is not ServerCommon.Records.TimedJobRecord job111)
                    break;
                entry.RefItemID = unchecked((uint)entry.N68);
                entry.N68 = 0;
                entry.Data = unchecked((uint)job111.TimeToKeep);
                break;

            case 125:
            case 126:
            case 127:
            {
                // A parameter timed job: its job ID, Data1, "ParamValue : %d, End Time : %d" (seconds left).
                if (item is not ServerCommon.Records.TimedJobRecord job125)
                    break;
                entry.RefItemID = unchecked((uint)job125.JobID);
                entry.Data = unchecked((uint)job125.Data1);
                long nLeft = unchecked((uint)job125.TimeToKeep) - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"ParamValue : {job125.Data2}, End Time : {unchecked((int)nLeft)}");
                break;
            }

            case 115:
            case 116:
            {
                // A pet (the other character) took or gave the item: the equipment text of the
                // item, " PET_ID[%d] Name[%s]" ("NoName" for an unnamed pet), its reference and Data.
                if (itemArg == null)
                    break;
                Objects.Cos.CosObject? cos = other as Objects.Cos.CosObject;
                if (cos == null)
                    Diagnostics.AssertFail("FillItemLog: the other of a pet move is no COS");
                string strDetail = itemArg.IsEquip && RefData != null ? itemArg.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
                string strName = (cos as Objects.Cos.PetObject)?.CharName ?? string.Empty;
                if (strName.Length == 0)
                    strName = "NoName";
                entry.Description = string.Create(CultureInfo.InvariantCulture, $"{strDetail} PET_ID[{cos?.Record.ID ?? 0}] Name[{strName}]");
                SetItemRefAndData(entry, itemArg);
                break;
            }

            // The linked storage of a storage item 3-2-3-1 (the magic cube). Where the original
            // passes a number as the parameter (m_adwParam[2]) or the item (m_adwParam[1]), the
            // port boxes it as a uint.
            case 154:
                // An item moved into / out of the linked storage (the update itself).
                if (itemArg == null)
                    break;
                entry.Data = unchecked((uint)entry.Dw64);
                entry.RefItemID = (uint)itemArg.Record.RefItemID;
                break;
            case 155:
            case 156:
                // A stack of the linked storage (sub-update): the cube counts after / before.
                entry.Data = MakeLong(unchecked((ushort)dwValue), param is uint dwBefore ? unchecked((ushort)dwBefore) : (ushort)0);
                if (from != null && itemArg != null)
                    entry.RefItemID = (uint)itemArg.Record.RefItemID;
                break;
            case 157:
                // The linked storage made (operation 0x2A). The original leaves the update's
                // address in the data; the port leaves it 0.
                if (to == null)
                    break;
                entry.RefItemID = (uint)to.Record.RefItemID;
                text = "Active MagicCube!!";
                entry.Description = string.Empty;
                break;
            case 158:
            {
                // An item deleted from the linked storage (DelItem_EXT kind 6): the storage item's
                // slot and the answer byte; the item argument is the RefObjID itself.
                ushort wSlot = param is uint dwSlot ? unchecked((ushort)dwSlot) : (ushort)0;
                entry.Data = MakeLong(wSlot, unchecked((ushort)entry.Dw78));
                entry.RefItemID = item is uint dwRefID ? dwRefID : 0;
                text = string.Create(CultureInfo.InvariantCulture, $"Stack Count : {unchecked((int)dwValue)} ==> {unchecked((int)dwValue) - entry.Dw64}");
                entry.Description = string.Empty;
                break;
            }

            // 151 / 152: the avatar special job (activate / period); the original passes the job,
            // whose RefObjID slot reads the avatar item, the port the avatar item.
            case 151:
            case 152:
            // 153: the attribute assimilation of an item.
            case 153:
                if (itemArg == null)
                    break;
                entry.RefItemID = unchecked((uint)itemArg.Record.RefItemID);
                if (entry.RefItemID == 0)
                    Diagnostics.AssertFail("FillItemLog: no reference ID");
                break;

            // 169 / 170: the open market expansion ticket; the parameter is its timed job record
            // (slots 27 / 29 / 31 / 28: JobID, Data1 the sell count, Data3 the fee, TimeToKeep the end).
            case 169:
            case 170:
            {
                if (param is not ServerCommon.Records.TimedJobRecord ticket)
                    return AssertFalse("FillItemLog: no open market expansion");
                entry.RefItemID = unchecked((uint)ticket.JobID);
                long nLeft = unchecked((uint)ticket.TimeToKeep) - DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                text = string.Create(CultureInfo.InvariantCulture,
                    $"Expand Sell Count:{ticket.Data1}, DC Sell Fee:{ticket.Data3}, End Time:{unchecked((int)nLeft)}");
                entry.Position = FormatPosition(pc);
                break;
            }

            default:
                if (_notPortedItemOps.Add(byOperation))
                    Diagnostics.Log(LogFlags.Notify, $"Not ported yet: item log operation {byOperation}");
                return false;
        }

        if (text.Length > 0 && entry.Description.Length == 0)
            entry.Description = text;
        entry.Description = AppendRentInfo(from, itemArg, entry.Description, byOperation, to);
        return true;
    }

    /// <summary>Cases 10 / 14: a move between two bag slots of the inventory is not logged.</summary>
    private static bool IsInsideBag(ItemLogEntry entry) =>
        entry.Storage == 0 && entry.From >= PlayerCharacter.FirstBagSlot && entry.To >= PlayerCharacter.FirstBagSlot;

    /// <summary>
    /// CLogBuilder::FillItemSerial (Transaction.cpp:1177): the serial of the item, the source or
    /// the destination, by the log operation (the ones whose argument is a job record come with
    /// their features); 0 for the others.
    /// </summary>
    private static void FillItemSerial(ItemLogEntry entry, InventoryItem? item, InventoryItem? from, InventoryItem? to)
    {
        switch (entry.Operation)
        {
            case 31: case 57: case 58: case 75: case 77: case 115: case 116: case 141: case 143:
            case 154: case 155: case 156:
                if (item != null)
                    entry.Serial = item.Record.Serial64;
                break;
            case 15: case 16: case 33: case 54: case 55: case 72: case 90: case 91: case 110: case 121:
            case 130: case 131: case 132: case 133: case 134: case 135: case 137: case 148:
                if (from != null)
                    entry.Serial = from.Record.Serial64;
                break;
            case 32:
            case 35:
                if (to != null)
                    entry.Serial = to.Record.Serial64;
                else
                    Diagnostics.AssertFail("FillItemSerial: no destination item");
                break;
            case 153:
            case 170:
                if (item != null)
                {
                    entry.Serial = item.Record.Serial64;
                    if (entry.Serial == 0)
                        Diagnostics.AssertFail("FillItemSerial: no serial");
                }
                break;
            case 159:
                if (from != null)
                    entry.Serial = from.Record.Serial64;
                if (to != null)
                    entry.Serial = to.Record.Serial64;
                break;
            case 20: case 21: case 73: case 119: case 120: case 146: case 147: case 157: case 160:
                if (to != null)
                    entry.Serial = to.Record.Serial64;
                break;
            default:
                entry.Serial = 0;
                break;
        }
    }

    /// <summary>
    /// CLogBuilder::AppendRentInfo (Transaction.cpp:1251): for the operations of a rented item,
    /// "@&lt;can delete&gt;&lt;can recharge&gt;", "@R" and the period, "@N" and the meter rate time, then "@".
    /// </summary>
    private static string AppendRentInfo(InventoryItem? from, InventoryItem? item, string text, byte byOperation, InventoryItem? to)
    {
        InventoryItem? rentItem = byOperation switch
        {
            13 or 20 or 21 or 30 or 32 or 35 or 40 or 54 or 58 or 114 or 119 or 120 => to,
            72 or 77 => from,
            31 or 57 => item,
            _ => null,
        };
        if (rentItem == null)
            return text;
        var record = rentItem.Record;
        int nRentType = record.GetRentType();
        if (nRentType == 0)
            return text;

        CultureInfo ci = CultureInfo.InvariantCulture;
        System.Text.StringBuilder sb = new(text);
        sb.Append(ci, $"@{(ushort)record.GetRentCanDelete()}{(ushort)record.GetRentCanRecharge()}");
        if ((nRentType & 1) != 0)
        {
            record.GetRentPeriod(out var begin, out var end);
            sb.Append(ci, $"@R{begin.Year - 2000:00}{begin.Month:00}{begin.Day:00}{begin.Hour:00}{begin.Minute:00}");
            sb.Append(ci, $"{end.Year - 2000:00}{end.Month:00}{end.Day:00}{end.Hour:00}{end.Minute:00}");
        }
        if ((nRentType & 2) != 0)
        {
            var t = record.GetRentMeterRateTime();
            sb.Append(ci, $"@N{t.Year - 2000:00}{t.Month:00}{t.Day:00}{t.Hour:00}{t.Minute:00}");
        }
        sb.Append('@');
        return sb.ToString();
    }

    /// <summary>
    /// SetEquipmentData (Transaction.cpp:215): equipment gets the maximum durability over the
    /// durability and its detail text (GetText 8), any other item its Data; both the reference ID.
    /// </summary>
    private void SetEquipmentData(ItemLogEntry entry, InventoryItem item)
    {
        uint dwData = unchecked((uint)item.Record.Data);
        if (item.IsEquip)
        {
            entry.Data = MakeLong(item.MaxDurability, (ushort)dwData);
            entry.Description = RefData != null ? item.GetText(RefData, InventoryItem.TextParts.Detail) : string.Empty;
        }
        else
            entry.Data = dwData;
        entry.RefItemID = (uint)item.Record.RefItemID;
    }

    // The item argument the original prints with %d (a number passed in a pointer's place).
    private static int LogNumber(object? value) => value switch
    {
        int n => n,
        uint dw => unchecked((int)dw),
        long n => unchecked((int)n),
        byte by => by,
        ushort w => w,
        _ => 0,
    };

    /// <summary>SetItemRefAndData (Transaction.cpp:207): the reference ID and the Data column of the item.</summary>
    private static void SetItemRefAndData(ItemLogEntry entry, InventoryItem item)
    {
        entry.RefItemID = (uint)item.Record.RefItemID;
        entry.Data = unchecked((uint)item.Record.Data);
    }

    /// <summary>CGItem::GetStockCount (slot 314): the count of an expendable (its Data), 1 for equipment and COS summoners.</summary>
    private static int GetStockCount(InventoryItem item) => item.IsExpendable ? item.Record.Data : 1;

    /// <summary>MakeLong: <paramref name="wHigh"/> in the high WORD, <paramref name="wLow"/> in the low one.</summary>
    public static uint MakeLong(ushort wHigh, ushort wLow) => ((uint)wHigh << 16) | wLow;

    /// <summary>AssertFalse: asserts and returns false (no row).</summary>
    private static bool AssertFalse(string where)
    {
        Diagnostics.AssertFail(where);
        return false;
    }

    /// <summary>CLogBuilder::PostItemLog: the write job to the fourth overlap task; false when it is not posted.</summary>
    private bool PostItemLog(ItemLogEntry entry)
    {
        LogWriteJob? job = LogWriteJob.Create(Owner?.Invoke(), queries(), entry, CountQuery);
        if (job == null)
            return false;
        if (ItemPoster != null && ItemPoster(job))
            return true;
        job.ReturnToPool();
        return false;
    }
}
