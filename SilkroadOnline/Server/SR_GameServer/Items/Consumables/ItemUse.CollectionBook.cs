using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Items.Consumables;

// The collection book items (CGItemExpendable::RegisterCollectionBook, GItemExpendable.cpp:3330).
public static partial class ItemUse
{
    /// <summary>
    /// CGItemExpendable::RegisterCollectionBook (sub_4A0780): an item already registered in the
    /// player's collection book 6168; a registration that fails
    /// (<see cref="Objects.Player.CollectionBook.RegisterItem"/>) 2; else 1 and, for the collection
    /// book item of the code name, LogChar 243 (code name, ThemeID, SlotIndex).
    /// </summary>
    /// <remarks>
    /// The original asks "FindQuestByName" (0x4A1D30), which looks in the collection book item map
    /// (m_mapCollectionBookItem), not in the quests. The player is always a player here (the
    /// original answers 6206 otherwise).
    /// </remarks>
    private static ushort RegisterCollectionBook(Game game, PlayerCharacter player, InventoryItem item)
    {
        string codeName = item.RefItem?.CodeName128 ?? string.Empty;
        if (player.CollectionBook.IsItemRegisteredByName(game, player, codeName))
            return 6168;
        if (!player.CollectionBook.RegisterItem(game, player, codeName))
            return 2;
        if (game.Services.RefData.CollectionBookItems.GetValueOrDefault(codeName) is { } refItem)
            game.Services.Log.LogChar(codeName, player, 243, refItem.ThemeID, refItem.SlotIndex);
        return 1;
    }
}
