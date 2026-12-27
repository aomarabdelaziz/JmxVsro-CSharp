using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Cos;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.TradeJobs;

/// <summary>
/// Caravan (TrijobMgr.cpp; vftable 0xB01F68, 0x14 bytes): a trader the raiders may come to. Its
/// time runs to a random end (60 .. 120 s); then the trader's cart in a battle field gets raiders.
/// </summary>
/// <remarks>The original keeps the entries in a pool (g_CaravanPool, 0xD15458); the port makes one per trader.</remarks>
public sealed class Caravan
{
    /// <summary>+08 m_dwKey: the game ID of the trader.</summary>
    public uint Key { get; internal set; }
    /// <summary>+0C m_dw0C: the ms elapsed.</summary>
    public uint Elapsed { get; internal set; }
    /// <summary>+10 m_dw10: the ms after which the raiders may come.</summary>
    public uint Time { get; internal set; }

    /// <summary>
    /// Caravan::ResetTime (sub_60BD00): the time 60000 + up to 60000 ms (rand() / 32767 as a float,
    /// times 60000) and the elapsed time 0. Returns the time.
    /// </summary>
    public int ResetTime()
    {
        float fUnit = (float)(Random.Shared.Next(0x8000) / 32767.0);
        int nTime = (int)(fUnit * 60000.0) + 60000;
        Elapsed = 0;
        Time = unchecked((uint)nTime);
        return nTime;
    }

    /// <summary>
    /// Caravan::GetTrader (sub_60BD40): the player of the key is a player in a region whose cart is in
    /// a region and carries trade goods.
    /// </summary>
    public bool GetTrader(Game game, out CosObject? cos, out PlayerCharacter? pc)
    {
        cos = null;
        pc = game.FindObject(Key) as PlayerCharacter;
        if (pc == null || pc.Region == null)
            return false;
        cos = pc.CosMgr.Cart;
        if (cos == null)
            return false;
        return cos.Region != null && cos.IsCart && cos.HasTradeItem();
    }

    /// <summary>
    /// Caravan::Update (sub_60BC80): the time goes on; once it reached the end (unsigned) the time is
    /// reset and the trader looked up: false when it is no trader with goods any more (a missing
    /// player or cart after a found trader asserts); a cart in a battle field region gets the raiders
    /// (<see cref="PlayerCharacter.SpawnTradeRaiders"/>); else true.
    /// </summary>
    public bool Update(Game game, int nElapsed)
    {
        Elapsed = unchecked(Elapsed + (uint)nElapsed);
        if (Elapsed < Time)
            return true;
        ResetTime();
        if (!GetTrader(game, out CosObject? cos, out PlayerCharacter? pc))
            return false;
        if (pc == null || cos == null)
        {
            Diagnostics.AssertFail("Caravan::Update: no trader");
            return false;
        }
        if ((cos.Region?.Ref?.IsBattleField ?? 0) == 0)
            return true;
        return pc.SpawnTradeRaiders(game, cos) != 0;
    }
}

/// <summary>
/// The caravans of the game (0xCC3FC8 g_mapCaravan, std::map&lt;DWORD, Caravan*&gt;): the traders by
/// game ID. One belongs to the game (<see cref="Game.Caravans"/>).
/// </summary>
public sealed class CaravanList
{
    private readonly SortedDictionary<uint, Caravan> _caravans = [];

    /// <summary>The caravans by the trader's game ID.</summary>
    public IReadOnlyDictionary<uint, Caravan> Entries => _caravans;

    /// <summary>
    /// Caravan::Add (sub_60C5A0; CGame::AddCaravan 0x418100): a new entry with a reset time for the
    /// game ID when there is none.
    /// </summary>
    public void Add(uint dwGameID)
    {
        if (_caravans.ContainsKey(dwGameID))
            return;
        Caravan caravan = new();
        caravan.ResetTime();
        caravan.Key = dwGameID;
        _caravans.Add(dwGameID, caravan);
    }

    /// <summary>
    /// Caravan::UpdateAll (sub_60C610; CGame::Update): every entry gets the elapsed time of the game
    /// update in ms (truncated); an entry whose update is false leaves.
    /// </summary>
    public void UpdateAll(Game game, float fUpdateElapsed)
    {
        if (_caravans.Count == 0)
            return;
        int nElapsed = (int)(fUpdateElapsed * 1000.0);
        foreach (Caravan caravan in _caravans.Values.ToArray())
        {
            if (!caravan.Update(game, nElapsed))
                _caravans.Remove(caravan.Key);
        }
    }
}
