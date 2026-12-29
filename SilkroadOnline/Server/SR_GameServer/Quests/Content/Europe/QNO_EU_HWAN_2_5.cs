using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_5 (QNO_EU_HWAN_2_5.cpp; object g_QNO_EU_HWAN_2_5 0xD5F9F0, dynamic initializer sub_90A8B0, template Q001): after QNO_EU_HWAN_2_4 (level and party
/// level 100) at NPC_EU_WITCH; an instance quest (INS_QNO_EU_HWAN_2_5, 12 minutes): one kill of MOB_QT_CH_CHARGHOST_02 (kind 2) and ITEM_QNO_EU_HWAN_2_5_01
/// brought back (kind 4). The handler namespace QNO_EU_HWAN_2_5 (g_dwQuestID 0xC82778, g_InstanceWorld 0xC676EC) is a <see cref="HwanGhostNamespace"/>:
/// the ghost MOB_QT_CH_CHARGHOST_02 at region 27728 (1752, 693, 1673), AI / spawn flags 0, its no-body text
/// SN_TALK_QNO_EU_HWAN_2_5_09, the items ITEM_QNO_EU_HWAN_2_5_01 / ITEM_QNO_CH_HWAN_2_5_02, the update text SN_TALK_QNO_EU_HWAN_2_5_10.
/// </summary>
public sealed class QNO_EU_HWAN_2_5() : BasicQuest("QNO_EU_HWAN_2_5"), IQuestCreateInstance, IQuestEnterInstance
{
    /// <summary>The handler namespace QNO_EU_HWAN_2_5 (g_dwQuestID, g_InstanceWorld and the ghost handler set).</summary>
    private readonly HwanGhostNamespace _ns = new("QNO_EU_HWAN_2_5", "MOB_QT_CH_CHARGHOST_02", "SN_TALK_QNO_EU_HWAN_2_5_09", "ITEM_QNO_EU_HWAN_2_5_01", "ITEM_QNO_CH_HWAN_2_5_02",
                                                  27728, 1752f, 693f, 1673f, 0, 0, "SN_TALK_QNO_EU_HWAN_2_5_10");

    /// <summary>
    /// vf55 (0x90A920): the stores in the binary's order; without the instance world INS_QNO_EU_HWAN_2_5 (or one
    /// that is not of type 1) 0 before the handler and the missions. The kill mission (MOB_QT_CH_CHARGHOST_02, Dw149 1)
    /// and the bring mission (ITEM_QNO_EU_HWAN_2_5_01 to NPC_EU_WITCH), then the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_HWAN_2_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_HWAN_2_4");
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 100;
        cond.TimerKind = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        By56C = 1;
        if (!HelpersHWAN.SetupInstanceWorld(game, this, _ns, "INS_QNO_EU_HWAN_2_5", true, () => _ns.NewOnSetupQuest(game)))
            return 0;
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_HWAN_2_5",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_CH_CHARGHOST_02";
        Missions.Add(kill);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_HWAN_2_5",
            NpcCodeName = "NPC_EU_WITCH",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = "ITEM_QNO_EU_HWAN_2_5_01";
        bring.Dw19[1] = 1;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_HWAN_2_5_01";
        TalkAccept = "SN_TALK_QNO_EU_HWAN_2_5_02";
        TalkNoReward = "SN_TALK_QNO_EU_HWAN_2_5_05";
        TalkCannot = "SN_TALK_QNO_EU_HWAN_2_5_03";
        TalkReward = "SN_TALK_QNO_EU_HWAN_2_5_07";
        ChatComplete = "SN_TALK_QNO_EU_HWAN_2_5_08";
        TalkFail = "SN_TALK_QNO_EU_HWAN_2_5_06";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x90ACD0, group Q028): QuestScript::HwanItemTalk: one ITEM_QNO_EU_HWAN_2_5_01 given at the accept; the
    /// "cannot" text is the literal "_03" with the answer "_04"; the pay removes ITEM_QNO_CH_HWAN_2_5_02. NULL player: 0.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? QuestScriptUtil.HwanItemTalk(game, this, obj, nKind, pc, "ITEM_QNO_EU_HWAN_2_5_01", 1,
                                           "SN_TALK_QNO_EU_HWAN_2_5_04", "SN_TALK_QNO_EU_HWAN_2_5_03", "ITEM_QNO_CH_HWAN_2_5_02")
            : 0;

    /// <summary>24 (sub_8F7E70, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::HwanKillMissions (the player, the monster). NULL player: 0.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.HwanKillMissions(game, this, pc, nEvent, nKind, other as GameObject) : 0;

    /// <summary>29 (0x90B260; template Q012 QUEST_DROP_TAKE_ITEMS): ITEM_QNO_EU_HWAN_2_5_01 and ITEM_QNO_CH_HWAN_2_5_02 taken back.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, false, "ITEM_QNO_EU_HWAN_2_5_01", "ITEM_QNO_CH_HWAN_2_5_02");

    /// <summary>32 (sub_90B300, folded; this .obj): QuestScript::CountDownInWorld without a tick text. NULL player: 0.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.CountDownInWorld(game, this, pc) : 0;

    /// <summary>43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value. NULL player: 0.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// vf103 (0x90B140, group Q029): QuestScript::CreateJobInstance, 12 minutes, no job test; the text
    /// of QNO_CH_HWAN_1_1 (_10), as the binary. 1 when it was created.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateJobInstance(game, this, pc, 720000, "SN_TALK_QNO_CH_HWAN_1_1_10", false) ? 1 : 0;

    /// <summary>104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
