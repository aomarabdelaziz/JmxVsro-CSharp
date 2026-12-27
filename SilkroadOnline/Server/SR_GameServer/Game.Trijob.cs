using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.TradeJobs;

namespace JmxVsro.GameServer;

// The trade / thief / hunter jobs of the game (TrijobMgr.cpp: the trade scale limits and the
// caravans; CGame::AddCaravan; the nick name map; the posts of the AQ_Trijob jobs).
public sealed partial class Game
{
    /// <summary>The trade scale limits (g_anTradeScaleAmountMax, g_dwTradeMonFactor; loaded by InitializeGame).</summary>
    public TradeScale TradeScale { get; } = new();

    /// <summary>The caravans (g_mapCaravan): the traders the raiders may come to.</summary>
    public CaravanList Caravans { get; } = new();

    /// <summary>CGame::AddCaravan (0x418100): the trader of the game ID joins the caravans (<see cref="CaravanList.Add"/>).</summary>
    public void AddCaravan(uint dwGameID) => Caravans.Add(dwGameID);

    /// <summary>CGame::AddPCName2 (GObjPC.cpp:2248): the player joins the nick name map unless the name is taken.</summary>
    public void AddPlayerName2(string name, PlayerCharacter player) => _playersByName2.TryAdd(name, player);

    /// <summary>CGame::RemovePCName2 (GObjPC.cpp:2255): the nick name leaves the map.</summary>
    public void RemovePlayerName2(string name) => _playersByName2.Remove(name);

    /// <summary>
    /// GameDBJob_Post of an AQ_Trijob: OnPost holds the player, then the job goes to the second
    /// overlap task (<paramref name="nTask"/> 1, <see cref="PostTimedJob"/>) or the first (else,
    /// <see cref="NpcJobPoster"/>); a job that is not posted lets the player go again (the original's
    /// PostJobToTask runs OnPost / OnUnpost itself). False then.
    /// </summary>
    public bool PostTrijobJob(TrijobJob job, int nTask)
    {
        job.OnPost();
        bool bPosted = nTask == 1 ? PostTimedJob(job) : NpcJobPoster?.Invoke(job) == true;
        if (bPosted)
            return true;
        job.OnUnpost();
        job.ReturnToPool();
        return false;
    }
}
