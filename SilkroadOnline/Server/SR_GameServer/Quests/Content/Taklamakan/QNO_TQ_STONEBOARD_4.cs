using System.Numerics;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_STONEBOARD_4 (QNO_TQ_STONEBOARD_4.cpp, C127; object g_QNO_TQ_STONEBOARD_4 0xD51F30,
/// dynamic initializer sub_8DE650, template Q001): the instance quest after QNO_TQ_STONEBOARD_3
/// (level 80, party level 90) at NPC_CH_SHAMAN: the party leader near one of the two tomb places
/// (region 0x8007, -3 / 11 / 674 or 2 / 11 / 1090) uses ITEM_QNO_TQ_STONEBOARD_4_03 (holding _01
/// too) to open the world INS_QNO_TQ_STONEBOARD_4 (32 minutes) for the party; one kill of
/// MOB_QT_TQ_TOMBGENERAL4 turns _01 / _03 into _02 (taken by the pay). The accept gives _01 and
/// _03. The handlers of the RTTI namespace QNO_TQ_STONEBOARD_4 are <see cref="TqGeneralNamespace"/>.
/// </summary>
public sealed class QNO_TQ_STONEBOARD_4() : BasicQuest("QNO_TQ_STONEBOARD_4"), IQuestCreateInstance
{
    private const string Item1 = "ITEM_QNO_TQ_STONEBOARD_4_01";
    private const string Item2 = "ITEM_QNO_TQ_STONEBOARD_4_02";
    private const string Item3 = "ITEM_QNO_TQ_STONEBOARD_4_03";
    private const string Full = "SN_TALK_QNO_TQ_STONEBOARD_4_29";
    private static readonly string[] AnswersPage30 = ["SN_TALK_QNO_TQ_STONEBOARD_4_03"];

    /// <summary>s_Stone4Texts: the texts of the tomb quest shape (QuestScript::TombTalk; with page 30).</summary>
    private static readonly TombQuestTexts Texts = new(Item1, Item2, Item3,
        "SN_TALK_QNO_TQ_STONEBOARD_4_11", "SN_TALK_QNO_TQ_STONEBOARD_4_17", "SN_TALK_QNO_TQ_STONEBOARD_4_18",
        "SN_TALK_QNO_TQ_STONEBOARD_4_03", "SN_TALK_QNO_TQ_STONEBOARD_4_04", false, false);

    /// <summary>The handlers of the namespace QNO_TQ_STONEBOARD_4 (g_dwQuestID 0xC82730, g_InstanceWorld 0xC676B8).</summary>
    internal QuestNamespace Ns { get; } = new TqGeneralNamespace("QNO_TQ_STONEBOARD_4",
        ["MOB_QT_TQ_TOMBGENERAL1", "MOB_QT_TQ_TOMBGENERAL2", "MOB_QT_TQ_TOMBGENERAL3", "MOB_QT_TQ_TOMBGENERAL4"], QuestTqRadius.Wide,
        ["SN_TALK_QNO_TQ_STONEBOARD_4_08", "SN_TALK_QNO_TQ_STONEBOARD_4_11", "SN_TALK_QNO_TQ_STONEBOARD_4_14", "SN_TALK_QNO_TQ_STONEBOARD_4_17"],
        "SN_TALK_QNO_TQ_STONEBOARD_4_28", "SN_TALK_QNO_TQ_STONEBOARD_4_26", "SN_TALK_QNO_TQ_STONEBOARD_4_27",
        ["SN_TALK_QNO_TQ_STONEBOARD_4_10", "SN_TALK_QNO_TQ_STONEBOARD_4_13", "SN_TALK_QNO_TQ_STONEBOARD_4_16", "SN_TALK_QNO_TQ_STONEBOARD_4_19"], true,
        ["SN_TALK_QNO_TQ_STONEBOARD_4_09", "SN_TALK_QNO_TQ_STONEBOARD_4_12", "SN_TALK_QNO_TQ_STONEBOARD_4_15"],
        "SN_TALK_QNO_TQ_STONEBOARD_4_18", QuestTqPoint.Return);

    /// <summary>
    /// vf55 (0x8DE6C0): the stores in the binary's order; without the instance world (or one not
    /// of type 1) 0 before the handler and the mission; then the reward and _03 registered.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQB.NoSetupBlocks(this);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_STONEBOARD_3");
        cond.Flags |= 1;
        cond.PartyLevel = 90;
        cond.MinLevel = 80;
        cond.Flags |= 0x10000;
        DivideType = 0;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_SHAMAN";
        By56C = 1;
        if (HelpersTQB.FindInstanceWorld(game, "INS_QNO_TQ_STONEBOARD_4", true) is not { } world)
            return 0;
        HelpersTQB.RegisterInstance(game, this, Ns, world, new OnSetupInstanceHandler(game, Ns));
        Npcs2.Add("NPC_CH_SHAMAN");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_STONEBOARD_4_01",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_TQ_TOMBGENERAL4";
        Missions.Add(kill);
        TalkReward = "SN_TALK_QNO_TQ_STONEBOARD_4_20";
        TalkParty = "SN_TALK_QNO_TQ_STONEBOARD_4_20";
        TalkMenuTitle = "SN_NPC_CH_SHAMAN_QS";
        TalkProgress = "SN_TALK_QNO_TQ_STONEBOARD_4_01";
        TalkAccept = "SN_TALK_QNO_TQ_STONEBOARD_4_02";
        TalkNoReward = "SN_TALK_QNO_TQ_STONEBOARD_4_05";
        TalkCannot = "SN_TALK_QNO_TQ_STONEBOARD_4_06";
        TalkFail = "SN_TALK_QNO_TQ_STONEBOARD_4_07";
        ChatDeliver = "SN_TALK_QNO_TQ_STONEBOARD_4_21";
        ChatComplete = "SN_TALK_QNO_TQ_STONEBOARD_4_22";
        return LoadReward(game, ID, 0) != 0 && RegisterAtItem(game, Item3) != 0 ? 1 : 0;
    }

    /// <summary>vf24 (0x8DEA40, group Q083): QuestScript::TombKill.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TombKill(game, this, pc, nEvent, nKind, other as GameObject, Texts) : 0;

    /// <summary>vf22 (0x8DEC80): QuestScript::TombTalk.</summary>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        other is PlayerCharacter pc ? QuestScriptUtil.TombTalk(game, this, obj, nKind, pc, Texts) : 0;

    /// <summary>vf103 (0x8DF3A0): QuestScript::CreatePartyInstance, 32 minutes, the members' quest data first, a member without an earlier run needs _01 and _03.</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1920000, Full, Item1, true, Item3) ? 1 : 0;

    /// <summary>
    /// vf01 (0x8DF690; the player, the item): _03 used with quest data while in progress, not
    /// teleporting, in the default world (1), holding _01 and _03: within 600 of one of the tomb
    /// places (both tests made; else "_25"), in a shared party (else "_23"), the party leader (else
    /// "_24") opens the instance (slot 103, its result not read). Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Item3, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID) || pc.TeleportState != 0)
            return false;
        if (pc.WorldID != 1)
            return false;
        if (QuestScriptUtil.InquireItem(game, pc, Item1, 2, -1) == 0 || QuestScriptUtil.InquireItem(game, pc, Item3, 2, -1) == 0)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeTomb1 = new((RegionId)0x8007, new Vector3(-3.0f, 11.0f, 674.0f));
        NavPlace placeTomb2 = new((RegionId)0x8007, new Vector3(2.0f, 11.0f, 1090.0f));
        bool bNear1 = QuestServer.IsInRange(placePlayer, placeTomb1, 600);
        bool bNear2 = QuestServer.IsInRange(placePlayer, placeTomb2, 600);
        if (!bNear1 && !bNear2)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_STONEBOARD_4_25");
            return false;
        }
        if (IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_TQ_STONEBOARD_4_23");
            return false;
        }
        bool? bLeader = HelpersTQB.IsPartyLeader(pc);
        if (bLeader != null)
        {
            if (bLeader == false)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_TQ_STONEBOARD_4_24");
                return false;
            }
            CreateInstance(game, pc);
        }
        return false;
    }

    /// <summary>
    /// vf23 (0x8DF9A0, event 5; the player last): without quest data CBasicQuest::OnEvent05; not
    /// ready: an assert (0); kind 0: the quest started, page 30 with the accept text and the answer
    /// "_03", the BYTE of the game day in m_by09 (saved); another kind asserts and goes on. Then
    /// the quest block reset for the mission kinds 1 / 4 / 8 or m_byResetBlock 1: 0; else 1.
    /// </summary>
    /// <remarks>The original returns the condition block's address on the last path (1 here).</remarks>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc || pc.GetQuestData(ID) == null)
            return base.OnEvent05(game, obj, nEvent, nKind, other);
        if (Ready == 0)
        {
            Diagnostics.AssertFail("CQNO_TQ_STONEBOARD_4::OnEvent05: not ready");
            return 0;
        }
        if (nKind != 0)
        {
            Diagnostics.AssertFail("CQNO_TQ_STONEBOARD_4::OnEvent05: kind " + nKind);
        }
        else
        {
            StartQuest(game, pc);
            pc.Menu.Page = 30;
            QuestScriptUtil.ShowMenu(pc, ID, TalkAccept, AnswersPage30, 1, NpcHandlers01[0]);
            if (pc.GetQuestData(ID) is { } entry)
            {
                new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                pc.SaveQuestNow(game, ID);
            }
        }
        if ((GetMissionKinds(pc) & 1) != 0 || (GetMissionKinds(pc) & 4) != 0 || (GetMissionKinds(pc) & 8) != 0 ||
            Condition?.ResetBlock == 1)
        {
            pc.Quests.ResetQuestBlock(game);
            return 0;
        }
        return 1;
    }

    /// <summary>vf29 (0x8DFAE0, event 8; group Q084): QuestScript::TombDropReset (_01, _02, _03).</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TombDropReset(game, this, pc, Item1, Item2, Item3) : 0;
}
