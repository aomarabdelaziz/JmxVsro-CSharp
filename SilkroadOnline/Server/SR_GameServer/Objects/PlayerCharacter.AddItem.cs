using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Enchant;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Objects;

// The item makers of the player (CGObjPC slots 138 FindEmptySlotNum 0x4ED880 and 139 AddItem_EXT
// 0x4EE370, GObjPC.cpp:8827 / 8924).
public sealed partial class PlayerCharacter
{
    /// <summary>The result of an item that went onto a stack (AddItem_EXT).</summary>
    public const ushort AddItemStacked = 0x189A;
    /// <summary>The result of a record that does not become an item (AddItem_EXT).</summary>
    public const ushort AddItemNotCreated = 0x1842;
    /// <summary>The storage update of a new inventory item (operation 0x0E).</summary>
    public const byte OpAddInventoryItem = 0x0E;
    /// <summary>The storage update of a new item of the cart (operation 0x15).</summary>
    public const byte OpAddCosItem = 0x15;
    /// <summary>The highest plus AddItem_EXT gives equipment.</summary>
    public const byte AddItemMaxOptLevel = 12;
    /// <summary>MAGIC_OPT_DUR_PERCENT ('nrep', MATTR_NOT_REPARABLE): the option that raises the durability.</summary>
    public const uint MagicOptDurPercent = 0x6E726570;

    /// <summary>
    /// The magic options of AddItem_EXT (GObjPC.cpp:9108): each named option (PC_ADD_ITEM_MAGIC_OPT)
    /// of the list goes into the next magic parameter of the new record.
    /// </summary>
    private static void AddItemMagicOptions(ReferenceData refData, InstanceItem record, IReadOnlyList<AddItemMagicOpt> magicOpts)
    {
        RefMagicOptTables tables = refData.MagicOpt;
        for (int i = 0; i < magicOpts.Count; ++i)
        {
            AddItemMagicOpt opt = magicOpts[i];
            if (string.IsNullOrEmpty(opt.Name))
                continue;
            if (tables.FindMagicOptByCodeName(opt.Name) is not { } group)
                continue;
            if (group.FindByMLevel(opt.Value) is not { Desc: { } desc } level)
                continue;
            int nIndex = record.MagParamNum;
            if (record.RefObj is not RefObjItem refItem || nIndex >= refItem.MaxMagicOptCount)
                continue;
            uint dwValue = opt.UseValue ? opt.Value : desc.Random();
            record.SetMagParam(nIndex, unchecked((long)(((ulong)dwValue << 32) | level.ID)));
            record.MagParamNum = (byte)(nIndex + 1);
            if (desc.Code == MagicOptDurPercent)
            {
                uint dwDur = unchecked((uint)record.Data);
                int nAdd = (int)((double)desc.Dword10 / 100.0 * dwDur);
                if (nAdd < 0)
                    nAdd = 0;
                record.Data = unchecked((int)(dwDur + (uint)nAdd));
            }
        }
    }

    /// <summary>
    /// CGObjPC::FindEmptySlotNum (slot 138, 0x4ED880): the empty slots of the inventory from slot
    /// 13 (kind 0) or of the cart with an inventory (kind 2; 0 without a usable one); <paramref name="wResult"/> 1, 0x1807 when there is none. Another kind gives
    /// 0x1843 (the chest asserts first).
    /// </summary>
    public byte FindEmptySlotNum(int nKind, out ushort wResult)
    {
        wResult = 1;
        ItemStorage storage;
        int nFirst = 0;
        switch (nKind)
        {
            case InventoryOps.KindInventory:
                nFirst = FirstBagSlot;
                storage = Inventory;
                break;
            case InventoryOps.KindCos:
                if (CosMgr.FindCartWithInventory(out int nUsable) is not { } cart || nUsable == 0)
                    return 0;
                storage = cart.Inventory;
                break;
            case InventoryOps.KindChest:
                Diagnostics.AssertFail("CGObjPC::FindEmptySlotNum: chest");
                wResult = 0x1843;
                return 0;
            default:
                wResult = 0x1843;
                return 0;
        }
        byte byCount = (byte)storage.CountEmptySlot(nFirst, -1);
        if (byCount == 0)
            wResult = 0x1807;
        return byCount;
    }

    /// <summary>
    /// CGObjPC::AddItem_EXT (slot 139, 0x4EE370): adds <paramref name="nCount"/> items of the code
    /// name (a 3-x item, else 3) to the inventory (<paramref name="nKind"/> 0, operation 0x0E from
    /// slot 13) or to the cart with an inventory (2, operation 0x15; none: nothing). The binding
    /// option set of <paramref name="bindingOptions"/> must exist (else 2, logged). Unless
    /// <paramref name="bNewStack"/>, a set with a value list or no stack that takes them
    /// (<see cref="ItemStorage.FindStackSlotByCodeName"/>), they go onto a stack (0x189A; unless
    /// <paramref name="nMode"/> is set: the count grows, the inventory slot is sent with 0x3040
    /// mask 8, a cart's is saved (BackupData 4: 0x1811 when it fails, the count is restored) and
    /// sent as an update 0x15). Otherwise a new record on the first empty slot (0x1807 without
    /// one; <paramref name="nMode"/> 1 only checks): equipment with the durability of the
    /// reference and the plus <paramref name="byOptLevel"/> (at most 12), an expendable
    /// <paramref name="nCount"/> (1 .. MaxStack, asserted), the plus of a 3-3-11-1 / -2 item
    /// <paramref name="byOptLevel2"/>, the rent info of the set; the item goes into the slot and to
    /// the database with an AQ_StorageUpdater (1, logged as a storage update; a job that cannot be
    /// posted takes the item out again: 0x1811), 0x1842 when the record does not become an item.
    /// Other kinds answer 0x1843 (the chest asserts first). True when an item or a job came out
    /// (the original returns them).
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="nKind">PC_ITEM_KIND_INVENTORY (0) or PC_ITEM_KIND_COS (2).</param>
    /// <param name="codeName">The code name of the item.</param>
    /// <param name="nCount">The count.</param>
    /// <param name="wResult">The result (1, 0x189A or the error).</param>
    /// <param name="byBy08">STORAGE_UPDATE +08 (the answer kind of the update).</param>
    /// <param name="bRandomOpt">nArg6: the random white stats (CInstanceItem::InitVariance).</param>
    /// <param name="nMode">nArg7: 1 only checks for room.</param>
    /// <param name="byOptLevel">nArg8: the plus of equipment.</param>
    /// <param name="bNewStack">nArg10: never onto a stack.</param>
    /// <param name="byOptLevel2">nArg11: the plus of a 3-3-11-1 / -2 item.</param>
    /// <param name="bindingOptions">nArg12: the code name of the binding option set, or null.</param>
    /// <param name="magicOpts">nArg9 (PCAddItemMagicOptList): the magic options of a new record, or null.</param>
    /// <remarks>
    /// A new record with <paramref name="bRandomOpt"/> 1 gets its white stats
    /// (CInstanceItem::InitVariance sub_6BEA80, <see cref="Items.Drops.MonsterDropGenerator.InitVariance"/>);
    /// then each named option of <paramref name="magicOpts"/> (the group of the code name, its level
    /// of the option's value; unknown ones and those above the item's MaxMagicOptCount are
    /// skipped) is the next magic parameter, with the given value or a random one of its
    /// descriptor; MATTR_NOT_REPARABLE ('nrep') raises the Data by its percent (at least 0).
    /// Only the quest scripts pass them. Deviation: the save of a cart's stack (BackupData 4 with
    /// the cart's game ID) saves every COS of the player (the port's save job takes no game ID).
    /// </remarks>
    public bool AddItemExt(Game game, int nKind, string? codeName, int nCount, out ushort wResult, byte byBy08,
                           int bRandomOpt = 0, int nMode = 0, byte byOptLevel = 0, bool bNewStack = false,
                           byte byOptLevel2 = 0, string? bindingOptions = null,
                           IReadOnlyList<AddItemMagicOpt>? magicOpts = null)
    {
        if (codeName == null)
        {
            wResult = 3;
            return false;
        }
        ReferenceData refData = game.Services.RefData;
        RefObjCommon? refObj = refData.FindRefObjByCodeName(codeName);
        RefRentItem? rent = null;
        if (bindingOptions != null)
        {
            rent = refData.FindRentItem(bindingOptions);
            if (rent == null)
            {
                wResult = 2;
                Diagnostics.Log(LogFlags.FatalToFile, $"AddItem_EXT: no binding option set {bindingOptions} [{Name}]");
                return false;
            }
        }
        wResult = 1;
        ushort wTypeID = refObj?.TypeID ?? 0;
        if (refObj is not RefObjItem refItem || (wTypeID & 2) != 0 || (wTypeID & 0x1C) != 0x0C)
        {
            wResult = 3;
            return false;
        }

        StorageUpdate update = new() { PC = this, By08 = byBy08 };
        GameObject owner;
        ItemStorage storage;
        int nFirst = 0;
        switch (nKind)
        {
            case InventoryOps.KindInventory:
                update.Operation = OpAddInventoryItem;
                owner = this;
                update.Dw30 = GameID;
                nFirst = FirstBagSlot;
                storage = Inventory;
                break;
            case InventoryOps.KindCos:
            {
                if (CosMgr.FindCartWithInventory(out int nUsable) is not { } cart || nUsable == 0)
                    return false;
                owner = cart;
                update.Operation = OpAddCosItem;
                storage = cart.Inventory;
                break;
            }
            default:
                if (nKind == InventoryOps.KindChest)
                    Diagnostics.AssertFail("CGObjPC::AddItem_EXT: chest");
                wResult = 0x1843;
                return false;
        }
        update.PC2 = owner;

        bool bEquip = RefTypeID.Is(wTypeID, 0, 3, 1);
        if (bEquip)
        {
            update.Count = 1;
        }
        else if (RefTypeID.Is(wTypeID, 0, 3, 2))
        {
            update.Count = 0;
        }
        else if (nCount > 0 && (uint)nCount <= (uint)refItem.MaxStack)
        {
            update.Count = (ushort)nCount;
        }
        else
        {
            Diagnostics.AssertFail("CGObjPC::AddItem_EXT: count");
            update.Count = (ushort)refItem.MaxStack;
        }

        byte bySlot;
        if (!bNewStack && (rent == null || rent.HasNoValueList())
            && (bySlot = storage.FindStackSlotByCodeName(refData, codeName, nCount)) != 0xFF)
        {
            if (nMode == 0)
            {
                InventoryItem item = storage[bySlot]!;
                update.Params[0] = 1;
                if (nKind == InventoryOps.KindCos)
                {
                    ushort wOldCount = item.StockCount;
                    item.StockCount = (ushort)(item.StockCount + nCount);
                    // A COS stack already has a database ID: its changed count is saved and the
                    // COS slot goes out as an update 0x15 (0x3040 is the player's only).
                    if (game.Services.Enchant.SaveJobPoster(this, 4) != 1)
                    {
                        item.StockCount = wOldCount;
                        wResult = 0x1811;
                        return false;
                    }
                    update.Slot = bySlot;
                    SendStorageUpdate(owner.GameID, update, game);
                }
                else
                {
                    item.StockCount = (ushort)(item.StockCount + nCount);
                    InventoryOps.SendItemChange(this, bySlot, 8, 0, 0);
                }
            }
            wResult = AddItemStacked;
            return nMode == 0;
        }

        bySlot = storage.FindFirstEmptySlot(nFirst);
        if (bySlot == 0xFF)
        {
            wResult = 0x1807;
            return false;
        }
        if (nMode == 1)
        {
            wResult = 1;
            return false;
        }
        update.Slot = bySlot;

        InstanceItem record = new();
        record.InitData();
        if (byOptLevel >= AddItemMaxOptLevel)
            byOptLevel = AddItemMaxOptLevel;
        record.RefItemID = refItem.ID;
        record.Variance = 0;
        record.OptLevel = bEquip ? byOptLevel : (byte)0;
        record.Data = bEquip ? (int)refItem.Dur.L : (short)update.Count;
        if (RefTypeID.Is(wTypeID, 0, 3, 2))
        {
            if (update.Count != 0 || record.Data != 0)
                Diagnostics.AssertFail("CGObjPC::AddItem_EXT: container count");
            update.Count = 0;
            record.Data = 0;
        }
        if (byOptLevel2 != 0)
        {
            byte byOpt = 0;
            if (RefTypeID.Is(wTypeID, 0, 3, 3, 11, 2) || RefTypeID.Is(wTypeID, 0, 3, 3, 11, 1))
                byOpt = byOptLevel2;
            record.OptLevel = byOpt;
        }
        record.MagParamNum = 0;
        record.ResolveRefObj(refData);
        if (bRandomOpt == 1)
            game.DropGenerator.InitVariance(record);
        if (magicOpts is { Count: > 0 })
            AddItemMagicOptions(refData, record, magicOpts);

        InventoryItem? newItem = null;
        if (rent == null || CreateRentInfo(game, record, rent))
            newItem = InventoryItem.Create(record, refData);
        if (newItem == null)
        {
            wResult = AddItemNotCreated;
            return false;
        }
        update.ItemSerial = record.Serial64;
        storage.SetItem(bySlot, newItem);

        if (game.PostStorageUpdate(this, update) == StorageError.Ok)
        {
            game.Services.Log.LogStorageUpdate(update);
            return true;
        }
        update.Operation = StorageOp.None;
        storage.RemoveItemByUpdate(update, 1);
        wResult = 0x1811;
        return false;
    }
}
