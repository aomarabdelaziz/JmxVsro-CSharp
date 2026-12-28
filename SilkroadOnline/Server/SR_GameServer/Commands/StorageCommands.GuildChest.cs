using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The guild chest operations of the storage request (GObjPC_StorageManipulator.cpp:1284 ..
/// 1372): 0x1D a move inside the guild chest, 0x1E an inventory item into the guild chest for half
/// its keeping fee, 0x1F a guild chest item into the inventory, 0x20 / 0x21 gold into / out of
/// the guild chest.
/// </summary>
public static partial class StorageCommands
{
    /// <summary>The gold reason of a deposit into the guild chest and of its keeping fee (29).</summary>
    public const int GoldReasonGuildChestDeposit = 29;
    /// <summary>The gold reason of a withdrawal from the guild chest (39).</summary>
    public const int GoldReasonGuildChestWithdraw = 39;

    private static void RegisterGuildChestHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.GuildChestMove] = GuildChestMoveItem;
        handlers[StorageOp.InventoryToGuildChest] = InventoryToGuildChest;
        handlers[StorageOp.GuildChestToInventory] = GuildChestToInventory;
        handlers[StorageOp.GuildChestDepositGold] = GuildChestGold;
        handlers[StorageOp.GuildChestWithdrawGold] = GuildChestGold;
    }

    /// <summary>
    /// CGObjPC::StorageOp_GuildChestMoveItem (operation 0x1D): the guild chest NPC
    /// (<see cref="CheckStorageNpc"/>, interaction 15), then the move inside the guild chest; a done
    /// move clears Params[0].
    /// </summary>
    /// <remarks>The original does not check that the guild chest is loaded here; the empty one refuses the slots (0x1806).</remarks>
    public static ushort GuildChestMoveItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.GuildChest);
        if (wResult != StorageError.Ok)
            return wResult;
        wResult = player.GuildChest.MoveItemInside(update, game.Services.RefData);
        if (wResult == StorageError.Ok)
            update.Params[0] = 0;
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_InventoryToGuildChest (operation 0x1E): a loaded guild chest (else 3), a
    /// source slot after the equipment (else 5), the guild chest NPC, an item (0x1809) that may be
    /// kept (CanBorrow flag 0x40), is no quest / event item and may be traded (else 0x1843). The
    /// count becomes the stack count (asserted positive); the fee is half of the stack count times
    /// the keeping fee taken as a DWORD, clamped to 1 .. 10,000,000 (gold above the player's:
    /// 0x180F). A done move pays the fee (reason 29).
    /// </summary>
    public static ushort InventoryToGuildChest(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsGuildChestLoaded)
            return ChestError.NotLoaded;
        if (update.SrcSlot < FirstInventorySlot)
            return StorageError.InvalidOp;
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.GuildChest);
        if (wResult != StorageError.Ok)
            return wResult;
        InventoryItem? item = player.Inventory[update.SrcSlot];
        if (item == null)
            return StorageError.NoItem;
        if (item.Record.RefObj is not { } refObj || (refObj.Flags & RefObjFlags.CanBorrow40) == 0 ||
            item.IsQuestOrEventItem || !item.CanTrade)
            return ChestError.CannotStore;
        update.Count = item.IsExpendable ? item.StockCount : (ushort)1;
        if ((short)update.Count <= 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_InventoryToGuildChest: count");
        // The product is taken as an unsigned DWORD, halved as a double and truncated.
        long nFee = (long)((double)unchecked((uint)(refObj.KeepingFee * (short)update.Count)) * 0.5);
        update.SetCost(0, nFee);
        update.SetCost(0, Math.Clamp(update.Costs[0], ChestFeeMin, ChestFeeMax));
        if (update.Costs[0] > player.Record.RemainGold)
            return ChestError.NotEnoughGold;
        wResult = player.Inventory.MoveItemTo(update, player.GuildChest);
        if (wResult == StorageError.Ok)
            player.OffsetGold(game.Services.Log, -update.Costs[0], GoldReasonGuildChestDeposit, 1, 0);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_GuildChestToInventory (operation 0x1F): a loaded guild chest (else 3), a
    /// target slot after the equipment (else 5), the guild chest NPC, then the move.
    /// </summary>
    public static ushort GuildChestToInventory(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsGuildChestLoaded)
            return ChestError.NotLoaded;
        if (update.Slot < FirstInventorySlot)
            return StorageError.InvalidOp;
        ushort wResult = CheckStorageNpc(game, player, update, NpcInteraction.GuildChest);
        if (wResult != StorageError.Ok)
            return wResult;
        return player.GuildChest.MoveItemTo(update, player.Inventory);
    }

    /// <summary>
    /// CGObjPC::StorageOp_GuildChestGold (operations 0x20 and 0x21): a loaded guild chest (else 3)
    /// while the player is in the NPC menu (state 6, else 0x1834) and a positive amount (else
    /// 0x1829). 0x20 moves gold of the player into the guild chest, 0x21 gold of the guild chest to
    /// the player (more than there is: 0x180F); the player's gold changes with reason 29 (deposit)
    /// or 39 (withdrawal). Both slots become 0xFF (a gold-only statement).
    /// </summary>
    public static ushort GuildChestGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (!player.IsGuildChestLoaded)
            return ChestError.NotLoaded;
        if (player.StallState != NpcTalk.StateMenu)
            return StorageError.Busy;
        long nAmount = update.Costs[0];
        if (nAmount <= 0)
            return StorageError.BadCount;
        bool bDeposit = update.Operation == StorageOp.GuildChestDepositGold;
        long nLimit = bDeposit ? player.Record.RemainGold : player.GuildChestGold;
        if (nAmount > nLimit)
            return ChestError.NotEnoughGold;
        player.GuildChestGold += bDeposit ? nAmount : -nAmount;
        nAmount = update.Costs[0];
        player.OffsetGold(game.Services.Log, bDeposit ? -nAmount : nAmount,
                          bDeposit ? GoldReasonGuildChestDeposit : GoldReasonGuildChestWithdraw, 1, 0);
        if (player.GuildChestGold < 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_GuildChestGold: guild chest gold");
        if (player.Record.RemainGold < 0)
            Diagnostics.AssertFail("CGObjPC::StorageOp_GuildChestGold: gold");
        update.Slot = StorageOp.None;
        update.SrcSlot = StorageOp.None;
        return StorageError.Ok;
    }

    /// <summary>
    /// The end of CGObjPC::StorageOperation after a failed post of 0x20 / 0x21
    /// (GObjPC_MsgHandler.cpp:2655): the gold moved between the guild chest and the player goes back
    /// (the player's gold with reason 0; the update's player is asserted to be this one).
    /// </summary>
    private static void GiveBackGuildChestGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (update.Operation is not (StorageOp.GuildChestWithdrawGold or StorageOp.GuildChestDepositGold))
            return;
        if (update.PC != player)
            Diagnostics.AssertFail("CGObjPC::StorageOperation: update of another player");
        long nAmount = update.Costs[0];
        bool bDeposit = update.Operation == StorageOp.GuildChestDepositGold;
        player.GuildChestGold += bDeposit ? -nAmount : nAmount;
        player.OffsetGold(game.Services.Log, bDeposit ? nAmount : -nAmount, 0, 1, 0);
    }
}
