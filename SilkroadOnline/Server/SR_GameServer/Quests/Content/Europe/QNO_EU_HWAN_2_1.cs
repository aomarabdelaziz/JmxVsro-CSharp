using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_HWAN_2_1 (QNO_EU_HWAN_2_1.cpp; object g_QNO_EU_HWAN_2_1 0xD5E410, dynamic initializer sub_9076E0, template Q001): after QNO_EU_HWAN_1_6 (level and party
/// level 100) at NPC_EU_GENERAL; an instance quest (INS_QNO_EU_HWAN_2_1, 15 minutes, for job state 4). One kill of
/// MOB_QT_EU_SOLDIER_02_1 (kind 2) and a catch-style mission (kind 8: 50 x ITEM_QNO_EU_WHAN_2_1_01). Killing
/// MOB_QT_EU_SOLDIER_02_1 / _02_2 (event 29) wakes the soldier of the world layer
/// (QNO_EU_HWAN_2_1_SOLDIER / _SOLDIER_DOCTOR) with an OnTimer_Second handler. The handler namespace QNO_EU_HWAN_2_1
/// (g_dwQuestID 0xC82774, g_InstanceWorld 0xC676E8) is a <see cref="HwanSoldierNamespace"/>: OnSetupQuest (QUEST_ON_SETUP_INSTANCE_TIME, without the world check), OnEnterWorld
/// QUEST_ON_ENTER_WORLD_SOLDIER "DOCTOR", OnUpdate QUEST_ON_UPDATE_HWAN_SOLDIER, OnDeadForSoldier_2_1
/// (Q025), OnDeadForSoldier_2_2 (Q102, respawn), OnTimer_Second (Q103).
/// </summary>
public sealed class QNO_EU_HWAN_2_1() : BasicQuest("QNO_EU_HWAN_2_1"), IQuestCreateInstance, IQuestEnterInstance
{
    /// <summary>s_pszEUHwan21Item.</summary>
    private const string Item = "ITEM_QNO_EU_WHAN_2_1_01";

    /// <summary>The two soldiers of OnEvent29 (s_apszMob), in the binary's order.</summary>
    private static readonly string[] SoldierMobs = ["MOB_QT_EU_SOLDIER_02_1", "MOB_QT_EU_SOLDIER_02_2"];

    /// <summary>The world layer values of OnEvent29 (s_apszLayer).</summary>
    private static readonly string[] SoldierLayers = ["QNO_EU_HWAN_2_1_SOLDIER", "QNO_EU_HWAN_2_1_SOLDIER_DOCTOR"];

    /// <summary>The handler namespace QNO_EU_HWAN_2_1 (g_dwQuestID, g_InstanceWorld and the soldier handler set).</summary>
    private readonly HwanSoldierNamespace _ns = new("QNO_EU_HWAN_2_1", false, "DOCTOR",
        new QuestSoldierPlace("MOB_QT_EU_SOLDIER_02_1", 22454, 1102f, 91f, 704f),
        new QuestSoldierPlace("MOB_QT_EU_SOLDIER_02_2", 22454, 1149f, 91f, 653f),
        true, 600000, "SN_TALK_QNO_EU_HWAN_2_1_14", "SN_TALK_QNO_EU_HWAN_2_1_12", "SN_TALK_QNO_EU_HWAN_2_1_11", false, false,
        "MOB_QT_EU_SOLDIER_02_1", "MOB_QT_EU_SOLDIER_02_2", true);

    /// <summary>
    /// vf55 (0x907750): the stores in the binary's order; without the instance world INS_QNO_EU_HWAN_2_1 0 before
    /// the handler and the missions (its type is not checked). RewardChoices 1; the catch mission
    /// at NPC_CH_GENARAL with the contents SN_CON_QNO_CH_HWAN_2_1 (the binary's). Then the reward (slot 95 with 1) and the item
    /// registration: 1 when both succeeded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_HWAN_2_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_HWAN_1_6");
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 100;
        cond.TimerKind = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        By56C = 1;
        if (!HelpersHWAN.SetupInstanceWorld(game, this, _ns, "INS_QNO_EU_HWAN_2_1", false, () => _ns.NewOnSetupQuest(game)))
            return 0;
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_EU_HWAN_2_1",
            MonsterCount = 1,
            Dw109 = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_EU_SOLDIER_02_1";
        kill.B10D[0] = 1;
        Missions.Add(kill);
        QuestMission8 capture = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_CH_GENARAL",
            Contents = "SN_CON_QNO_CH_HWAN_2_1",
            Dw71 = 0,
            By79 = 1,
            CatchItemCodeName = Item,
        };
        capture.Dw19[0] = 1;
        capture.Dw19[1] = 50;
        capture.Items[0] = Item;
        Missions.Add(capture);
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_HWAN_2_1_01";
        TalkAccept = "SN_TALK_QNO_EU_HWAN_2_1_03";
        TalkNoReward = "SN_TALK_QNO_EU_HWAN_2_1_02";
        TalkCannot = "SN_TALK_QNO_EU_HWAN_2_1_04";
        TalkFail = "SN_TALK_QNO_EU_HWAN_2_1_06";
        TalkReward = "SN_TALK_QNO_EU_HWAN_2_1_10";
        ChatComplete = "SN_TALK_QNO_EU_HWAN_2_1_12";
        return LoadReward(game, ID, 1) != 0 && RegisterAtItem(game, Item) != 0 ? 1 : 0;
    }

    /// <summary>vf01 (0x908190, group Q106; QUEST_CHECK_RAISE_ASK_DATA): <see cref="QuestTemplates.CheckRaiseAskData"/> (always false).</summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        QuestTemplates.CheckRaiseAskData(this, pc, item, Item);

    /// <summary>vf22 (0x907B40, group Q104): QuestScript::HwanItemTalk with 50 x the item and the "cannot" answer _05. NULL player: 0.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.HwanItemTalk(game, this, obj, nKind, pc, Item, 50, "SN_TALK_QNO_EU_HWAN_2_1_05") : 0;

    /// <summary>29 (0x908100, group Q105; QUEST_DROP_RESET_TAKE_ITEM): the quest data reset (W06 too) and the item taken back.</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestTemplates.DropResetTakeItems(game, this, obj, true, Item);

    /// <summary>32 (sub_90B300, folded; QNO_EU_HWAN_2_5.cpp): QuestScript::CountDownInWorld without a tick text. NULL player: 0.</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.CountDownInWorld(game, this, pc) : 0;

    /// <summary>
    /// 41 (0x9081E0; event 29; the player, the monster): QuestScript::WakeLayerSoldier with the two
    /// soldiers, their layer values and the namespace's OnTimer_Second. NULL player: 0.
    /// </summary>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.WakeLayerSoldier(game, this, pc, other as GameObject, SoldierMobs, SoldierLayers, () => _ns.NewOnTimerSecond(game))
            : 0;

    /// <summary>42 (sub_908350, folded; QNO_EU_HWAN_2_1.cpp): QuestScript::ResendInstanceTime. NULL player: 0.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendInstanceTime(game, this, pc) : 0;

    /// <summary>43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value. NULL player: 0.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// vf103 (0x907FD0, group Q026): QuestScript::CreateJobInstance, 15 minutes, with the job test; the
    /// text of QNO_CH_HWAN_1_1 (_10), as the binary. 1 when it was created.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreateJobInstance(game, this, pc, 900000, "SN_TALK_QNO_CH_HWAN_1_1_10") ? 1 : 0;

    /// <summary>104 (sub_902360, folded with the slots 104 of the other Hwan instance quests; QNO_CH_HWAN_2_1.cpp): QuestScript::RaiseInstance.</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) => QuestScriptUtil.RaiseInstance(game, this, pc);
}
