using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_4 (QNO_TQ_BAEKRYOUNG_4.cpp, C131; object g_QNO_TQ_BAEKRYOUNG_4 0xD52A20,
/// dynamic initializer sub_8E0320, template Q001): the catch quest after QNO_TQ_BAEKRYOUNG_3
/// (level 88, party level 98) at NPC_CH_POTION: the item ITEM_QNO_TQ_BAEKRYEONG_4_01 used on a
/// selected MOB_TQ_SNAKEMAN_CLON catches it as the COS MOB_QT_TQ_SNAKEMAN_CLON_COS (60 seconds);
/// the item can be fetched from the NPC once a game day (m_w0C). The texts are spelt BAEKRYEONG.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_4() : BasicQuest("QNO_TQ_BAEKRYOUNG_4")
{
    /// <summary>s_pszBaek4Item: the catch item.</summary>
    private const string Baek4Item = "ITEM_QNO_TQ_BAEKRYEONG_4_01";

    /// <summary>s_pszBaek4COS: the caught COS.</summary>
    private const string Baek4Cos = "MOB_QT_TQ_SNAKEMAN_CLON_COS";

    /// <summary>The single answer of the fetch page 20.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_TQ_BAEKRYEONG_4_06"];

    /// <summary>
    /// vf55 (0x8E0390). The stores in the binary's order; the catch mission (kind 8) at
    /// NPC_CH_POTION; the reward (slot 95 with 0; 0 stops), then the catch monster (the COS, 15):
    /// 1 when set.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_3");
        cond.Flags |= 1;
        cond.PartyLevel = 98;
        cond.MinLevel = 88;
        cond.ResetBlock = 0;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_CH_POTION";
        Npcs2.Add("NPC_CH_POTION");
        RewardChoices = 1;
        QuestMission8 pMission = new() { Server = game.Quests.Server };
        pMission.Dw19[0] = 1;
        pMission.QuestID = ID;
        pMission.Index = 0;
        pMission.NpcCodeName = "NPC_CH_POTION";
        pMission.Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_4_01";
        pMission.Dw19[1] = 5;
        pMission.Items[0] = Baek4Item;
        pMission.Dw6D = 50;
        Missions.Add(pMission);
        TalkMenuTitle = "SN_NPC_CH_POTION_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_4_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_4_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_4_03";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_4_09";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_4_04";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_4_10";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_4_11";
        int nResult = LoadReward(game, ID, 0);
        if (nResult == 0)
            return nResult;
        return SetCatchMonster(game, Baek4Cos, 15) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8E0640, event 14, group Q074: CQNO_EU_EASTEU_5::OnEvent14's shape): QuestScript::CatchTimerTick ("_13" / "_19" / "_20", the time limit cleared, every 5 seconds).</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchTimerTick(game, this, pc, "SN_TALK_QNO_TQ_BAEKRYEONG_4_13", "SN_TALK_QNO_TQ_BAEKRYEONG_4_19",
                                             "SN_TALK_QNO_TQ_BAEKRYEONG_4_20", true, 5)
            : 0;

    /// <summary>vf39 (0x8E07E0, event 25, group Q038): QuestScript::CatchOnEvent25 (the hand-in text "_14", the lost text "_15").</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchOnEvent25(game, this, pc, other as GameObject, Baek4Cos, "SN_TALK_QNO_TQ_BAEKRYEONG_4_14",
                                             "SN_TALK_QNO_TQ_BAEKRYEONG_4_15")
            : 0;

    /// <summary>
    /// vf22 (0x8E09A0; the NPC, event, the answer kind, the player): CQNO_EU_EASTEU_17_1's talk
    /// without the slot check before the reward window (<see cref="HelpersTQB.CatchFetchTalk"/>; "_08"
    /// fetched today, the fetch page "_05" with "_06", "_07" after a fetch).
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? HelpersTQB.CatchFetchTalk(game, this, obj, nKind, pc, Baek4Item, false, "SN_TALK_QNO_TQ_BAEKRYEONG_4_08",
                                        "SN_TALK_QNO_TQ_BAEKRYEONG_4_05", FetchAnswer, "SN_TALK_QNO_TQ_BAEKRYEONG_4_07")
            : 0;

    /// <summary>Slot 23 (sub_8E15E0, C127): QuestScript::SaveThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.SaveThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>
    /// vf01 (0x8E1030; the player, the item used): QuestScript::CatchRaiseOnce (the item on
    /// MOB_TQ_SNAKEMAN_CLON; "_17" held and busy, "_18" not catchable, "_12" missed; 60 seconds;
    /// the "too far" arguments 0, 1). True after a try.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        QuestScriptUtil.CatchRaiseOnce(game, this, pc, item, Baek4Item, "MOB_TQ_SNAKEMAN_CLON", "SN_TALK_QNO_TQ_BAEKRYEONG_4_17",
                                       "SN_TALK_QNO_TQ_BAEKRYEONG_4_17", "SN_TALK_QNO_TQ_BAEKRYEONG_4_18",
                                       "SN_TALK_QNO_TQ_BAEKRYEONG_4_12", 60, 0, 1) != 0;

    /// <summary>Slot 42 (sub_8E1450, C131): <see cref="SharedTQB.RespawnCatchCOS"/>.</summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? SharedTQB.RespawnCatchCOS(game, this, pc) : 0;
}
