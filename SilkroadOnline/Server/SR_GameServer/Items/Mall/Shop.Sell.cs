using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// The sale of an item to an NPC shop (CGShop::SellItem, sub_6194E0, and its checks,
/// GPackageItem.cpp:880 .. 1393).
/// </summary>
public sealed partial class Shop
{
    /// <summary>The gold reason of a specialty sale (0x14).</summary>
    public const int GoldReasonSpecialtySale = 0x14;
    /// <summary>The gold reason of a plain sale (0x24).</summary>
    public const int GoldReasonSale = 0x24;

    /// <summary>CGShop::CheckTreatItem (sub_617EC0): the shop's treat item rules of the item's TypeID.</summary>
    private ushort CheckTreatItem(PlayerCharacter player, InventoryItem item) =>
        _context.Conditions.CheckItemConditions(player, Ref.TreatItems, item);

    /// <summary>
    /// CGShop::CheckSell (sub_617EE0): the item of the source slot (0x1809), the shop's treat item
    /// rules, then the reference's conditions and reward policies to buy a scrap item.
    /// </summary>
    public ushort CheckSell(ItemStorage? storage, PlayerCharacter? player, StorageUpdate update)
    {
        if (player == null || storage == null)
            return 2;
        if (storage[update.SrcSlot] is not { } item)
            return StorageError.NoItem;
        ushort wResult = CheckTreatItem(player, item);
        if (wResult != 1)
            return wResult;
        wResult = _context.Conditions.CheckItemConditions(player, _context.RefData.ConditionToBuyScrapItem, item);
        if (wResult != 1)
            return wResult;
        return _context.Conditions.CheckItemConditions(player, _context.RefData.RewardPolicyToBuyScrapItem, item);
    }

    /// <summary>
    /// CGShop::CheckSellItem (sub_617F70): the item is in the database (3); a summoner whose COS is
    /// out 0x18B7. A specialty: no job state 3 / 4 (5), the NPC trades specialties (interaction 12,
    /// 0x1845), the player has its special trade quest (0x18B0), a good not made by the player
    /// needs interaction 13 (0x1868), the cart is near (0x1865); any other item at a specialty NPC
    /// 0x1845. Then the reference's sale flag (0x183B), the NPC's trade (0x1845), the stack
    /// (0x1815) and the count (0x1814); a bag (3-2-3-1) with items in it 0x188E.
    /// </summary>
    public ushort CheckSellItem(Game game, PlayerCharacter? player, InventoryItem? item, StorageUpdate update)
    {
        if (player == null || item == null)
        {
            Diagnostics.AssertFail("CGShop::CheckSellItem: no player or item");
            return 2;
        }
        if (item.ID64 == 0)
            return StorageError.NotInDB;
        if (item.IsContainerSummoner && item.IsSummonerCosOut)
            return 0x18B7;
        NpcNpcObject? npc = GetNPC();
        if (item.IsSpecialty)
        {
            if (player.JobState is 3 or 4 || npc == null)
                return StorageError.InvalidOp;
            if (!npc.HasInteraction(NpcInteraction.SpecialTrade))
                return 0x1845;
            if (!player.HasSpecialTradeQuest(game, npc))
                return 0x18B0;
            if (!player.IsCreatedBy(item) && !npc.HasInteraction(13))
                return 0x1868;
            if (player.IsCartTooFar())
                return 0x1865;
        }
        else if (npc != null && npc.HasInteraction(NpcInteraction.SpecialTrade))
        {
            return 0x1845;
        }
        if (item.Record.RefObj == null || (item.Record.RefObj.Flags & RefObjFlags.CanSell) == 0)
            return 0x183B;
        if (npc != null && !npc.CanTradeItem(item))
            return 0x1845;
        short nCount = unchecked((short)update.Count);
        if (nCount > item.MaxStack)
            return 0x1815;
        if (nCount > GetStockCount(item))
            return StorageError.CountTooBig;
        if (!RefTypeID.Is(item.TypeID, 0, 3, 2, 3, 1))
            return 1;
        // A bag (CGItemStorage) is not sold with items in it.
        int nStored = item is StorageItem bag ? bag.CountStoredItems() : 0;
        if (nStored == 0 || nStored == -1)
            return 1;
        return 0x188E;
    }

    /// <summary>
    /// CGShop::SellItem (sub_6194E0): the checks; a whole-stack item (3-3-13-15, Params[5] bit 1)
    /// sells its whole stack. The NPC's price (CalcSellPrice, at least 0) and its fortress tax; a
    /// specialty with a profit goes to the player's trade (<see cref="PlayerCharacter.OnSpecialtySold"/>),
    /// anything else pays the gold (reason 0x24). An item that is not rented and not special goes
    /// to the buy back list (at least the reference sell price of the count); then the update's
    /// price, parameters and serial, and the stack is removed or reduced.
    /// </summary>
    /// <remarks>
    /// The update's Params[1] (the RefObjID the sale log reads in the item's place) is also boxed
    /// in <see cref="StorageUpdate.ParamItem"/>; Params[2] is the NPC's address in the original, the
    /// port keeps the NPC in <see cref="StorageUpdate.ParamObject"/> and 0 in Params[2].
    /// </remarks>
    public ushort SellItem(Game game, ItemStorage storage, PlayerCharacter player, StorageUpdate update)
    {
        ushort wResult = CheckSell(storage, player, update);
        if (wResult != 1)
            return wResult;
        InventoryItem item = storage[update.SrcSlot]!;
        if (RefTypeID.Is(item.TypeID, 0, 3, 3, 13, 15))
        {
            byte byFlags = item.RefItem is { } refItem ? unchecked((byte)refItem.Params[5].Param) : (byte)0;
            if ((byFlags & 2) != 0)
                update.Count = unchecked((ushort)GetStockCount(item));
        }
        wResult = CheckSellItem(game, player, item, update);
        if (wResult != 1)
            return wResult;

        NpcNpcObject npc = GetNPC()!;
        RefObjCommon? refObj = item.Record.RefObj;
        if (refObj == null)
            Diagnostics.AssertFail("CGShop::SellItem: no reference object");
        short nCount = unchecked((short)update.Count);
        uint dwRefValue = unchecked((uint)(nCount * (refObj?.SellPrice ?? 0)));
        long nPrice = npc.CalcSellPrice(game, item, player, nCount, out long nProfit, out long nTax);
        if (nPrice <= 0)
            nPrice = 0;
        npc.AddFortressTax(game, nTax);
        if (item.IsSpecialty && nProfit > 0)
            player.OnSpecialtySold(game, nPrice, nProfit);
        else
            player.OffsetGold(_context.Log, nPrice, GoldReasonSale, 1, 0);

        if (item.Record.GetRentType() == 0 && !_context.RefData.SpecialItemIDs.Contains(item.Record.RefItemID))
        {
            long nBuyBackPrice = nPrice < dwRefValue ? dwRefValue : nPrice;
            update.Index = item.IsExpendable
                ? player.BuyBackList.Add(item.Record, nBuyBackPrice, nCount, 0)
                : player.BuyBackList.Add(item.Record, nBuyBackPrice, 0, item.ID64);
        }
        bool bSpecialty = item.IsSpecialty;
        byte byTraderFlag = player.GetTraderStateValue(game, bSpecialty);
        update.SetCost(0, nPrice);
        update.Params[1] = unchecked((uint)item.Record.RefItemID);
        update.ParamItem = unchecked((uint)item.Record.RefItemID);
        update.Params[2] = 0;
        update.ParamObject = npc;
        update.Params[3] = unchecked((uint)(GetStockCount(item) - nCount));
        update.GuildID = player.GuildID;
        update.ItemSerial = item.Record.Serial64;
        if (nCount == GetStockCount(item))
        {
            update.Params[0] = 0;
            storage.RemoveItemByUpdate(update, 0);
        }
        else
        {
            update.Params[0] = 1;
            item.StockCount = unchecked((ushort)(item.StockCount - nCount));
        }
        player.UpdateTraderState(game, bSpecialty, byTraderFlag);
        return 1;
    }

    /// <summary>CGItem::GetStockCount (slot 314): the count of an expendable (its Data), 1 for any other item.</summary>
    private static int GetStockCount(InventoryItem item) => item.IsExpendable ? item.Record.Data : 1;
}
