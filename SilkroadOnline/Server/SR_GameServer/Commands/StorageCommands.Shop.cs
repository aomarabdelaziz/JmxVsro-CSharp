using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.ServerFramework;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The NPC shop purchases of the storage request: operations 8 and 0x2B (into the inventory) and
/// 0x13 (into the cart), CGObjPC::StorageOp_BuyItem (GObjPC_StorageManipulator.cpp:1543).
/// </summary>
/// <remarks>
/// Not ported yet: the sale (operations 9 / 0x14, CGShop::SellItem sub_6194E0 with CheckSell,
/// CheckSellItem, CGObjNPCNPC::CalcSellPrice, the fortress tax, the specialty profit of the party
/// and the trijob reward, the filling of the buy back list): it stays a "not ported" answer. The
/// buy back 0x7168 (<see cref="BuyBackList.BuyBack"/>, operation 0x22) is ported; its list stays
/// empty until the sale is.
/// </remarks>
public static partial class StorageCommands
{
    /// <summary>The query block of the NPC purchases (QB_IsBlocked (4)).</summary>
    public const uint QueryBlockBuy = 4;
    /// <summary>The answer of a blocked purchase (0x185F).</summary>
    public const ushort ErrorQueryBlocked = 0x185F;
    /// <summary>The state of a running server body (g_pSelfBody-&gt;nState).</summary>
    public const int ServerStateRunning = 5;

    private static void RegisterShopHandlers(StorageOpHandler?[] handlers)
    {
        handlers[StorageOp.Buy] = BuyItem;
        handlers[StorageOp.PetBuy] = BuyItem;
        handlers[StorageOp.BuyPackage] = BuyItem;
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
    /// The cart is a COS (Phase 6): until then a player has none and operation 0x13 answers 5, as
    /// the original does without a cart. An NPC without a shop group is asserted in the original;
    /// it answers 5 here.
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
            // The cart of the COS manager (GetCart): no COS yet.
            return StorageError.InvalidOp;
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
