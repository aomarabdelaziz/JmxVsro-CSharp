using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Drops;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.Tests;

// The item leftovers: the linked storage of a storage item 3-2-3-1 (the magic cube operations),
// the item option block and the storage operation 0x29.
internal static partial class GameServerTests
{
    private const int I2CubeRef = 7301, I2ElixirRef = 7302, I2OtherRef = 7303;

    // The magic cube: the empty linked storage, the matching expendables, push and pop.
    public static void ItemsLinkedStorage()
    {
        using DiagScope diag = new();
        ReferenceData refData = new();
        RefObjItem cube = EnchantItem(I2CubeRef, "ITEM_MALL_MAGIC_CUBE_I2", RefTypeID.Pack(0, 0, 3, 2, 3, 1),
            parameters: [(8, 4, string.Empty), (9, 77, string.Empty)]);
        RefObjItem elixir = EnchantItem(I2ElixirRef, "ITEM_ETC_ELIXIR_I2", RefTypeID.Pack(0, 0, 3, 3, 10, 1), nMaxStack: 10,
            parameters: [(9, 77, string.Empty)]);
        RefObjItem other = EnchantItem(I2OtherRef, "ITEM_ETC_OTHER_I2", RefTypeID.Pack(0, 0, 3, 3, 1, 1), nMaxStack: 10);
        refData.AddRefObj(cube);
        refData.AddRefObj(elixir);
        refData.AddRefObj(other);

        StorageOwner owner = new("I2", 1, true, 0);
        ItemStorage inventory = new(StorageType.Inventory);
        List<InstanceItem> rows =
        [
            new InstanceItem { RefItemID = I2CubeRef, ID64 = 500 },
            new InstanceItem { RefItemID = I2ElixirRef, ID64 = 501, Data = 10 },
            new InstanceItem { RefItemID = I2ElixirRef, ID64 = 502, Data = 10 },
            new InstanceItem { RefItemID = I2OtherRef, ID64 = 503, Data = 3 },
        ];
        Check(inventory.Load(20, 20, rows, [13, 14, 15, 16], null, null, refData, owner), "cube: the inventory loads");
        StorageItem? holder = inventory[13] as StorageItem;
        Check(holder != null && holder.IsLinkedStorageItem, "cube: a storage item 3-2-3-1");
        Check(holder!.CountStoredItems() == -1, "cube: -1 before the linked storage is made");
        Check(!holder.LoadEmptyStorage(499, owner, refData), "cube: another ID64 does not load");
        Check(holder.LoadEmptyStorage(500, owner, refData) && holder.Record.Data == 0xFF && holder.Storage?.Size == 4,
            "cube: the empty linked storage of 4 rows, Data 0xFF");
        ItemStorage linked = holder.Storage!;
        Check(linked.GetLatestAvailableSlot() == 0 && holder.CountStoredItems() == 0, "cube: empty, slot 0");

        Check(holder.IsMatchingExpendable(inventory[14]!), "cube: the elixir of the same Params[9] matches");
        Check(!holder.IsMatchingExpendable(inventory[16]!), "cube: another expendable does not match");
        Check(linked.CanPushItem(inventory[14]!), "cube: room for 10");

        StorageUpdate push = new() { Operation = StorageOp.PushToLinkedStorage, SrcSlot = 14, Slot = 13 };
        Check(linked.PushItem(push, inventory), "cube: the first push");
        Check(inventory[14] == null && linked[0]?.Record.ID64 == 501 && push.Count == 10, "cube: the stack moved to slot 0");
        Check(push.Subs.Count == 1 && push.Subs[0].Slot == 0 && push.Subs[0].SrcSlot == 14 && push.Subs[0].Params[2] == 0
              && push.Subs[0].Params[3] == 10 && ReferenceEquals(push.Subs[0].ParamItem, holder),
            "cube: the sub-update (slots, counts before / after, the storage item)");

        // The last stack is full: the next stack goes into the next slot.
        StorageUpdate push2 = new() { Operation = StorageOp.PushToLinkedStorage, SrcSlot = 15, Slot = 13 };
        Check(linked.PushItem(push2, inventory) && linked[1]?.Record.ID64 == 502, "cube: the second stack in slot 1");
        Check(linked.GetLatestAvailableSlot() == 1 && holder.CountStoredItems() == 20, "cube: the last slot 1, 20 stored");

        // A pop takes the full last stack.
        StorageUpdate pop = new() { Operation = StorageOp.PopFromLinkedStorage, Slot = 17, Count = 1, ParamObject = holder };
        InventoryItem? popped = linked.PopItemByUpdate(pop);
        Check(popped?.Record.ID64 == 502 && linked[1] == null && pop.Subs.Count == 1 && pop.Subs[0].SrcSlot == 1
              && pop.Subs[0].Slot == 17 && pop.Subs[0].Params[3] == 19, "cube: the full last stack popped");

        // A last stack that is not full is not popped.
        linked[0]!.Record.Data = 5;
        StorageUpdate pop2 = new() { Operation = StorageOp.PopFromLinkedStorage, Slot = 17, Count = 1, ParamObject = holder };
        Check(linked.PopItemByUpdate(pop2) == null && pop2.Subs.Count == 0, "cube: a partial stack stays");
        Check(diag.Asserts.Count == 0, "cube: no asserts: " + string.Join(" | ", diag.Asserts));

        // The answer of operation 0x29: the storage item's slot, the stored count, the count.
        StorageUpdate del = new() { Operation = StorageOp.DeleteLinkedItem, Count = 1 };
        del.Params[2] = 13;
        del.Params[3] = 5;
        JmxVsro.BSNet.Msg msg = new(0xB034);
        del.Write(msg, true);
        Check(StorageOp.DeleteLinkedItem == 0x29 && msg.PayloadSize == 1 + 1 + 4 + 2, $"0x29: the answer ({msg.PayloadSize})");
    }

    // The item option block: the flags and the reset; a non-equipment item gets no options.
    public static void ItemsOptionBlock()
    {
        using DiagScope diag = new();
        ItemOptionBlock block = new() { Flags = ItemOptionBlock.FlagOptLevel | ItemOptionBlock.FlagData, OptLevel = 3, Data = 7 };
        Check(ItemOptionBlock.FlagVariance == 1 && ItemOptionBlock.FlagMagicOptions == 2 && ItemOptionBlock.FlagOptLevel == 4
              && ItemOptionBlock.FlagData == 8, "block: the ITEM_OPTION_BLOCK flags");
        block.Reset();
        Check(block.Flags == 0 && block.OptLevel == 0 && block.Data == 0 && block.MagParamNum == 0, "block: reset");

        ReferenceData refData = new();
        RefObjItem other = EnchantItem(I2OtherRef, "ITEM_ETC_OTHER_I2", RefTypeID.Pack(0, 0, 3, 3, 1, 1), nMaxStack: 10);
        refData.AddRefObj(other);
        InventoryItem item = InventoryItem.Create(new InstanceItem { RefItemID = I2OtherRef, Data = 1 }, refData)!;
        MonsterDropGenerator gen = new(refData, () => 0);
        Check(!gen.InitItemOptions(item.Record, block) && !gen.InitVariance(item.Record), "block: no options for an expendable");
        Check(diag.Asserts.Count == 0, "block: no asserts: " + string.Join(" | ", diag.Asserts));
    }
}
