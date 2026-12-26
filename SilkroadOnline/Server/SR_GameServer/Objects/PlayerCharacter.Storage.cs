using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

public sealed partial class PlayerCharacter
{
    /// <summary>The answer of a storage request (MSG_STORAGE_ACK).</summary>
    public const ushort MsgStorageUpdate = 0xB034;

    /// <summary>
    /// CGObjPC::SendStorageUpdate (GObjPC.cpp:6448): 0xB034 {1, the update's answer layout} about
    /// the storage of the owner <paramref name="dwOwnerID"/> (this player: the inventory); with the
    /// game, the pick up and drop parts (<see cref="WriteDropAnswer"/>). Operations
    /// 4 and 5 are asserted (they answer at once).
    /// </summary>
    /// <remarks>
    /// The rest of the original comes with the operations that need it: the storage of another
    /// owner (a COS, Phase 6), the pet's gold of a party that shares
    /// the items (Phase 5) and the item data of the pick operations. The purchases add their
    /// price and the rent infos of the bought items (<see cref="WritePurchaseAnswer"/>).
    /// </remarks>
    public void SendStorageUpdate(uint dwOwnerID, StorageUpdate update, Game? game = null)
    {
        if (update.Operation is StorageOp.TradeAdd or StorageOp.TradeRemove)
            Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: trade operation");
        if (dwOwnerID != GameID)
            return;
        if (AllocClientMsg(MsgStorageUpdate) is not { } msg)
            return;
        msg.WriteByte(1);
        update.Write(msg, true);
        // The chest moves raise the quest events 0x3B (into the chest) and 0x20 (out of it) for a
        // quest or event item (RaiseEvent2, Phase 8).
        if (update.Operation is StorageOp.InventoryToChest or StorageOp.ChestToInventory
            && (update.Operation == StorageOp.InventoryToChest ? Chest : Inventory)[update.Slot] is { IsQuestOrEventItem: true })
            NoteNpcPart("the quest events 0x20 / 0x3B of the chest moves (RaiseEvent2, Phase 8)");
        if (update.Operation is StorageOp.Buy or StorageOp.PetBuy or StorageOp.BuySilkmall or StorageOp.BuyPackage)
            WritePurchaseAnswer(msg, update, Inventory);
        else if (game != null)
            WriteDropAnswer(game, msg, update);
        SendClientMsg(msg);
    }
}
