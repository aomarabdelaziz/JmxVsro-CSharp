using JmxVsro.GameServer.Objects;

namespace JmxVsro.GameServer.Trade;

/// <summary>
/// CFMarketManager (FMarketManager.cpp, 0xCCECC8): the open stalls by the game ID of their
/// owner, and the suffixes of the generated stall titles (g_vecFMarketTitleSuffix).
/// </summary>
/// <remarks>The original takes the stalls from a pool of 500 ("FleaMarket"); the port makes them.</remarks>
public sealed class FleaMarketManager(Game game)
{
    private readonly Dictionary<uint, FleaMarket> _markets = [];

    /// <summary>g_vecFMarketTitleSuffix (0xCCECB4), filled by the manager's constructor.</summary>
    public IReadOnlyList<string> TitleSuffixes { get; } =
    [
        " ^_^;", "'s Shop", " :-p", " -_-v", " ~m^o^m~", " -,.-a", " :-D", "...",
        " Best Price, Best Goods !!!", " @_@", " :->",
    ];

    /// <summary>The rand() of the generated titles (tests may seed it).</summary>
    public Random Random { get; set; } = new();

    /// <summary>The open stalls.</summary>
    public int Count => _markets.Count;

    /// <summary>The stall of the owner, null for none.</summary>
    public FleaMarket? Find(uint dwOwnerID) => _markets.GetValueOrDefault(dwOwnerID);

    /// <summary>
    /// CFMarketManager::Open: a stall for the owner (0x3C14 when he has one already) opened with
    /// the request; a stall that does not open is dropped. 1 and the stall, or the error.
    /// </summary>
    public ushort Open(PlayerCharacter owner, Msg msg, out FleaMarket? market)
    {
        market = null;
        if (_markets.ContainsKey(owner.GameID))
            return 0x3C14;
        FleaMarket created = new(game);
        ushort wResult = created.Open(owner, msg);
        if (wResult != 1)
        {
            created.Clear();
            return wResult;
        }
        _markets.Add(owner.GameID, created);
        market = created;
        return 1;
    }

    /// <summary>CFMarketManager::Close: the stall of the owner closes with the reason and is dropped.</summary>
    public void Close(uint dwOwnerID, ushort wReason)
    {
        if (!_markets.TryGetValue(dwOwnerID, out FleaMarket? market))
            return;
        market.Close(wReason);
        market.Clear();
        _markets.Remove(dwOwnerID);
    }

    /// <summary>CFMarketManager::OnSold: the sale of the owner's stall is done.</summary>
    public void OnSold(uint dwOwnerID)
    {
        if (_markets.TryGetValue(dwOwnerID, out FleaMarket? market))
            market.OnSold();
    }

    /// <summary>CFMarketManager::OnBought: the purchase of the owner's stall is done (not ported, see <see cref="FleaMarket.OnBought"/>).</summary>
    public void OnBought(uint dwOwnerID)
    {
        if (_markets.TryGetValue(dwOwnerID, out FleaMarket? market))
            market.OnBought();
    }
}
