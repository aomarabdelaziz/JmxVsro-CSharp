using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.China;

/// <summary>
/// CQNO_CH_HWAN_1_5 (QNO_EU_HWAN_1_1.cpp; object g_QNO_CH_HWAN_1_5 0xD58C90, dynamic initializer sub_8F75D0, template Q001): after QNO_CH_HWAN_1_4_1 (level and party
/// level 95) at NPC_CH_SHAMAN; an instance quest (INS_QNO_CH_HWAN_1_5, 12 minutes): one kill of MOB_QT_CH_CHARGHOST_01 (kind 2) and ITEM_QNO_CH_HWAN_1_5_01
/// brought back (kind 4). The handler namespace QNO_CH_HWAN_1_5 (g_dwQuestID 0xC82758, g_InstanceWorld 0xC676D4) is a <see cref="HwanGhostNamespace"/>:
/// the ghost MOB_QT_CH_CHARGHOST_01 at region 25253 (177, 233, 684), AI / spawn flags 1, its no-body text
/// SN_TALK_QNO_CH_HWAN_1_5_09, the items ITEM_QNO_CH_HWAN_1_5_01 / ITEM_QNO_CH_HWAN_1_5_02, the update text SN_TALK_QNO_CH_HWAN_1_5_10.
/// </summary>
public sealed class QNO_CH_HWAN_1_5() : BasicQuest("QNO_CH_HWAN_1_5"), IQuestCreateInstance, IQuestEnterInstance
{
    /// <summary>The handler namespace QNO_CH_HWAN_1_5 (g_dwQuestID, g_InstanceWorld and the ghost handler set).</summary>
    private readonly HwanGhostNamespace _ns = new("QNO_CH_HWAN_1_5", "MOB_QT_CH_CHARGHOST_01", "SN_TALK_QNO_CH_HWAN_1_5_09", "ITEM_QNO_CH_HWAN_1_5_01", "ITEM_QNO_CH_HWAN_1_5_02",
                                                  25253, 177f, 233f, 684f, 1, 1, "SN_TALK_QNO_CH_HWAN_1_5_10");

    /// <summary>
    /// vf55 (0x8F7640): the stores in the binary's order; without the instance world INS_QNO_CH_HWAN_1_5 (or one
    /// that is not of type 1) 0 before the handler and the missions. The kill mission (MOB_QT_CH_CHARGHOST_01, Dw109 1, B10D[0] 1, Dw149 1)
    /// and the bring mission (ITEM_QNO_CH_HWAN_1_5_01 to NPC_CH_SHAMAN), then the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CH_HWAN_1_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CH_HWAN_1_4_1");
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 95;
        cond.TimerKind = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_SHAMAN";
        By56C = 1;
        if (!HelpersHWAN.SetupInstanceWorld(game, this, _ns, "INS_QNO_CH_HWAN_1_5", true, () => _ns.NewOnSetupQuest(game)))
            return 0;
        Npcs2.Add("NPC_CH_SHAMAN");
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_CH_HWAN_1_5",
            MonsterCount = 1,
            Dw109 = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_CH_CHARGHOST_01";
        kill.B10D[0] = 1;
        Missions.Add(kill);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_CH_HWAN_1_5",
            NpcCodeName = "NPC_CH_SHAMAN",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = "ITEM_QNO_CH_HWAN_1_5_01";
        bring.Dw19[1] = 1;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_CH_SHAMAN_QS";
        TalkProgress = "SN_TALK_QNO_CH_HWAN_1_5_01";
        TalkAccept = "SN_TALK_QNO_CH_HWAN_1_5_02";
        TalkNoReward = "SN_TALK_QNO_CH_HWAN_1_5_05";
        TalkCannot = "SN_TALK_QNO_CH_HWAN_1_5_04";
        TalkReward = "SN_TALK_QNO_CH_HWAN_1_5_06";
        ChatComplete = "SN_TALK_QNO_CH_HWAN_1_5_07";
        TalkFail = "SN_TALK_QNO_CH_HWAN_1_5_08";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8F7A00, group Q028): QuestScript::HwanItemTalk: one ITEM_QNO_CH_HWAN_1_5_01 given at the accept; the
    /// "cannot" text is the literal "_03" with the answer "_04"; the pay removes ITEM_QNO_CH_HWAN_1_5_02. NULL player: 0.
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? QuestScriptUtil.HwanItemTalk(game, this, obj, nKind, pc, "ITEM_QNO_CH_HWAN_1_5_01", 1,
                                           "SN_TALK_QNO_CH_HWAN_1_5_04", "SN_TALK_QNO_CH_HWAN_1_5_03", "ITEM_QNO_CH_HWAN_1_5_02")
            : 0;

    /// <summary>24 (sub_8F7E70, folded; QNO_EU_HWAN_1_1.cpp): QuestScript::HwanKillMissions (the player, the monster). NULL player: 0.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.HwanKillMissions(game, this, pc, nEvent, nKind, other as GameObject) : 0;

    /// <summary>29 (0x8F8130; template Q012 QUEST_DROP_TAKE_ITEMS): ITEM_QNO_CH_HWAN_1_5_01 and ITEM_QNO_CH_HWAN_1_5_02 taken back.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, false, "ITEM_QNO_CH_HWAN_1_5_01", "ITEM_QNO_CH_HWAN_1_5_02");

    /// <summary>32 (sub_9055D0, folded; QNO_EU_HWAN_2_1.cpp by address): QuestScript::CountDownInWorld with the tick text (byte_AE07FC, the empty string). NULL player: 0.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.CountDownInWorld(game, this, pc, "") : 0;

    /// <summary>43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value. NULL player: 0.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// vf103 (0x8F8010, group Q029): QuestScript::CreateJobInstance, 12 minutes, no job test; the text
    /// of QNO_CH_HWAN_1_1 (_10), as the binary. 1 when it was created.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateJobInstance(game, this, pc, 720000, "SN_TALK_QNO_CH_HWAN_1_1_10", false) ? 1 : 0;

    /// <summary>104 (sub_902360, folded; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
