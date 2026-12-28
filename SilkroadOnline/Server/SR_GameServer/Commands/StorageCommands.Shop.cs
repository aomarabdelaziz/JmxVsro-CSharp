using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The NPC shop operations of the storage request: the purchases 8 and 0x2B (into the inventory)
/// and 0x13 (into the cart), CGObjPC::StorageOp_BuyItem (GObjPC_StorageManipulator.cpp:1543); the
/// sales 9 (from the inventory) and 0x14 (from the cart), CGObjPC::StorageOp_SellItem (:1593). A
/// sale fills the buy back list that 0x7168 (<see cref="BuyBackList.BuyBack"/>, operation 0x22) reads.
/// </summary>
public static partial class StorageCommands
{
    /// <summary>The query block of the NPC purchases (QB_IsBlocked (4)).</summary>
    public const uint QueryBlockBuy = 4;
    /// <summary>The answer of a blocked purchase (0x185F).</summary>
    public const ushort ErrorQueryBlocked = 0x185F;
    /// <summary>The query block of the NPC sales (QB_IsBlocked (16)).</summary>
    public const uint QueryBlockSell = 16;
    /// <summary>The answer of a sale from an equipment slot (0x183F).</summary>
    public const ushort ErrorSellEquipped = 0x183F;
    /// <summary>The state of a running server body (g_pSelfBody-&gt;nState).</summary>
    public const int ServerStateRunning = 5;

    private static void RegisterShopHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.Buy] = BuyItem;
        handlers[StorageOp.PetBuy] = BuyItem;
        handlers[StorageOp.BuyPackage] = BuyItem;
        handlers[StorageOp.Sell] = SellItem;
        handlers[StorageOp.PetSell] = SellItem;
    }

    /// <summary>
    /// CGObjPC::StorageOp_SellItem (operations 9 / 0x14): a blocked player (query block 16) gets
    /// 0x185F, a count not positive 0x1829; 9 sells from an inventory slot (an equipment slot:
    /// 0x183F), 0x14 from the cart (none: 5; m_pPC2 and +30 become the cart); a slot past the
    /// storage 0x1806. The NPC the player selected must offer the trade to the player (3), the shop
    /// of the update's index (By14) must exist (5), then <see cref="Shop.SellItem"/>.
    /// </summary>
    public static ushort SellItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.IsQuestBlocked(QueryBlockSell))
            return ErrorQueryBlocked;
        if ((short)update.Count <= 0)
            return StorageError.BadCount;
        ItemStorage storage;
        if (update.Operation == StorageOp.Sell)
        {
            if (update.SrcSlot < FirstInventorySlot)
                return ErrorSellEquipped;
            storage = player.Inventory;
        }
        else
        {
            if (update.Operation != StorageOp.PetSell)
                Util.Diagnostics.AssertFail("CGObjPC::StorageOp_SellItem: operation " + update.Operation);
            if (player.CosMgr.Cart is not { } cart)
                return StorageError.InvalidOp;
            storage = cart.Inventory;
            update.PC2 = cart;
            update.Dw30 = cart.GameID;
        }
        if (update.SrcSlot >= storage.Size)
            return StorageError.BadSlot;
        ushort wResult = player.FindInteractionNPC(game, update.Dw0C, out NpcNpcObject? npc);
        if (wResult != 1)
            return wResult;
        if (!npc!.HasTalkerInteraction(NpcInteraction.Trade))
            return ChestError.NotLoaded;
        if (npc.Shop?.GetShopApp(update.By14) is not { } shop)
            return StorageError.InvalidOp;
        return shop.SellItem(game, storage, player, update);
    }

    /// <summary>
    /// CGObjPC::StorageOp_BuyItem (operations 8 / 0x2B / 0x13): a blocked player (query block 4)
    /// gets 0x185F, a server body not running (state 5) 2, a count not positive 0x1829; the NPC
    /// the player selected (FindInteractionNPC) must offer the trade to the player (1, else 3);
    /// 8 / 0x2B buy into the inventory from slot 13, 0x13 into the cart (none: 5). The shop of the
    /// update's index (By14) in the NPC's group (none: 5), its access permissions, then
    /// <see cref="Shop.BuyItem"/>.
    /// </summary>
    /// <remarks>
    /// Operation 0x13 buys into the cart (CosManager.GetCart; m_pPC2 and +30 become the cart). An
    /// NPC without a shop group is asserted in the original; it answers 5 here.
    /// </remarks>
    public static ushort BuyItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        if (player.IsQuestBlocked(QueryBlockBuy))
            return ErrorQueryBlocked;
        if (ServerArch.SelfBody?.State != ServerStateRunning)
            return StorageError.Dead;
        if ((short)update.Count <= 0)
            return StorageError.BadCount;
        ushort wResult = player.FindInteractionNPC(game, update.Dw0C, out NpcNpcObject? npc);
        if (wResult != 1)
            return wResult;
        if (!npc!.HasTalkerInteraction(NpcInteraction.Trade))
            return ChestError.NotLoaded;
        ShopGroup? group = npc.Shop;
        if (group == null)
        {
            Util.Diagnostics.AssertFail("CGObjPC::StorageOp_BuyItem: NPC without a shop");
            return StorageError.InvalidOp;
        }
        ItemStorage storage;
        int nFirst = 0;
        if (update.Operation is StorageOp.Buy or StorageOp.BuyPackage)
        {
            nFirst = PlayerCharacter.FirstBagSlot;
            storage = player.Inventory;
        }
        else
        {
            if (update.Operation != StorageOp.PetBuy)
                Util.Diagnostics.AssertFail("CGObjPC::StorageOp_BuyItem: operation " + update.Operation);
            if (player.CosMgr.Cart is not { } cart)
                return StorageError.InvalidOp;
            update.PC2 = cart;
            update.Dw30 = cart.GameID;
            storage = cart.Inventory;
        }
        Shop? shop = group.GetShopApp(update.By14);
        if (shop == null)
            return StorageError.InvalidOp;
        wResult = shop.CheckAccess(player);
        if (wResult == 1)
            return shop.BuyItem(player, storage, nFirst, update);
        return wResult;
    }
}
