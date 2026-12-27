using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.TradeJobs;

/// <summary>
/// The trade scale limits of the game (TrijobMgr.cpp: g_anTradeScaleAmountMax 0xC826C0 and
/// g_dwTradeMonFactor 0xC826D8): 0, then TRADESCALE1 .. 5_AMOUNT_MAX, and TRADE_MON_FACTOR. One
/// belongs to the game (<see cref="Game.TradeScale"/>); <see cref="Load"/> is GameInit_60C6C0.
/// </summary>
/// <remarks>
/// As the original's globals the limits are 0 until the game is initialized (the factor too; the
/// port keeps 306 there so that no division by 0 can happen before).
/// </remarks>
public sealed class TradeScale
{
    private readonly int[] _amountMax = new int[6];

    /// <summary>g_dwTradeMonFactor: TRADE_MON_FACTOR (306 without the config).</summary>
    public uint MonFactor { get; private set; } = 306;

    /// <summary>g_anTradeScaleAmountMax[n]: 0 for n 0, TRADESCALEn_AMOUNT_MAX for 1 .. 5.</summary>
    public int AmountMax(int nIndex) => _amountMax[nIndex];

    /// <summary>
    /// GameInit_60C6C0 (sub_60C6C0, CGame::InitializeGame): the limits from the configuration of the
    /// reference data (defaults 408, 918, 1428, 2142, -1, the factor 306).
    /// </summary>
    public void Load(ReferenceData refData)
    {
        _amountMax[0] = 0;
        _amountMax[1] = refData.TryGetConfigInt("TRADESCALE1_AMOUNT_MAX", out int nValue) ? nValue : 408;
        _amountMax[2] = refData.TryGetConfigInt("TRADESCALE2_AMOUNT_MAX", out nValue) ? nValue : 918;
        _amountMax[3] = refData.TryGetConfigInt("TRADESCALE3_AMOUNT_MAX", out nValue) ? nValue : 1428;
        _amountMax[4] = refData.TryGetConfigInt("TRADESCALE4_AMOUNT_MAX", out nValue) ? nValue : 2142;
        _amountMax[5] = refData.TryGetConfigInt("TRADESCALE5_AMOUNT_MAX", out nValue) ? nValue : -1;
        MonFactor = refData.TryGetConfigInt("TRADE_MON_FACTOR", out nValue) ? unchecked((uint)nValue) : 306;
    }

    /// <summary>
    /// Trade_RollCount (sub_60C460): the count (at least 1), one more for rand() / 32767 &gt;= 0.5,
    /// doubled for rand() % 100 below 2.
    /// </summary>
    public static int RollCount(int nCount)
    {
        if (nCount == 0)
            nCount = 1;
        if ((float)(Random.Shared.Next(0x8000) / 32767.0) >= 0.5f)
            ++nCount;
        if (Random.Shared.Next(0x8000) % 100 < 2)
            return 2 * nCount;
        return nCount;
    }
}
