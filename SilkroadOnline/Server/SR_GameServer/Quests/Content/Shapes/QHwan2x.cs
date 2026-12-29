using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.China;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Shapes;

/// <summary>
/// sQHwan2xText (QHwan2x.h; the macro QHWAN2X_TEXT): the texts of a HWAN_2_3 / 2_4 quest: the
/// pre-quest, the NPC, the title "SN_&lt;NPC&gt;_QS", the contents "SN_CON_&lt;quest&gt;" and the talks
/// "SN_TALK_&lt;quest&gt;_01 .. 10".
/// </summary>
/// <param name="QuestName">Quest: the code name the texts are built from.</param>
/// <param name="PreQuest">pszPreQuest.</param>
/// <param name="Npc">pszNPC.</param>
public sealed record QHwan2xText(string QuestName, string PreQuest, string Npc)
{
    /// <summary>pszTitle.</summary>
    public string Title { get; } = "SN_" + Npc + "_QS";
    /// <summary>pszContents.</summary>
    public string Contents { get; } = "SN_CON_" + QuestName;
    /// <summary>apszTalk[n] (1 .. 10; [0] is NULL).</summary>
    public string?[] Talk { get; } = QHwan131Text.MakeTalk(QuestName, 10);
}

/// <summary>
/// CQHwan23&lt;TQuest&gt; (QHwan2x.h / QHwan2x.inl, C136; CH vf55 0x902C60, vf01 0x902F80, vf27
/// 0x9032A0; EU vf55 0x908990, vf01 0x908CB0, vf27 0x908FD0): the shape of QNO_CH_HWAN_2_3 /
/// QNO_EU_HWAN_2_3. After QNO_&lt;CH|EU&gt;_HWAN_2_2, level 100, at the quest's NPC: 100
/// ITEM_QNO_CH_WHAN_2_3_01 from the goats; the item used on a selected MOB_CH_YEOHA(_CLON) in range
/// gives ITEM_QNO_CH_WHAN_2_3_02 (the change mission _01 -> _02).
/// </summary>
public abstract class QHwan23 : BasicQuest
{
    /// <summary>s_pszHwan23Item1.</summary>
    public const string Item1 = "ITEM_QNO_CH_WHAN_2_3_01";
    /// <summary>s_pszHwan23Item2.</summary>
    public const string Item2 = "ITEM_QNO_CH_WHAN_2_3_02";

    /// <summary>The two monsters of vf01, in the binary's order.</summary>
    private static readonly string[] Mobs = ["MOB_CH_YEOHA_CLON", "MOB_CH_YEOHA"];

    /// <summary>The quest with its code name and texts (TQuest::s_Text).</summary>
    protected QHwan23(string codeName, QHwan2xText text) : base(codeName) => Text = text;

    /// <summary>TQuest::s_Text.</summary>
    public QHwan2xText Text { get; }

    /// <summary>
    /// vf55. The stores in the binary's order: the change mission (kind 10, _01 -> _02, one each) and
    /// the gather mission (kind 1, 100 _01 from the goats, 100 % each, not all taken). The fail text is
    /// QNO_TQ_BAEKRYEONG_4's (as the binary, also in the EU quest).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        QHwan2xText t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQHwan23::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 100;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = t.Npc;
        Npcs2.Add(t.Npc);
        RewardChoices = 2;
        Missions.Add(new QuestMission10
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = t.Contents,
            Item2CodeName = Item1,
            Item2Count = 1,
            ItemCodeName = Item2,
            Dw21 = 1,
        });
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = t.Npc,
            Contents = t.Contents,
            MonsterCount = 2,
            ItemNeed = 100,
            ItemCodeName = Item1,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 100.0f;
        gather.DropRatios[1] = 100.0f;
        gather.Monsters[0] = "MOB_RM_GOAT_CLON";
        gather.Monsters[1] = "MOB_RM_GOAT";
        Missions.Add(gather);
        TalkMenuTitle = t.Title;
        TalkProgress = t.Talk[1];
        TalkAccept = t.Talk[2];
        TalkNoReward = t.Talk[3];
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_4_09";
        TalkCannot = t.Talk[4];
        TalkReward = t.Talk[5];
        ChatDeliver = t.Talk[6];
        ChatComplete = t.Talk[8];
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf01 (the player, the item). Only the item _01, with quest data and without _02. No selected
    /// target: UIIT_SKILL_USE_FAIL_NONESELECTETARGET. The player's and the target's places (slot 86)
    /// must be within 300 and the status 7 or 1. The target (read again) must be one of
    /// MOB_CH_YEOHA_CLON / MOB_CH_YEOHA (each reference object looked up first: a missing one
    /// asserts, false); another target gets "_09": false. Without _01 left: true. Else one _02 given:
    /// saved, slot 69, true; a failed AddItem_EXT is logged: false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Item1, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null ||
            QuestScriptUtil.InquireItem(game, pc, Item2, 2, -1) != 0)
            return false;
        if (pc.Relations.FirstTarget is not { } target)
        {
            pc.SendQuestEventMessage("UIIT_SKILL_USE_FAIL_NONESELECTETARGET");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        NavPlace placeTarget = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        GetObjPlace(game, target, ref placeTarget);
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 300) ||
            (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1))
            return false;
        if (pc.Relations.FirstTarget is not { } mob)
            return false;
        for (int i = 0; ;)
        {
            string mobName = Mobs[i];
            if (game.RefData.FindRefObjByCodeName(mobName) == null)
            {
                Diagnostics.AssertFail("CQHwan23::CheckRaise: no " + mobName);
                return false;
            }
            if (QuestServer.CompareText(mobName, CodeNameOf(mob) ?? string.Empty) == 0)
                break;
            if (++i >= 2)
            {
                pc.SendQuestEventMessage(Text.Talk[9]);
                return false;
            }
        }
        if (QuestScriptUtil.InquireItem(game, pc, Item1, 2, -1) == 0)
            return true;
        pc.AddItemExt(game, 0, Item2, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
        {
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 0, null, 0);
            return true;
        }
        HelpersHWAN.LogAddItemFailed(game, pc);
        return false;
    }

    /// <summary>
    /// vf27 (event 9: the player, the event, the kind, the deleted item last). With both objects and
    /// quest data, the item _01 sends "_07" and runs CBasicQuest::OnEvent09. A mismatch returns
    /// CompareText's result directly (0x9032F1, 0x909021).
    /// </summary>
    public override int OnEvent09(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || other == null || pc.GetQuestData(ID) == null)
            return 0;
        int nCompare = QuestServer.CompareText(Item1, CodeNameOf(other) ?? string.Empty);
        if (nCompare != 0)
            return nCompare;
        pc.SendQuestEventMessage(Text.Talk[7]);
        return base.OnEvent09(game, obj, nEvent, nKind, other);
    }
}

/// <summary>
/// CQHwan24&lt;TQuest&gt; (QHwan2x.h / QHwan2x.inl, C136; CH vf55 0x903410, vf01 0x903730, vf38
/// 0x9038D0; EU vf55 0x909140, vf01 0x909460, vf38 0x909600; slot 37 sub_8C8770, folded): the shape
/// of QNO_CH_HWAN_2_4 / QNO_EU_HWAN_2_4. After QNO_&lt;CH|EU&gt;_HWAN_2_3, level 100, at the quest's
/// NPC (event 24 timer): 100 ITEM_QNO_CH_WHAN_2_4_01 from MOB_KK_ISHADE(_CLON); the item used near the
/// spot starts a ten-second time bar whose end gives ITEM_QNO_CH_WHAN_2_4_02 with 10 % (the change
/// mission _01 -> _02).
/// </summary>
public abstract class QHwan24 : BasicQuest
{
    /// <summary>s_pszHwan24Item1.</summary>
    public const string Item1 = "ITEM_QNO_CH_WHAN_2_4_01";
    /// <summary>s_pszHwan24Item2.</summary>
    public const string Item2 = "ITEM_QNO_CH_WHAN_2_4_02";

    /// <summary>The quest with its code name and texts (TQuest::s_Text).</summary>
    protected QHwan24(string codeName, QHwan2xText text) : base(codeName) => Text = text;

    /// <summary>TQuest::s_Text.</summary>
    public QHwan2xText Text { get; }

    /// <summary>
    /// vf55. The stores in the binary's order: the timer kind 2 (event 24), the change mission (kind
    /// 10, _01 -> _02, one each) and the gather mission (kind 1, 100 _01 from MOB_KK_ISHADE / _CLON,
    /// 100 % each; m_dw245 stored 1 again).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        QHwan2xText t = Text;
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQHwan24::SetupConfig: no set-up blocks " + CodeName);
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add(t.PreQuest);
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 100;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = t.Npc;
        Npcs2.Add(t.Npc);
        RewardChoices = 2;
        Missions.Add(new QuestMission10
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Contents = t.Contents,
            Item2CodeName = Item1,
            Item2Count = 1,
            ItemCodeName = Item2,
        });
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = t.Npc,
            Contents = t.Contents,
            MonsterCount = 2,
            ItemNeed = 100,
            Dw245 = 1,
            ItemCodeName = Item1,
        };
        gather.DropRatios[0] = 100.0f;
        gather.DropRatios[1] = 100.0f;
        gather.Monsters[0] = "MOB_KK_ISHADE";
        gather.Monsters[1] = "MOB_KK_ISHADE_CLON";
        Missions.Add(gather);
        TalkMenuTitle = t.Title;
        TalkProgress = t.Talk[1];
        TalkAccept = t.Talk[2];
        TalkNoReward = t.Talk[3];
        TalkCannot = t.Talk[4];
        TalkReward = t.Talk[5];
        ChatDeliver = t.Talk[6];
        ChatComplete = t.Talk[8];
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf01 (the player, the item). Only the item _01, with quest data, while the status is 7 or 8:
    /// within 300 of the spot (region 25954, 1672 / 180 / 232) without an _02 held: the ten-second
    /// time bar (slot 117 with 10), m_byRemainTime 10 (not saved): true. Else "_09": false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Item1, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry)
            return false;
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8)
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeSpot = new(new RegionId(25954), new Vector3(1672.0f, 180.0f, 232.0f));
        if (QuestServer.IsInRange(placePlayer, placeSpot, 300) &&
            QuestScriptUtil.InquireItem(game, pc, Item2, 2, -1) == 0)
        {
            pc.SendQuestStartTimeBar(ID, 10);
            new BasicQuestData(entry.Data).RemainTime = 10;
            return true;
        }
        pc.SendQuestEventMessage(Text.Talk[9]);
        return false;
    }

    /// <summary>37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp by address): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>
    /// vf38 (event 24, the player first; the quest data is not tested). A running time bar
    /// (m_byRemainTime) counts down; when it reaches 0 the roll rand() % 101 up to 10 gives one _02 (a
    /// WORD result 1: slot 69 with 2), "_08", the reward key and the pay step 1, saved, slot 69; a
    /// higher roll "_10".
    /// </summary>
    /// <remarks>
    /// The original returns the quest data pointer with the low byte replaced (0 or the seconds left)
    /// while counting; here 0 / the seconds left. Without quest data (a NULL read there): 0. Slot 69's
    /// fifth argument (the item's address, not read) is 0.
    /// </remarks>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        byte byLeft = new BasicQuestData(entry.Data).RemainTime;
        if (byLeft == 0)
            return 0;
        new BasicQuestData(entry.Data).RemainTime = --byLeft;
        if (byLeft != 0)
            return byLeft;
        if (game.Quests.Server.Rand() % 101 > 10)
            return pc.SendQuestEventMessage(Text.Talk[10]) ? 1 : 0;
        pc.AddItemExt(game, 0, Item2, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
            CheckComplete(game, pc, 2, 0, null, 0);
        pc.SendQuestEventMessage(Text.Talk[8]);
        BasicQuestData data = new(entry.Data);
        data.RewardKey = 1;
        data.PayStep = 1;
        pc.SaveQuestNow(game, ID);
        return CheckComplete(game, pc, 0, 0, null, 0);
    }
}
