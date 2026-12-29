using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Items;

public sealed partial class StorageUpdateJob
{
    /// <summary>
    /// AQ_StorageUpdater::BuildChestMove (AsyncQuery_Storage.cpp:992) for the operations of the
    /// chest: a player without a JID or a CharID fails (logged, line 693, and asserted). A gold-only
    /// update (both slots 0xFF) of the operations 10 / 11 / 12 clears the dirty group 3 of the
    /// character and adds _UPDATE_USER_N_CHAR_GOLD with the chest gold and the player's gold (any
    /// other asserts and fails). Otherwise operation 2 needs a source after the equipment (the chest
    /// item), operation 3 a target after the equipment (the inventory item), each logged ("Ooops!")
    /// and failed otherwise; the moved item must be in the target slot; its dirty group 2 is cleared
    /// and _STRG_MOVE_ITEM is added with its Data; operation 2 adds the gold statement after.
    /// The guild chest: a gold-only update of 32 / 33 adds _UPDATE_GUILD_N_CHAR_GOLD with the guild
    /// ID, the guild chest gold and the player's gold; 30 needs a source after the equipment (the
    /// guild chest item), 31 a target after it (the inventory item); 30 adds
    /// _UPDATE_CHAR_GOLD_FOR_GUILDCHEST with the player's gold after the move.
    /// </summary>
    /// <remarks>
    /// The avatar operations: 35 (into the inventory) needs a target after the equipment, 36 (into
    /// the avatar inventory) a source after it; 35 first adds a _STRG_MOVE_ITEM for each sub-update
    /// (the attachment a dress takes along) with the Data of the main item, as the original does.
    /// </remarks>
    private bool BuildChestMove(PlayerCharacter player)
    {
        uint dwJID = player.JID;
        uint dwCharID = player.CharID;
        if (dwJID == 0 || dwCharID == 0)
        {
            Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed - Line: 693");
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildChestMove: no JID / CharID");
            return false;
        }
        StorageUpdate update = Update;
        if (update.SrcSlot == 0xFF && update.Slot == 0xFF)
        {
            if (update.Operation is 10 or 11 or 12)
            {
                player.Record.ClearDirty(3);
                _queries.Add(ChestGoldStatement(player, dwJID, dwCharID));
                return true;
            }
            if (update.Operation is 32 or 33)
            {
                player.Record.ClearDirty(3);
                _queries.Add(Format($"{{?=CALL _UPDATE_GUILD_N_CHAR_GOLD ({unchecked((int)player.GuildID)},{player.GuildChestGold}, {unchecked((int)dwCharID)},{player.Record.RemainGold})}}"));
                return true;
            }
            Diagnostics.AssertFail("AQ_StorageUpdater::BuildChestMove: gold operation " + update.Operation);
            return false;
        }

        byte byFrom = update.SrcSlot;
        byte byTo = update.Slot;
        ItemStorage storage;
        switch (update.Operation)
        {
            case StorageOp.InventoryToChest:
                if (byFrom < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to store equiped item to chest! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.Chest;
                break;
            case StorageOp.ChestToInventory:
                if (byTo < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to get item from chest to equipset! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.Inventory;
                break;
            case StorageOp.InventoryToGuildChest:
                if (byFrom < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to store equiped item to guild chest! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.GuildChest;
                break;
            case StorageOp.GuildChestToInventory:
                if (byTo < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to get item from guildchest to equipset! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.Inventory;
                break;
            case StorageOp.AvatarToInventory:
                if (byTo < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to get item from AvatarInventory to equipset! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.Inventory;
                break;
            case StorageOp.InventoryToAvatar:
                if (byFrom < PlayerCharacter.FirstBagSlot)
                {
                    Diagnostics.Log(LogFlags.Fatal, $"Ooops! Trying to move equiped item to AvatarInventory! [char: {player.Name}, from: {byFrom}, to: {byTo}]");
                    return false;
                }
                storage = player.AvatarInventory;
                break;
            default:
                Diagnostics.Log(LogFlags.Fatal, "AQ_StorageUpdater::Init() Failed! - Line: 814");
                Diagnostics.AssertFail("AQ_StorageUpdater::BuildChestMove: operation " + update.Operation);
                return false;
        }
        InventoryItem? item = storage[byTo];
        if (item == null)
            return false;
        item.Record.ClearDirty(2);
        if (update.Operation == StorageOp.AvatarToInventory)
        {
            foreach (StorageUpdate sub in update.Subs)
                _queries.Add(Format($"{{?=CALL _STRG_MOVE_ITEM ({sub.Operation},{dwJID},{dwCharID},{player.GuildID},{sub.SrcSlot},{sub.Slot},{item.Record.Data},0)}}"));
        }
        _queries.Add(Format($"{{?=CALL _STRG_MOVE_ITEM ({update.Operation},{dwJID},{dwCharID},{player.GuildID},{update.SrcSlot},{update.Slot},{item.Record.Data},0)}}"));
        if (update.Operation == StorageOp.InventoryToChest)
        {
            player.Record.ClearDirty(3);
            _queries.Add(ChestGoldStatement(player, dwJID, dwCharID));
        }
        else if (update.Operation == StorageOp.InventoryToGuildChest)
        {
            player.Record.ClearDirty(3);
            _queries.Add(Format($"{{?=CALL _UPDATE_CHAR_GOLD_FOR_GUILDCHEST ({unchecked((int)dwCharID)},{player.Record.RemainGold})}}"));
        }
        return true;
    }

    // "{?=CALL _UPDATE_USER_N_CHAR_GOLD (%d,%I64d, %d,%I64d)}": the chest gold of the JID, the gold of the character.
    private static string ChestGoldStatement(PlayerCharacter player, uint dwJID, uint dwCharID) =>
        Format($"{{?=CALL _UPDATE_USER_N_CHAR_GOLD ({unchecked((int)dwJID)},{player.ChestGold}, {unchecked((int)dwCharID)},{player.Record.RemainGold})}}");
}
