using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_11_1 (QNO_EU_EASTEU_11_1.cpp, C127; object g_QNO_EU_EASTEU_11_1 0xD3FD58, dynamic
/// initializer sub_8AD9D0, template Q001): the catch quest after QNO_EU_EASTEU_11 (level 5, party
/// level 16) at NPC_EU_WITCH: the item ITEM_QNO_EU_EASTEU_11_02 used on a selected MOB_EU_LADON catches it as the COS
/// MOB_QT_01_LADON_COS (20 seconds); the item can be fetched from the NPC once a game day (m_w0C).
/// </summary>
public sealed class QNO_EU_EASTEU_11_1() : BasicQuest("QNO_EU_EASTEU_11_1")
{
    /// <summary>The catch item.</summary>
    private const string Item = "ITEM_QNO_EU_EASTEU_11_02";

    /// <summary>The monster caught.</summary>
    private const string Mob = "MOB_EU_LADON";

    /// <summary>The COS of the catch.</summary>
    private const string Cos = "MOB_QT_01_LADON_COS";

    /// <summary>The answer of the fetch page (20).</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_EU_EASTEU_11_1_12"];

    /// <summary>
    /// vf55 (0x8ADA40): the stores in the binary's order (one catch mission, kind 8); the reward, then
    /// the catch monster (slot 91 with 15): 1 when both loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_11_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_EASTEU_11");
        cond.Flags |= 1;
        cond.PartyLevel = 16;
        cond.MinLevel = 5;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 1;
        QuestMission8 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_11_1",
            Dw6D = 50,
        };
        mission.Dw19[0] = 1;
        mission.Dw19[1] = 5;
        mission.Items[0] = Item;
        Missions.Add(mission);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_11_1_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_11_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_11_1_03";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_11_1_06";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_11_1_04";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_11_1_07";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_11_1_08";
        int nResult = LoadReward(game, ID, 0);
        if (nResult == 0)
            return nResult;
        return SetCatchMonster(game, Cos, 15) != 0 ? 1 : 0;
    }

    /// <summary>vf32 (0x8ADCF0, event 14, group Q075): QuestScript::CatchTimerTick ("_09" / "_16" / "_17").</summary>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchTimerTick(game, this, pc, "SN_TALK_QNO_EU_EASTEU_11_1_09", "SN_TALK_QNO_EU_EASTEU_11_1_16",
                                             "SN_TALK_QNO_EU_EASTEU_11_1_17")
            : 0;

    /// <summary>vf39 (0x8ADE80, event 25, group Q038): QuestScript::CatchOnEvent25 (the hand-in text "_10", the lost text "_11").</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.CatchOnEvent25(game, this, pc, other as GameObject, Cos, "SN_TALK_QNO_EU_EASTEU_11_1_10",
                                             "SN_TALK_QNO_EU_EASTEU_11_1_11")
            : 0;

    /// <summary>
    /// vf22 (0x8AE040): <see cref="HelpersEAST.WitchCatchTalk"/> (CanPayQuest before the reward window, "_06" without; fetched today "_14", the
    /// fetch page "_05" with "_12").
    /// </summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc
            ? HelpersEAST.WitchCatchTalk(game, this, obj, nKind, pc, Item, false, "SN_TALK_QNO_EU_EASTEU_11_1_06",
                                         "SN_TALK_QNO_EU_EASTEU_11_1_14", "SN_TALK_QNO_EU_EASTEU_11_1_05", FetchAnswer)
            : 0;

    /// <summary>Slot 23 (sub_8AEC40, QNO_EU_EASTEU_12.cpp by address): <see cref="SharedEAST.SaveGameDayEvent05"/>.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>
    /// vf01 (0x8AE6C0; the player, the item): CQNO_EU_EASTEU_5's body with the volatile quest data
    /// required: ITEM_QNO_EU_EASTEU_11_02 on a selected catchable MOB_EU_LADON within 300 (texts
    /// "_18" held, "_20" not catchable, "_19" missed; 20 seconds). True after a try.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        HelpersEAST.CatchRaise(game, this, pc, item, Item, Mob, "SN_TALK_QNO_EU_EASTEU_11_1_18",
                               "SN_TALK_QNO_EU_EASTEU_11_1_20", "SN_TALK_QNO_EU_EASTEU_11_1_19", 20, true) != 0;

    /// <summary>
    /// vf42 (0x8AEAB0, event 30): sub_8E1450's body (CQNO_EU_EASTEU_5::RespawnCatchCOS) with the
    /// volatile quest data required: <see cref="HelpersEAST.RespawnCatchCos"/>.
    /// </summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? HelpersEAST.RespawnCatchCos(game, this, pc, true) : 0;
}
