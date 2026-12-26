using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Items.Mall;

/// <summary>
/// A price the shop code computes (RefPrice, 0x88 bytes: the currency mask and 16 amounts; the
/// locals of CGShop::CalcBuyPrice / CheckPrice / PayAndUpdateStock). The reference rows keep
/// theirs in <see cref="RefPrice"/>; a storage update keeps its paid price in
/// <see cref="StorageUpdate.CostMask"/> / <see cref="StorageUpdate.Costs"/> (STORAGE_UPDATE_LIST
/// has the RefPrice layout), which the static helpers here read and write.
/// </summary>
/// <remarks>
/// The currencies: 0 gold, 1 silk, 2 gift silk, 3 guild points, 4 point silk (the part the client
/// names), 5 honor points, 6 .. 10 tokens. <see cref="RefPrice.CurrencyKinds"/> is the type table.
/// </remarks>
public sealed class ShopPrice
{
    /// <summary>dwMask: bit n set when <see cref="Costs"/>[n] is a price.</summary>
    public uint Mask;
    /// <summary>aCost: the amounts.</summary>
    public readonly long[] Costs = new long[RefPrice.CurrencyCount];

    /// <summary>RefPrice::SetCost (0x49F5B0): the amount of a currency; a second price of kind 3 asserts and is refused.</summary>
    public void SetCost(int nCurrency, long nCost) => SetCost(ref Mask, Costs, nCurrency, nCost);

    /// <summary>RefPrice::GetSilkCost (0x49F780): the amount of the first price of kind 3, 0 without one.</summary>
    public long GetSilkCost() => GetSilkCost(Mask, Costs);

    /// <summary>The price block of the update as a mask (STORAGE_UPDATE_LIST read as a RefPrice).</summary>
    public static uint UpdateMask(StorageUpdate update) => unchecked((uint)update.CostMask);

    /// <summary>RefPrice::SetCost on the price block of an update (Shop_GetUpdatePrice(pUpdate)->SetCost).</summary>
    public static void SetUpdateCost(StorageUpdate update, int nCurrency, long nCost)
    {
        uint dwMask = UpdateMask(update);
        SetCost(ref dwMask, update.Costs, nCurrency, nCost);
        update.CostMask = unchecked((int)dwMask);
    }

    /// <summary>RefPrice::GetSilkCost on the price block of an update.</summary>
    public static long GetUpdateSilkCost(StorageUpdate update) => GetSilkCost(UpdateMask(update), update.Costs);

    private static void SetCost(ref uint dwMask, long[] costs, int nCurrency, long nCost)
    {
        if (nCurrency >= RefPrice.CurrencyCount)
            Diagnostics.AssertFail("RefPrice::SetCost: currency");
        if (nCost == long.MaxValue)
            Diagnostics.AssertFail("RefPrice::SetCost: cost");
        ReadOnlySpan<int> kinds = RefPrice.CurrencyKinds;
        if (kinds[nCurrency] == RefPrice.SilkKind && GetSilkCost(dwMask, costs) != 0)
        {
            Diagnostics.AssertFail("RefPrice::SetCost: second price of kind 3");
            return;
        }
        dwMask |= 1u << nCurrency;
        costs[nCurrency] = nCost;
    }

    private static long GetSilkCost(uint dwMask, long[] costs)
    {
        ReadOnlySpan<int> kinds = RefPrice.CurrencyKinds;
        for (int i = 0; i < RefPrice.CurrencyCount; ++i)
        {
            if ((dwMask & 1u << i) != 0 && kinds[i] == RefPrice.SilkKind)
                return costs[i];
        }
        return 0;
    }
}
