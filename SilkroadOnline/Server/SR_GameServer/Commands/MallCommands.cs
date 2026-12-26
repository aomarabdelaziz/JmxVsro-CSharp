using JmxVsro.BSNet;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Items.Mall;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Commands;

/// <summary>
/// The item mall requests of a player: the stock of a mall group (0x7121) and the purchase,
/// operation 0x18 of the storage request 0x7034 (StorageOp_BuySilkmallItem).
/// </summary>
public static class MallCommands
{
    /// <summary>MSG_SILKMALL_SHOP_REQ.</summary>
    public const ushort MsgShopReq = 0x7121;

    /// <summary>Registers 0x7121 in the player's table (CGObjPC's table, 0x511800).</summary>
    public static void Register(PlayerCommandTable table) => table.RegisterPlayer(MsgShopReq, OnSilkmallShopReq);

    /// <summary>
    /// CGObjPC::OnSilkmallShopReq (0x7121): {WORD group ID}: the group's stock (SendStockInfo,
    /// 0xB121); without the group, or when nothing is sent, {2, 2} (SendError(0xB121, 2)).
    /// </summary>
    public static void OnSilkmallShopReq(Game game, PlayerCharacter player, Msg msg)
    {
        ushort wShopID = msg.ReadUInt16();
        ShopGroup? group = game.ShopFactory.FindGroup(wShopID);
        if (group == null || group.SendStockInfo(player) == 0)
            player.SendError(ShopGroup.MsgStockInfo, 2);
    }

    /// <summary>
    /// CGObjPC::StorageOp_BuySilkmallItem (GObjPC_StorageManipulator.cpp:1521): the shop of the
    /// update's group (W12) and index (By14); without one "SilkShop was not registered. You can't
    /// buy any cash item. shopGroup_id(%d), shopIndex_InGroup(%d)" (Fatal) and 2. The shop's access
    /// permissions (CheckAccess), then the purchase into the inventory from slot 13 (BuyItem).
    /// </summary>
    public static ushort BuySilkmallItem(Game game, PlayerCharacter player, StorageUpdate update)
    {
        Shop? shop = game.ShopFactory.FindShopApp(update.W12, update.By14);
        if (shop == null)
        {
            Diagnostics.Log(LogFlags.Fatal,
                $"SilkShop was not registered. You can't buy any cash item. shopGroup_id({update.W12}), shopIndex_InGroup({update.By14})");
            return 2;
        }
        ushort wResult = shop.CheckAccess(player);
        if (wResult == 1)
            return shop.BuyItem(player, player.Inventory, PlayerCharacter.FirstBagSlot, update);
        return wResult;
    }
}
