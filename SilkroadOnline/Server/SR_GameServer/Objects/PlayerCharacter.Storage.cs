using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

public sealed partial class PlayerCharacter
{
    /// <summary>The answer of a storage request (MSG_STORAGE_ACK).</summary>
    public const ushort MsgStorageUpdate = 0xB034;

    /// <summary>
    /// CGObjPC::SendStorageUpdate (GObjPC.cpp:6448): 0xB034 {1, the update's answer layout} about
    /// the storage of the owner <paramref name="dwOwnerID"/> (this player: the inventory). Operations
    /// 4 and 5 are asserted (they answer at once).
    /// </summary>
    /// <remarks>
    /// The rest of the original comes with the operations that need it: the storage of another
    /// owner (a COS, Phase 6) and the chest (operation 2), the pet's gold of a party that shares
    /// the items (Phase 5) and the item data of the pick operations. The purchases add their
    /// price and the rent infos of the bought items (<see cref="WritePurchaseAnswer"/>).
    /// </remarks>
    public void SendStorageUpdate(uint dwOwnerID, StorageUpdate update)
    {
        if (update.Operation is StorageOp.TradeAdd or StorageOp.TradeRemove)
            Diagnostics.AssertFail("CGObjPC::SendStorageUpdate: trade operation");
        if (dwOwnerID != GameID)
            return;
        if (AllocClientMsg(MsgStorageUpdate) is not { } msg)
            return;
        msg.WriteByte(1);
        update.Write(msg, true);
        if (update.Operation is StorageOp.Buy or StorageOp.PetBuy or StorageOp.BuySilkmall or StorageOp.BuyPackage)
            WritePurchaseAnswer(msg, update, Inventory);
        SendClientMsg(msg);
    }
}
