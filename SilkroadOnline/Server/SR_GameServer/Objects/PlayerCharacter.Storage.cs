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
    /// The owner may be a COS (its inventory; <see cref="ResolveStorageOwner"/>, which also keeps
    /// the gold of a party that shares the items from the answer); the pet pick ups 0x11 / 0x1C
    /// and the updates of a COS write <see cref="WritePetPickAnswer"/>. The purchases add their
    /// price and the rent infos of the bought items (<see cref="WritePurchaseAnswer"/>).
    /// </remarks>
    public void SendStorageUpdate(uint dwOwnerID, StorageUpdate update, Game? game = null)
    {
        if (update.Operation is StorageOp.TradeAdd or StorageOp.TradeRemove)
            Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: trade operation");
        if (!ResolveStorageOwner(dwOwnerID, update, game, out Cos.CosObject? cosOwner))
            return;
        if (AllocClientMsg(MsgStorageUpdate) is not { } msg)
            return;
        msg.WriteByte(1);
        update.Write(msg, true);
        // The chest moves raise the quest events 0x3B (into the chest, operation 2) and 0x20 (out of
        // it, operation 3) for a quest or event item (RaiseEvent2).
        if (update.Operation is StorageOp.InventoryToChest or StorageOp.ChestToInventory
            && (update.Operation == StorageOp.InventoryToChest ? Chest : Inventory)[update.Slot] is { IsQuestOrEventItem: true } movedItem)
            RaiseEvent2(update.Operation == StorageOp.InventoryToChest ? 0x3B : 0x20, 0, movedItem);
        if (update.Operation is StorageOp.Buy or StorageOp.PetBuy or StorageOp.BuySilkmall or StorageOp.BuyPackage)
            WritePurchaseAnswer(msg, update, Inventory);
        else if (game != null && (cosOwner != null || update.Operation is StorageOp.PetPick or 0x1C))
            WritePetPickAnswer(game, msg, update, cosOwner ?? (CharacterObject)this, cosOwner?.Inventory ?? Inventory);
        else if (game != null)
            WriteDropAnswer(game, msg, update);
        SendClientMsg(msg);
    }
}
