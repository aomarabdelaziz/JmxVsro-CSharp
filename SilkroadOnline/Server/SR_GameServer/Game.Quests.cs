using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer;

// The quest system of the game (QuestManager.h, QuestGameServer.h; g_pQuestManager, g_pQuestGameServer).
public sealed partial class Game
{
    private QuestManager? _quests;

    /// <summary>Quest::CQuestManager (g_pQuestManager): the quests and events of the quest scripts.</summary>
    public QuestManager Quests => _quests ??= new QuestManager(this);

    /// <summary>
    /// The objects of the game the quest game server walks for its NPCs by code name
    /// (Quest::CGameServer::FindNPCByCodeName; the original walks CClassLink&lt;CGObjChar&gt;).
    /// </summary>
    internal Dictionary<uint, Objects.GameObject>.ValueCollection QuestObjects => _objects.Values;

    /// <summary>The _CHARQUEST table of the shard DB (table 10); null without the database (a test).</summary>
    internal JmxVsro.BSLib.DB.DBTable? QuestTable => _services.Db.FindTable(ServerCommon.Db.ShardTableSlot.Quest);

    /// <summary>
    /// InitializeGame's step after the monitors (Game.cpp): the quest manager is set up
    /// (CQuestManager::Initialize) and takes the objects' quest events.
    /// </summary>
    private void InitializeQuests()
    {
        Quests.Initialize();
        Worlds.QuestEvents = Quests;
        Diagnostics.Log(LogFlags.Notify, "Quest Manager Successfully initialized");
    }
}
