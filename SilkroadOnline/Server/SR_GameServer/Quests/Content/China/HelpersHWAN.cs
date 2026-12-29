using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// Small pieces the Hwan quests (QNO_CH_HWAN_*, QNO_EU_HWAN_* and the QHwan* shapes) share: the
/// log texts and the world instance DWORD of IGObj::GetWorldID.
/// </summary>
internal static class HelpersHWAN
{
    /// <summary>The answer list { "SN_TALK_COMMON_OK" } the deliver talks pass.</summary>
    public static readonly string[] AnswerOK = ["SN_TALK_COMMON_OK"];

    /// <summary>
    /// The world instance DWORD of IGObj::GetWorldID's GOBJ_POSITION (the world in the low WORD,
    /// the layer in the high WORD) for Quest::CGameServer::SpawnMonster.
    /// </summary>
    public static uint WorldInstanceOf(GameObject obj) => obj.WorldID | ((uint)obj.LayerID << 16);

    /// <summary>"Failed to add item to player [JID: %d]" (0x2000000); the log's result.</summary>
    public static int LogAddItemFailed(Game game, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"Failed to add item to player [JID: {unchecked((int)pc.JID)}]");

    /// <summary>"fail pay quest. because don`t have QuestData : %s[%d] - >%s" (0x2000000).</summary>
    public static int LogPayNoData(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {quest.CodeName}[{unchecked((int)quest.ID)}] - >{pc.Name}");

    /// <summary>"fail pay quest : %s[%d] -> %s" (0x2000000).</summary>
    public static int LogPayFailed(Game game, BasicQuest quest, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail pay quest : {quest.CodeName}[{unchecked((int)quest.ID)}] -> {pc.Name}");

    /// <summary>
    /// The instance world part of the Hwan instance quests' set-ups: CReferenceData::
    /// FindGameWorldByCodeName of <paramref name="worldCodeName"/> (missing, or with
    /// <paramref name="bTypeTest"/> not of type 1: false, nothing stored), m_570 {the world ID, 1},
    /// the quest's OnSetupQuest added before event 17 (with the quest's handler links) and the
    /// namespace's g_InstanceWorld {the world ID, 1}.
    /// </summary>
    /// <remarks>The original's assert on a missing g_pGameReferenceData has no counterpart (the game always has its reference data).</remarks>
    public static bool SetupInstanceWorld(Game game, BasicQuest quest, QuestNamespace ns, string worldCodeName, bool bTypeTest,
                                          Func<GameEventHandler> newSetupQuest)
    {
        RefGameWorld? world = game.RefData.FindGameWorldByCodeName(worldCodeName);
        if (world == null || (bTypeTest && world.Type != 1))
            return false;
        quest.Value570 = unchecked((ushort)world.ID);
        quest.Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, newSetupQuest(), quest.HandlerLinks);
        ns.InstanceWorldID = unchecked((ushort)world.ID);
        ns.InstanceRegionID = 1;
        return true;
    }

    /// <summary>The DWORD subtraction the talk slots return for an unknown kind / page ((int)((DWORD)x - 2)).</summary>
    public static int Minus2(uint dwValue) => unchecked((int)(dwValue - 2));
}

/// <summary>
/// The handler namespace of the Hwan ghost instance quests (QNO_CH_HWAN_1_5, QNO_EU_HWAN_1_5,
/// QNO_CH_HWAN_2_5, QNO_EU_HWAN_2_5; one copy per quest in the binary, diffed: the names, the ghost,
/// its place, its AI / spawn flags and the items): OnSetupQuest QUEST_ON_SETUP_INSTANCE_TIME,
/// OnEnterWorld QUEST_ON_ENTER_WORLD_HWAN, OnInstanceInvitaionAnswered Q003, OnDeadForGhost Q027
/// (QUEST_ON_DEAD_FOR_GHOST), OnUpdate QUEST_ON_UPDATE_HWAN_GHOST, OnLeaveWorld Q008,
/// OnEventZoneEntered COnEventZoneEntered.
/// </summary>
internal sealed class HwanGhostNamespace(string name, string mob, string noBodyText, string item1, string item2,
                                         ushort wRegion, float fX, float fY, float fZ, byte nAI, byte byFlags, string talk10)
    : QuestNamespace(name)
{
    /// <summary>NS::OnSetupQuest (QUEST_ON_SETUP_INSTANCE_TIME).</summary>
    public GameEventHandler NewOnSetupQuest(Game game) => new OnSetupInstanceTimeHandler(game, this, false);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.Hwan(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnDeadForGhost(Game game) => new OnDeadForGhostHandler(game, this, mob, noBodyText, item1, item2);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnUpdate(Game game) =>
        new OnUpdateHwanGhostHandler(game, this, mob, wRegion, fX, fY, fZ, nAI, byFlags, talk10);
}

/// <summary>
/// The handler namespace of the Hwan soldier instance quests (QNO_EU_HWAN_1_1, QNO_CH_HWAN_2_1,
/// QNO_EU_HWAN_2_1): OnSetupQuest QUEST_ON_SETUP_INSTANCE_TIME(_WORLD), OnEnterWorld
/// QUEST_ON_ENTER_WORLD_SOLDIER, OnInstanceInvitaionAnswered Q003, OnUpdate
/// QUEST_ON_UPDATE_HWAN_SOLDIER, the soldiers' OnDeadForSoldier_* (Q025 QUEST_ON_DEAD_FOR_SOLDIER /
/// Q102 QUEST_ON_DEAD_FOR_SOLDIER_RESPAWN), OnTimer_Second Q103 (QUEST_ON_TIMER_WAKE_SOLDIER),
/// OnLeaveWorld Q008, OnEventZoneEntered COnEventZoneEntered.
/// </summary>
internal sealed class HwanSoldierNamespace(string name, bool bWorldTest, string second, QuestSoldierPlace soldier1,
                                           QuestSoldierPlace soldier2, bool bKeepSecond, uint nNextSpawn, string talk2,
                                           string talk3, string talkEnd, bool bWaitStep3, bool bCountTest,
                                           string dead1Mob, string dead2Mob, bool bDead2Respawn)
    : QuestNamespace(name)
{
    /// <summary>NS::OnSetupQuest (QUEST_ON_SETUP_INSTANCE_TIME, or _TIME_WORLD with the world test).</summary>
    public GameEventHandler NewOnSetupQuest(Game game) => new OnSetupInstanceTimeHandler(game, this, bWorldTest);

    /// <summary>NS::OnTimer_Second (Q103, QUEST_ON_TIMER_WAKE_SOLDIER with the two soldiers).</summary>
    public GameEventHandler NewOnTimerSecond(Game game) => new OnTimerWakeSoldierHandler(game, this, soldier1.Mob, soldier2.Mob);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnEnterWorld(Game game) => OnEnterWorldScriptHandler.Soldier(game, this, second);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldHandler(game, this);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnUpdate(Game game) =>
        new OnUpdateHwanSoldierHandler(game, this, soldier1, soldier2, bKeepSecond, nNextSpawn, talk2, talk3, talkEnd, bWaitStep3, bCountTest);

    /// <inheritdoc/>
    public override GameEventHandler? NewOnDeadForSoldier(Game game, int nSoldier)
    {
        if (nSoldier == 1)
            return new OnDeadForSoldierHandler(game, this, dead1Mob);
        return bDead2Respawn ? new OnDeadForSoldierRespawnHandler(game, this, dead2Mob) : new OnDeadForSoldierHandler(game, this, dead2Mob);
    }
}
