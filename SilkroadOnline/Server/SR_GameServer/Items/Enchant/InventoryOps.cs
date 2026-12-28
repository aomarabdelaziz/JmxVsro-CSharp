using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items.Enchant;

/// <summary>
/// The inventory changes of CGObjPC the enchantments call: DelItem_EXT (slot 140, 0x4EEB70,
/// GObjPC.cpp:9182) and SendItemChange (sub_4EFA00, GObjPC.cpp:9869).
/// </summary>
/// <remarks>
/// The kinds 0 (the player's inventory, operation 0x0F) and 2 (the inventory of the first cart
/// with inventory slots, operation 0x16) are ported. Not ported yet: the linked storage of a
/// 3-2-3-1 item (kind 6, storage operation 0x29, the magic cube storage operations
/// CGMagicCubeStorageOP GetLatestAvailableSlot / CountItemsHasSameRefObj and the job's case 41);
/// the reinforcement refuses an elixir in a magic cube before it is ever consumed
/// (<see cref="EnchantReinforce.SetItem"/>), so the kind is asserted here and nothing is deleted.
/// </remarks>
public static class InventoryOps
{
    /// <summary>PC_ITEM_KIND_INVENTORY.</summary>
    public const int KindInventory = 0;
    /// <summary>PC_ITEM_KIND_COS.</summary>
    public const int KindCos = 2;
    /// <summary>PC_ITEM_KIND_CHEST.</summary>
    public const int KindChest = 3;
    /// <summary>PC_ITEM_KIND_LINKED: the storage of a 3-2-3-1 item.</summary>
    public const int KindLinked = 6;

    /// <summary>The storage update of a deleted inventory item (STORAGE_UPDATE +00 0x0F).</summary>
    public const byte OpDeleteInventoryItem = 0x0F;
    /// <summary>The storage update of a deleted COS inventory item (STORAGE_UPDATE +00 0x16).</summary>
    public const byte OpDeleteCosItem = 0x16;
    /// <summary>The item change message (0x3040).</summary>
    public const ushort MsgItemChange = 0x3040;

    private static readonly HashSet<int> s_notPortedKinds = [];

    /// <summary>
    /// CGObjPC::DelItem_EXT: deletes <paramref name="nCount"/> (-1 or more than there are: all)
    /// of the item in the inventory slot (kind 2: of the first cart with inventory slots; none:
    /// false with the result 1). Equipment only one by one (0x1814);
    /// <paramref name="dwMode"/> 1 only checks. A whole stack goes with a storage update 0x0F
    /// (0x16 for kind 2; AQ_StorageUpdater), a part of it with a save of the inventory
    /// (AQ_CharDataSaver, mask 0x40; the COS mask 4 for kind 2) and 0x3040 (mask 8) to the player; 0x1811 when the job is not posted (logged, the player is
    /// disconnected). True when a job was posted (the original returns the job).
    /// </summary>
    public static bool DelItemExt(Game game, PlayerCharacter player, int nKind, byte bySlot, int nCount,
                                  out ushort wResult, byte byAnswer, uint dwMode)
    {
        wResult = 1;
        StorageUpdate update = new()
        {
            PC = player,
            By08 = byAnswer,
        };
        ItemStorage storage;
        switch (nKind)
        {
            case KindInventory:
                update.Operation = OpDeleteInventoryItem;
                update.PC2 = player;
                storage = player.Inventory;
                break;
            case KindCos:
            {
                Objects.Cos.CosObject? cos = player.CosMgr.FindCartWithInventory(out int nUsable);
                if (cos == null || nUsable == 0)
                    return false;
                update.Operation = OpDeleteCosItem;
                update.PC2 = cos;
                update.Dw30 = cos.GameID;
                storage = cos.Inventory;
                break;
            }
            case KindLinked:
                lock (s_notPortedKinds)
                {
                    if (s_notPortedKinds.Add(nKind))
                        Diagnostics.Log(LogFlags.Notify, $"Not ported yet: DelItem_EXT kind {nKind}");
                }
                Diagnostics.AssertFail("CGObjPC::DelItem_EXT: kind " + nKind);
                return false;
            default:
                // PC_ITEM_KIND_CHEST asserts first, then every other kind answers 0x1843.
                if (nKind == KindChest)
                    Diagnostics.AssertFail("CGObjPC::DelItem_EXT: chest");
                wResult = 0x1843;
                return false;
        }

        InventoryItem? item = storage[bySlot];
        if (item == null)
        {
            wResult = 0x1809;
            return false;
        }
        update.SrcSlot = bySlot;
        if (item.IsEquip && nCount != 1)
        {
            wResult = 0x1814;
            return false;
        }
        int nStock = GetStockCount(item);
        if (nCount < 0 || nCount > nStock)
            nCount = nStock;
        if (dwMode == 1)
        {
            wResult = 1;
            return false;
        }
        update.Count = (ushort)nCount;
        update.Params[1] = (uint)item.Record.RefItemID;
        // m_adwParam[1] holds the reference ID as the "item" of the 41 log (CLogBuilder::FillItemLog).
        update.ParamItem = (uint)item.Record.RefItemID;

        bool bWhole = nCount >= nStock;
        bool bJob;
        if (bWhole)
        {
            update.ItemSerial = item.Record.Serial64;
            storage.RemoveItemByUpdate(update, 0);
            if (game.PostStorageUpdate(player, update) != StorageError.Ok)
                wResult = 0x1811;
            bJob = true;
        }
        else
        {
            if (!item.IsExpendable)
                Diagnostics.AssertFail("CGObjPC::DelItem_EXT: no expendable");
            item.StockCount = (ushort)(item.StockCount - nCount);
            int nPost = game.Services.Enchant.SaveJobPoster(player, nKind == KindInventory ? 0x40 : 4);
            bJob = nPost != 0;
            if (nPost == 2)
                wResult = 0x1811;
        }

        if (wResult != 1)
        {
            if (wResult == 0x1811)
            {
                Diagnostics.Log(LogFlags.Warning,
                    $"::DelItem_EXT() call AsyncQuery failed!! [MsgProcState: {player.State[PlayerStateByte.AsyncQuery]}]");
                game.DisconnectPlayer(player, 4);
            }
            return false;
        }
        if (!bWhole)
            SendItemChange(player, update.SrcSlot, 8, 0, 0);
        if (!bJob)
            Diagnostics.AssertFail("CGObjPC::DelItem_EXT: no job");
        return bJob;
    }

    /// <summary>
    /// CGObjPC::SendItemChange (sub_4EFA00): 0x3040 with the slot, the mask and the fields of the
    /// item record it selects (1 RefItemID, 2 OptLevel, 4 Variance, 8 the WORD / 0x10 the DWORD
    /// Data, 0x20 the magic parameters, 0x40 <paramref name="byValue"/>, 0x80
    /// <paramref name="dwValue"/>). False when the slot is empty.
    /// </summary>
    public static bool SendItemChange(PlayerCharacter player, byte bySlot, byte byMask, byte byValue, uint dwValue)
    {
        InventoryItem? item = player.Inventory[bySlot];
        if (item == null)
            return false;
        Msg? msg = player.AllocClientMsg(MsgItemChange);
        if (msg == null)
            return false;
        var record = item.Record;
        msg.WriteByte(bySlot).WriteByte(byMask);
        if ((byMask & 1) != 0)
            msg.WriteUInt32((uint)record.RefItemID);
        if ((byMask & 2) != 0)
            msg.WriteByte(record.OptLevel);
        if ((byMask & 4) != 0)
            msg.WriteUInt64((ulong)record.Variance);
        if ((byMask & 8) != 0)
            msg.WriteUInt16((ushort)record.Data);
        else if ((byMask & 0x10) != 0)
            msg.WriteUInt32((uint)record.Data);
        if ((byMask & 0x20) != 0)
        {
            msg.WriteByte(record.MagParamNum);
            for (int i = 0; i < record.MagParamNum; ++i)
                msg.WriteUInt64((ulong)record.GetMagParam(i));
        }
        if ((byMask & 0x40) != 0)
            msg.WriteByte(byValue);
        if ((byMask & 0x80) != 0)
            msg.WriteUInt32(dwValue);
        player.SendClientMsg(msg);
        return true;
    }

    // CGItem::GetStockCount (slot 314): the Data of an expendable, 1 for any other item.
    private static int GetStockCount(InventoryItem item) => item.IsExpendable ? item.Record.Data : 1;
}
