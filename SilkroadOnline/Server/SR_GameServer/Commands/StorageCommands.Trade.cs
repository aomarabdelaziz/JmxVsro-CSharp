using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The trade operations of the storage request (GObjPC_StorageManipulator.cpp:1634 ..): an
/// item into the trade (4), out of it (5) and the gold of the player's side (0x0D). The request
/// answers their success itself (0xB034 {1, update}).
/// </summary>
public static partial class StorageCommands
{
    /// <summary>
    /// CGObjPC::StorageOp_TradeAddItem (operation 4): the inventory item of the source slot into
    /// the trade (its index into <see cref="StorageUpdate.Slot"/>); not from the equipment
    /// (0x1806), an existing (0x1809), tradable (0x183A) item with a DBID (3), no summoner whose
    /// COS is out (0x18B6) and no devil spirit still in its period (0x18FA). A result that ends the
    /// trade closes it.
    /// </summary>
    public static ushort TradeAddItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        byte bySrc = update.SrcSlot;
        if (bySrc < FirstInventorySlot)
            return StorageError.BadSlot;
        InventoryItem? item = player.Inventory[bySrc];
        if (item == null)
            return StorageError.NoItem;
        if (!item.CanTrade)
            return 0x183A;
        if (item.ID64 == 0)
            return StorageError.NotInDB;
        if (item.IsContainerSummoner && item.IsSummonerCosOut)
            return 0x18B6;
        if (item.IsDevilSpirit && item.IsAvatarPeriodValid(game.UnixNow()))
            return 0x18FA;
        ushort wResult = game.Trades.AddTradeItem(player, update.SrcSlot, out byte byIndex);
        update.Slot = byIndex;
        if (PlayerCharacter.IsTradeCloseError(wResult))
            game.Trades.CloseTradeSession(player.GameID, player.TradeID, wResult);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_TradeRemoveItem (operation 5): the trade item of the index (the source
    /// byte) goes back. A result that ends the trade closes it.
    /// </summary>
    public static ushort TradeRemoveItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        ushort wResult = game.Trades.RemoveTradeItem(player, update.SrcSlot);
        if (PlayerCharacter.IsTradeCloseError(wResult))
            game.Trades.CloseTradeSession(player.GameID, player.TradeID, wResult);
        return wResult;
    }

    /// <summary>
    /// CGObjPC::StorageOp_TradeSetGold (operation 0x0D): the gold of the player's side; a
    /// negative amount is 0x1829. A result that ends the trade closes it.
    /// </summary>
    public static ushort TradeSetGold(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (update.Operation != StorageOp.TradeSetGold)
            Diagnostics.AssertFail("CGObjPC::StorageOp_TradeSetGold: operation " + update.Operation);
        if (update.Gold < 0)
            return StorageError.BadCount;
        ushort wResult = game.Trades.SetTradeGold(player, update.Gold);
        if (PlayerCharacter.IsTradeCloseError(wResult))
            game.Trades.CloseTradeSession(player.GameID, player.TradeID, wResult);
        return wResult;
    }
}
