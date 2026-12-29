using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_ORNAMENT_4 (QNO_TQ_ORNAMENT_4.cpp, C131; object g_QNO_TQ_ORNAMENT_4 0xD50EC8, dynamic
/// initializer sub_8D9C70, template Q001): the tomb instance quest of
/// <see cref="QNO_TQ_STONEBOARD_4"/> again (the shared bodies are QuestScript::TombTalk / TombKill /
/// TombDropReset) after QNO_TQ_ORNAMENT_3 (level 84, party level 95) at NPC_CH_ACCESSORY: the
/// party leader at the snake place (region 0x8005, 184 / 72 / 157, range 2000, same region) uses
/// ITEM_QNO_TQ_ORNAMENT_4_04 (holding _01 too) to open the world INS_QNO_TQ_ORNAMENT_4 (31
/// minutes) for the members in his region; one kill of MOB_QT_TQ_SNAKEGENERAL4 turns _01 / _04
/// into _02 (taken by the pay). The handlers of the RTTI namespace QNO_TQ_ORNAMENT_4 are
/// <see cref="TqGeneralNamespace"/>.
/// </summary>
public sealed class QNO_TQ_ORNAMENT_4() : BasicQuest("QNO_TQ_ORNAMENT_4"), IQuestCreateInstance
{
    private const string Item1 = "ITEM_QNO_TQ_ORNAMENT_4_01";
    private const string Item2 = "ITEM_QNO_TQ_ORNAMENT_4_02";
    private const string Item4 = "ITEM_QNO_TQ_ORNAMENT_4_04";
    private const string Full = "SN_TALK_QNO_TQ_ORNAMENT_4_27";

    /// <summary>s_Orn4Texts: the texts of the tomb quest shape; no page 30 (the accept answer is Answers[0]).</summary>
    private static readonly TombQuestTexts Texts = new(Item1, Item2, Item4,
        "SN_TALK_QNO_TQ_ORNAMENT_4_11", "SN_TALK_QNO_TQ_ORNAMENT_4_17", "SN_TALK_QNO_TQ_ORNAMENT_4_18", null, null, false, false);

    /// <summary>The handlers of the namespace QNO_TQ_ORNAMENT_4 (g_dwQuestID 0xC8272C, g_InstanceWorld 0xC676B4).</summary>
    internal QuestNamespace Ns { get; } = new TqGeneralNamespace("QNO_TQ_ORNAMENT_4",
        ["MOB_QT_TQ_SNAKEGENERAL1", "MOB_QT_TQ_SNAKEGENERAL2", "MOB_QT_TQ_SNAKEGENERAL3", "MOB_QT_TQ_SNAKEGENERAL4"], QuestTqRadius.Wide,
        ["SN_TALK_QNO_TQ_ORNAMENT_4_06", "SN_TALK_QNO_TQ_ORNAMENT_4_09", "SN_TALK_QNO_TQ_ORNAMENT_4_12", "SN_TALK_QNO_TQ_ORNAMENT_4_15"],
        "SN_TALK_QNO_TQ_ORNAMENT_4_26", "SN_TALK_QNO_TQ_ORNAMENT_4_24", "SN_TALK_QNO_TQ_ORNAMENT_4_25",
        ["SN_TALK_QNO_TQ_ORNAMENT_4_08", "SN_TALK_QNO_TQ_ORNAMENT_4_11", "SN_TALK_QNO_TQ_ORNAMENT_4_14", "SN_TALK_QNO_TQ_ORNAMENT_4_17"], false,
        ["SN_TALK_QNO_TQ_ORNAMENT_4_07", "SN_TALK_QNO_TQ_ORNAMENT_4_10", "SN_TALK_QNO_TQ_ORNAMENT_4_13"],
        "SN_TALK_QNO_TQ_ORNAMENT_4_16", QuestTqPoint.Return);

    /// <summary>
    /// vf55 (0x8D9CE0): the stores in the binary's order; without the instance world (or one not
    /// of type 1) 0 before the handler and the mission; then the reward and _04 registered.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_ORNAMENT_3");
        cond.Flags |= 1;
        cond.PartyLevel = 95;
        cond.MinLevel = 84;
        cond.Flags |= 0x10000;
        DivideType = 0;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_ACCESSORY";
        By56C = 1;
        if (HelpersTQB.FindInstanceWorld(game, "INS_QNO_TQ_ORNAMENT_4", true) is not { } world)
            return 0;
        HelpersTQB.RegisterInstance(game, this, Ns, world, new OnSetupInstanceHandler(game, Ns));
        Npcs2.Add("NPC_CH_ACCESSORY");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_ORNAMENT_4_01",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_TQ_SNAKEGENERAL4";
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CH_ACCESSORY_QS";
        TalkProgress = "SN_TALK_QNO_TQ_ORNAMENT_4_01";
        TalkAccept = "SN_TALK_QNO_TQ_ORNAMENT_4_02";
        TalkNoReward = "SN_TALK_QNO_TQ_ORNAMENT_4_03";
        TalkCannot = "SN_TALK_QNO_TQ_ORNAMENT_4_04";
        TalkFail = "SN_TALK_QNO_TQ_ORNAMENT_4_05";
        TalkReward = "SN_TALK_QNO_TQ_ORNAMENT_4_18";
        ChatDeliver = "SN_TALK_QNO_TQ_ORNAMENT_4_19";
        ChatComplete = "SN_TALK_QNO_TQ_ORNAMENT_4_20";
        TalkParty = "SN_TALK_QNO_TQ_ORNAMENT_4_21";
        return LoadReward(game, ID, 0) != 0 && RegisterAtItem(game, Item4) != 0 ? 1 : 0;
    }

    /// <summary>vf24 (0x8DA060, group Q083): QuestScript::TombKill.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TombKill(game, this, pc, nEvent, nKind, other as GameObject, Texts) : 0;

    /// <summary>vf22 (0x8DA2A0): QuestScript::TombTalk (STONEBOARD_4's talk without the page 30).</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TombTalk(game, this, obj, nKind, pc, Texts) : 0;

    /// <summary>Slot 23 (sub_8B5F90, folded; QNO_EU_EASTEU_21.cpp): QuestScript::StampDayThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>vf29 (0x8DAFE0, event 8; group Q084): QuestScript::TombDropReset (_01, _04, _02).</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TombDropReset(game, this, pc, Item1, Item4, Item2) : 0;

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// vf103 (0x8DA980): QuestScript::CreatePartyInstance, 31 minutes, the members' quest data
    /// first, a member without an earlier run needs _01 and _04, only the members in the leader's
    /// region.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1860000, Full, Item1, true, Item4, null, false, true) ? 1 : 0;

    /// <summary>
    /// vf01 (0x8DAD20; the player, the item): _04 used with quest data while in progress, not
    /// teleporting, in the default world (1), holding _01 and _04: within 2000 of the snake place
    /// and in its region (&amp; 0x7FFF; else "_23"), in a shared party (else "_21"), the party leader
    /// (else "_22") opens the instance (slot 103, its result not read). Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Item4, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID) || pc.TeleportState != 0)
            return false;
        if (pc.WorldID != 1)
            return false;
        if (QuestScriptUtil.InquireItem(game, pc, Item1, 2, -1) == 0 || QuestScriptUtil.InquireItem(game, pc, Item4, 2, -1) == 0)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeSnake = new((RegionId)0x8005, new Vector3(184.0f, 72.0f, 157.0f));
        if (!QuestServer.IsInRange(placePlayer, placeSnake, 2000) ||
            ((placeSnake.Region.Value ^ placePlayer.Region.Value) & 0x7FFF) != 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_ORNAMENT_4_23");
            return false;
        }
        if (IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_ORNAMENT_4_21");
            return false;
        }
        bool? bLeader = HelpersTQB.IsPartyLeader(pc);
        if (bLeader != null)
        {
            if (bLeader == false)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_ORNAMENT_4_22");
                return false;
            }
            CreateInstance(game, pc);
        }
        return false;
    }
}
