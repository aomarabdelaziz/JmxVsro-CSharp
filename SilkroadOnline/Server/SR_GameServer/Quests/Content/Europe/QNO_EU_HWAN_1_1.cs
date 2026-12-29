using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_1_1 (QNO_EU_HWAN_1_1.cpp, C133; object g_QNO_EU_HWAN_1_1 0xD59780, dynamic initializer
/// sub_8FA120, template Q001): QNO_CH_HWAN_1_1 with the EU texts, NPC_EU_GENERAL, INS_QNO_EU_HWAN_1_1,
/// MOB_QT_EU_SOLDIER_01_1 and the country 1 (level and party level 95, one kill mission). The handler
/// namespace QNO_EU_HWAN_1_1 (g_dwQuestID 0xC8275C, g_InstanceWorld 0xC676D8) is a
/// <see cref="HwanSoldierNamespace"/>: OnSetupQuest QUEST_ON_SETUP_INSTANCE_TIME_WORLD (0x8F9DE0),
/// OnEnterWorld QUEST_ON_ENTER_WORLD_SOLDIER "ARCHER" (0x8F9930), OnUpdate
/// QUEST_ON_UPDATE_HWAN_SOLDIER (0x8F8DE0), both soldiers' OnDeadForSoldier_1_1 (0x8F8C70, Q025 with
/// MOB_QT_EU_SOLDIER_01_1), OnInstanceInvitaionAnswered (0x8F8C10, Q003), OnLeaveWorld (0x8F9880, Q008).
/// </summary>
/// <remarks>The quest has no OnTimer_Second; the namespace's factory for it is never called here.</remarks>
public sealed class QNO_EU_HWAN_1_1() : BasicQuest("QNO_EU_HWAN_1_1"), IQuestCreateInstance, IQuestEnterInstance
{
    /// <summary>The handler namespace QNO_EU_HWAN_1_1 (g_dwQuestID, g_InstanceWorld and the soldier handler set).</summary>
    private readonly HwanSoldierNamespace _ns = new("QNO_EU_HWAN_1_1", true, "ARCHER",
        new QuestSoldierPlace("MOB_QT_EU_SOLDIER_01_1", 22454, 1102.0f, 91.0f, 704.0f),
        new QuestSoldierPlace("MOB_QT_EU_SOLDIER_01_2", 22454, 1149.0f, 91.0f, 653.0f),
        false, 30000, "SN_TALK_QNO_EU_HWAN_1_1_11", "SN_TALK_QNO_EU_HWAN_1_1_09", "SN_TALK_QNO_EU_HWAN_1_1_08", true, true,
        "MOB_QT_EU_SOLDIER_01_1", "MOB_QT_EU_SOLDIER_01_1", false);

    /// <summary>
    /// vf55 (0x8FA190): the stores in the binary's order (no pre-quest; flag 0x100 and the country 1);
    /// without the instance world INS_QNO_EU_HWAN_1_1 0 before the handler and the mission (its type
    /// is not checked). Then the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_HWAN_1_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        cond.TimerKind = 1;
        cond.Flags |= 0x100;
        cond.Country = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        By56C = 1;
        if (!HelpersHWAN.SetupInstanceWorld(game, this, _ns, "INS_QNO_EU_HWAN_1_1", false, () => _ns.NewOnSetupQuest(game)))
            return 0;
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Contents = "SN_CON_QNO_EU_HWAN_1_1",
            MonsterCount = 1,
            Dw109 = 1,
            Dw149 = 1,
            Index = 0,
        };
        kill.Monsters[0] = "MOB_QT_EU_SOLDIER_01_1";
        kill.B10D[0] = 1;
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_HWAN_1_1_01";
        TalkAccept = "SN_TALK_QNO_EU_HWAN_1_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_HWAN_1_1_03";
        TalkCannot = "SN_TALK_QNO_EU_HWAN_1_1_04";
        TalkReward = "SN_TALK_QNO_EU_HWAN_1_1_07";
        ChatComplete = "SN_TALK_QNO_EU_HWAN_1_1_09";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>vf22 (0x8FA490, group Q088): QuestScript::HwanItemTalk without an item, the "cannot" answer _05. NULL player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.HwanItemTalk(game, this, obj, nKind, pc, null, 0, "SN_TALK_QNO_EU_HWAN_1_1_05") : 0;

    /// <summary>29 (sub_8FA980, folded; this .obj): QuestScript::ResetDialogQuest without an item. NULL player: 0.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResetDialogQuest(game, this, pc, null) : 0;

    /// <summary>vf32 (0x8FAA00; event 14): QuestScript::CountDownInWorld with the empty tick text (byte_AE07FC), without the 5 s tick. NULL player: 0.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.CountDownInWorld(game, this, pc, "", false) : 0;

    /// <summary>42 (sub_908350, folded; QNO_EU_HWAN_2_1.cpp): QuestScript::ResendInstanceTime. NULL player: 0.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendInstanceTime(game, this, pc) : 0;

    /// <summary>43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value. NULL player: 0.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>vf103 (0x8FA850, group Q026): QuestScript::CreateJobInstance, 12 minutes, with the job test. 1 when it was created.</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateJobInstance(game, this, pc, 720000, "SN_TALK_QNO_EU_HWAN_1_1_10") ? 1 : 0;

    /// <summary>104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
