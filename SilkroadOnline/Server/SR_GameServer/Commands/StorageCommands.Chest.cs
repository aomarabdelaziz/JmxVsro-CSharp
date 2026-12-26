using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The chest operations of the storage request (GObjPC_StorageManipulator.cpp): 1 a move inside
/// the chest, 2 an inventory item into the chest for its keeping fee, 3 a chest item into the
/// inventory, 0x0B / 0x0C the chest gold out of / into the chest.
/// </summary>
public static partial class StorageCommands
{
    /// <summary>The lowest keeping fee of a chest deposit.</summary>
    public const long ChestFeeMin = 1;
    /// <summary>The highest keeping fee of a chest deposit.</summary>
    public const long ChestFeeMax = 10000000;
    /// <summary>The gold reason of the keeping fee (0x21).</summary>
    public const int GoldReasonChestFee = 0x21;
    /// <summary>The gold reason of a deposit into the chest (33).</summary>
    public const int GoldReasonChestDeposit = 33;
    /// <summary>The gold reason of a withdrawal from the chest (37).</summary>
    public const int GoldReasonChestWithdraw = 37;

    private static void RegisterChestHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.ChestMove] = ChestMoveItem;
        handlers[StorageOp.InventoryToChest] = InventoryToChest;
        handlers[StorageOp.ChestToInventory] = ChestToInventory;
        handlers[StorageOp.ChestWithdrawGold] = ChestGold;
        handlers[StorageOp.ChestDepositGold] = ChestGold;
    }

    /// <summary>
    /// CheckStorageNPC (GObjPC_StorageManipulator.cpp:126): the NPC of the update's ID that the
    /// player selected (<see cref="PlayerCharacter.FindInteractionNPC"/>) must offer the
    /// interaction to the player (the per-player set; else 3).
    /// </summary>
    public static ushort CheckStorageNpc(Game game, PlayerCharacter player, StorageUpdate update, byte byInteraction)
    {
        ushort wResult = player.FindInteractionNPC(game, update.Dw0C, out NpcNpcObject? npc);
        if (wResult != 1)
            return wResult;
        return npc!.HasTalkerInteraction(byInteraction) ? StorageError.Ok : ChestError.NotLoaded;
    }

    /// <summary>
    /// CGObjPC::StorageOp_ChestMoveItem (operation 1): the chest NPC (<see cref="CheckStorageNpc"/>),
    /// then the move inside the chest (<see cref="ItemStorage.MoveItemInside"/>); a done move
    /// clears Params[0] (no slot updater).
    /// </summary>
    /// <remarks>The original does not check that the chest is loaded here; the empty chest refuses the slots (0x1806).</remarks>
    public static ushort ChestMoveItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.Chest);
        if (wResult != StorageError.Ok)
            return wResult;
        wResult = player.Chest.MoveItemInside(update, game.Services.RefData);
        if (wResult == StorageError.Ok)
            update.Params[0] = 0;
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_ChestToInventory (operation 3): a loaded chest (else 3), a target slot
    /// after the equipment (else 5), the chest NPC, then the move (<see cref="ItemStorage.MoveItemTo"/>).
    /// </summary>
    public static ushort ChestToInventory(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsChestLoaded)
            return ChestError.NotLoaded;
        if (update.Slot < FirstInventorySlot)
            return StorageError.InvalidOp;
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.Chest);
        if (wResult != StorageError.Ok)
            return wResult;
        return player.Chest.MoveItemTo(update, player.Inventory);
    }

    /// <summary>
    /// CGObjPC::StorageOp_InventoryToChest (operation 2): a loaded chest (else 3), a source slot
    /// after the equipment (else 5), the chest NPC, an item (0x1809) that may be kept (CanBorrow
    /// flag 0x80, else 0x1843). The count becomes the stack count (asserted positive); the fee is
    /// the stack count times the keeping fee taken as a DWORD, clamped to 1 .. 10,000,000 (gold
    /// above the player's: 0x180F). A done move pays the fee (reason 0x21).
    /// </summary>
    public static ushort InventoryToChest(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsChestLoaded)
            return ChestError.NotLoaded;
        if (update.SrcSlot < FirstInventorySlot)
            return StorageError.InvalidOp;
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.Chest);
        if (wResult != StorageError.Ok)
            return wResult;
        InventoryItem? item = player.Inventory[update.SrcSlot];
        if (item == null)
            return StorageError.NoItem;
        if (item.Record.RefObj is not { } refObj || (refObj.Flags & RefObjFlags.CanBorrow80) == 0)
            return ChestError.CannotStore;
        // CGItem::GetStockCount (slot 314): the Data of an expendable, 1 for the other items.
        update.Count = item.IsExpendable ? item.StockCount : (ushort)1;
        if ((short)update.Count <= 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_InventoryToChest: count");
        // The product is taken as an unsigned DWORD.
        update.SetCost(0, unchecked((uint)((short)update.Count * refObj.KeepingFee)));
        update.SetCost(0, Math.Clamp(update.Costs[0], ChestFeeMin, ChestFeeMax));
        if (update.Costs[0] > player.Record.RemainGold)
            return ChestError.NotEnoughGold;
        wResult = player.Inventory.MoveItemTo(update, player.Chest);
        if (wResult == StorageError.Ok)
            player.OffsetGold(game.Services.Log, -update.Costs[0], GoldReasonChestFee, 1, 0);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_ChestGold (operations 0x0B and 0x0C): a loaded chest (else 3) while the
    /// player is in the NPC menu (state 6, else 0x1834) and a positive amount (else 0x1829). 0x0C
    /// moves gold of the player into the chest, 0x0B gold of the chest to the player (more than
    /// there is: 0x180F); the player's gold changes with reason 33 (deposit) or 37 (withdrawal).
    /// Both slots become 0xFF (a gold-only statement).
    /// </summary>
    /// <remarks>The original asserts the NPC only through the menu state; it does not look the NPC up.</remarks>
    public static ushort ChestGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsChestLoaded)
            return ChestError.NotLoaded;
        if (player.StallState != NpcTalk.StateMenu)
            return StorageError.Busy;
        long nAmount = update.Costs[0];
        if (nAmount <= 0)
            return StorageError.BadCount;
        bool bDeposit = update.Operation == StorageOp.ChestDepositGold;
        long nLimit = bDeposit ? player.Record.RemainGold : player.ChestGold;
        if (nAmount > nLimit)
            return ChestError.NotEnoughGold;
        player.ChestGold += bDeposit ? nAmount : -nAmount;
        nAmount = update.Costs[0];
        player.OffsetGold(game.Services.Log, bDeposit ? -nAmount : nAmount,
                          bDeposit ? GoldReasonChestDeposit : GoldReasonChestWithdraw, 1, 0);
        if (player.ChestGold < 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_ChestGold: chest gold");
        if (player.Record.RemainGold < 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_ChestGold: gold");
        update.Slot = StorageOp.None;
        update.SrcSlot = StorageOp.None;
        return StorageError.Ok;
    }

    /// <summary>
    /// The end of CGObjPC::StorageOperation after a failed post of 0x0B / 0x0C: the gold moved
    /// between the chest and the player goes back (the player's gold with reason 0; the update's
    /// player is asserted to be this one).
    /// </summary>
    private static void GiveBackChestGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (update.Operation is not (StorageOp.ChestWithdrawGold or StorageOp.ChestDepositGold))
            return;
        if (update.PC != player)
            Diagnostics.AssertFail("CGObjPC::StorageOperation: update of another player");
        long nAmount = update.Costs[0];
        bool bDeposit = update.Operation == StorageOp.ChestDepositGold;
        player.ChestGold += bDeposit ? -nAmount : nAmount;
        player.OffsetGold(game.Services.Log, bDeposit ? nAmount : -nAmount, 0, 1, 0);
    }
}
