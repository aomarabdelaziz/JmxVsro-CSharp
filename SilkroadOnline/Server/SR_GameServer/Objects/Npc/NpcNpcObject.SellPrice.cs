using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects.Npc;

// The price of an item a player sells to a town NPC (GObjNPCNPC.cpp:715 CalcSellPrice sub_4C8D10,
// GetRefPriceOf sub_4C81D0, GetSpecialTradeQuestName).
public sealed partial class NpcNpcObject
{
    /// <summary>CGObjNPCNPC::GetRefPriceOf (sub_4C81D0): the reference price (slot 234) times the count.</summary>
    public static long GetRefPriceOf(InventoryItem? item, int nCount) => item == null ? 0 : unchecked(item.RefPrice * nCount);

    /// <summary>
    /// CGObjNPCNPC::CalcSellPrice (sub_4C8D10): what <paramref name="seller"/> gets for
    /// <paramref name="nCount"/> of <paramref name="item"/>, the fortress tax taken off
    /// (<paramref name="nTax"/>; AddFortressTax is the caller's).
    /// </summary>
    /// <remarks>
    /// A specialty good: an NPC with interaction 13 pays 0.75 of the reference price (the
    /// profit the reference price); a good the shop lists has the normal price; a good the seller
    /// did not make is logged "Trying to sell stolen Item to special merchant!" and gets nothing; the
    /// seller's own good ends a trader's safe trade (status 0, 0x40) and sells at its quotation
    /// (no quotation: "CANNOT FIND QUOT DATA" and the normal price): the stock grows by the count
    /// (to the upper bound at most), the price is the quotation's, the profit the difference to
    /// the base price, and a changed price goes to the observers. A negative profit is 0.
    /// An equipment with the 'nrep' magic parameter sells for 1 (no tax). The normal price is the
    /// reference SellPrice (+B0) times the count.
    /// </remarks>
    public long CalcSellPrice(Game game, InventoryItem item, CharacterObject seller, int nCount, out long nProfit, out long nTax)
    {
        nTax = 0;
        long nGet = 0;
        nProfit = 0;
        uint dwGuildID = (seller as PlayerCharacter)?.GuildID ?? 0;
        if (item.IsSpecialty)
        {
            if (HasInteraction(NpcInteraction.SpecialtyBuyer))
            {
                nProfit = GetRefPriceOf(item, nCount);
                nGet = (long)(nProfit * 0.75);
            }
            else if (IsShopItem(item))
            {
                return NormalSellPrice(game, item, nCount, dwGuildID, out nTax);
            }
            else if (seller is not PlayerCharacter pc || !pc.IsCreatedBy(item))
            {
                string name = (seller as PlayerCharacter)?.Name ?? string.Empty;
                Diagnostics.Log(LogFlags.Fatal, $"Trying to sell stolen Item to special merchant! [CharName: {name}, NPC: {RefObjID}]");
            }
            else
            {
                if (pc.TrijobJobType == 1)
                    pc.EndSafeTrade(game.Services.RefData);
                uint dwRefItemID = unchecked((uint)item.Record.RefItemID);
                NpcItemQuotation? quot = FindQuotation(dwRefItemID);
                if (quot == null)
                {
                    Diagnostics.Log(LogFlags.Warning, $"CANNOT FIND QUOT DATA : (RefItemID {dwRefItemID})");
                    return NormalSellPrice(game, item, nCount, dwGuildID, out nTax);
                }
                quot.Record.CurStockAmount += nCount;
                if (quot.Record.CurStockAmount > quot.UpperStock)
                    quot.Record.CurStockAmount = quot.UpperStock;
                uint dwGet = unchecked(quot.Price * (uint)nCount);
                uint dwBase = unchecked(quot.BasePrice * (uint)nCount);
                nGet = dwGet;
                nProfit = (long)dwGet - dwBase;
                if (UpdateQuotationPrice(quot))
                    BroadcastQuotation(quot);
            }
            if (nProfit < 0)
                nProfit = 0;
            nTax = GetFortressTax(game, dwGuildID, nGet);
            return nGet - nTax;
        }

        if (item.IsEquip && item.FindMagParam(game.Services.RefData, InventoryItem.MagParamNoRepair, out _, out _, out _, out _) != -1)
            return 1;
        return NormalSellPrice(game, item, nCount, dwGuildID, out nTax);
    }

    // The NormalPrice label of CalcSellPrice: the reference SellPrice (+B0) times the count (a
    // DWORD), the fortress tax taken off.
    private long NormalSellPrice(Game game, InventoryItem item, int nCount, uint dwGuildID, out long nTax)
    {
        if (item.Record.RefObj is not { } refObj)
        {
            Diagnostics.AssertFail("CGObjNPCNPC::CalcSellPrice: no reference");
            nTax = 0;
            return 0;
        }
        long nPrice = unchecked((uint)(refObj.SellPrice * nCount));
        nTax = GetFortressTax(game, dwGuildID, nPrice);
        return nPrice - nTax;
    }

    /// <summary>
    /// CGObjNPCNPC::GetSpecialTradeQuestName: the special trade quest of the special merchants
    /// (NPC_CH_SPECIAL2, NPC_WC_SPECIAL2, NPC_TK_SPECIAL, NPC_RM_SPECIAL, NPC_AM_SPECIAL); empty for
    /// another NPC.
    /// </summary>
    public string GetSpecialTradeQuestName() => (Record.RefObj?.CodeName128 ?? string.Empty) switch
    {
        "NPC_CH_SPECIAL2" => "QNO_TRADE_CH_SPECIAL2_1",
        "NPC_WC_SPECIAL2" => "QNO_TRADE_WC_SPECIAL2_1",
        "NPC_TK_SPECIAL" => "QNO_TRADE_TK_SPECIAL_1",
        "NPC_RM_SPECIAL" => "QNO_TRADE_RM_SPECIAL_1",
        "NPC_AM_SPECIAL" => "QNO_TRADE_AM_SPECIAL_1",
        _ => string.Empty,
    };
}
