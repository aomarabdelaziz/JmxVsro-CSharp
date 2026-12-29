using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Westchina;

/// <summary>
/// CQNO_WC_WAREHOUSE_W_2 (QNO_WC_WAREHOUSE_W_2.h/.cpp; the global g_QNO_WC_WAREHOUSE_W_2 0xD335B8,
/// dynamic initializer sub_8953B0, chunk 60; C134): a repeatable quest (achievement limit 2) after
/// QNO_WC_WAREHOUSE_W_1 (level 18, party level 29) at NPC_WC_WAREHOUSE_W:
/// ITEM_QNO_WC_WAREHOUSE_W_2_01 dropped by MOB_WC_EARTHKING / _CLON (50 %, kind 1), changed by the
/// item use (slot 1) into _02 (70 needed, kind 10) or _03. The pay stores the game day in the quest
/// data.
/// </summary>
public sealed class QNO_WC_WAREHOUSE_W_2() : BasicQuest("QNO_WC_WAREHOUSE_W_2")
{
    private const string Item01 = "ITEM_QNO_WC_WAREHOUSE_W_2_01";
    private const string Item02 = "ITEM_QNO_WC_WAREHOUSE_W_2_02";
    private const string Item03 = "ITEM_QNO_WC_WAREHOUSE_W_2_03";

    /// <summary>
    /// vf55 (0x895420): the quest lists flag, the achievement limit 2, the pre-quest
    /// QNO_WC_WAREHOUSE_W_1, the minimum level stored twice (29, then 18; party level 29), the NPC
    /// NPC_WC_WAREHOUSE_W (list, m_vecNPC2), two reward choices, the change mission (70 x _02 from
    /// _01, index 0) and the gather mission (_01 from MOB_WC_EARTHKING / _CLON at 50 %, 10000
    /// needed, TakeAll 0, index 1), the talk menu title and texts, then the reward (slot 95 with 1):
    /// 1 when it loaded.
    /// </summary>
    /// <remarks>Without the set-up blocks (made by slot 17) the set-up asserts and fails (0).</remarks>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_WC_WAREHOUSE_W_2::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 2;
        PreQuests.Add("QNO_WC_WAREHOUSE_W_1");
        cond.Flags |= 1;
        cond.MinLevel = 29;
        cond.PartyLevel = 29;
        cond.MinLevel = 18;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_WC_WAREHOUSE_W";
        Npcs2.Add("NPC_WC_WAREHOUSE_W");
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_WC_WAREHOUSE_W_2_01",
            Item2CodeName = Item01,
            Item2Count = 70,
            ItemCodeName = Item02,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_WC_WAREHOUSE_W",
            Contents = "SN_CON_QNO_WC_WAREHOUSE_W_2_01",
            MonsterCount = 2,
            ItemNeed = 10000,
            ItemCodeName = Item01,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 50.0f;
        gather.DropRatios[1] = 50.0f;
        gather.Monsters[0] = "MOB_WC_EARTHKING";
        gather.Monsters[1] = "MOB_WC_EARTHKING_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_WC_WAREHOUSE_W_QS";
        TalkProgress = "SN_TALK_QNO_WC_WAREHOUSE_W_2_01";
        TalkAccept = "SN_TALK_QNO_WC_WAREHOUSE_W_2_02";
        TalkNoReward = "SN_TALK_QNO_WC_WAREHOUSE_W_2_03";
        TalkCannot = "SN_TALK_QNO_WC_WAREHOUSE_W_2_04";
        TalkReward = "SN_TALK_QNO_WC_WAREHOUSE_W_2_06";
        ChatComplete = "SN_TALK_QNO_WC_WAREHOUSE_W_2_10";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x895740; from the asm): the talk of NPC_WC_WAREHOUSE_W, handler 0; the achievement
    /// count (a WORD) picks the texts. Kind 0: status 4 page 1: counted "_07" with OK, else "_01"
    /// with ACCEPT / DENY; running: the first talk only marks the data started (menu closed, spots),
    /// then with a reward the reward window "_06" (page 3), else "_04" (page 0); status 2 the reward
    /// window (page 3). Kind 1: the spots (the menu stays). Kind 2, status 4: page 1 (page 2) accepts
    /// with the answer 5 (the quest started; counted "_08", else "_02"), else "_03"; page 2 closes.
    /// Otherwise page 0 closes, page 3 pays (slot 65 with 1); then the menu closed; after a pay with
    /// m_dw48C COMMON_END and the game day into the quest data's m_w06 (saved); the spots.
    /// </summary>
    /// <remarks>
    /// The binary returns void: the last call's result here (0 on the paths that end on a test). The
    /// original reads the quest data without a NULL check: a running quest without it gives 0 at
    /// kind 0, and the game day is not stored without it.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 1;
                if (wCount != 0)
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_WAREHOUSE_W_2_07", Answers, 0, 1, handler);
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_WAREHOUSE_W_2_01", Answers, 1, 2, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (data == null)
                    return 0;
                BasicQuestData quest = new(data.Data);
                if (quest.Started != 1)
                {
                    quest.Started = 1;
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_WAREHOUSE_W_2_04", Answers, 0, 1, handler);
                }
                int nResult = pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_WC_WAREHOUSE_W_2_06", handler);
                menu.Page = 3;
                return nResult;
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, "SN_TALK_QNO_WC_WAREHOUSE_W_2_06", handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return 0;
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_WC_WAREHOUSE_W_2_03", Answers, 0, 1, handler);
            int nResult = pc.PrepareQuestData(game, ID);
            if (nResult != 1)
                return nResult;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, ID,
                wCount != 0 ? "SN_TALK_QNO_WC_WAREHOUSE_W_2_08" : "SN_TALK_QNO_WC_WAREHOUSE_W_2_02", Answers, 0, 1, handler);
        }
        bool bPaid = false;
        if (menu.Page == 0)
        {
            pc.TerminateMenu(game);
            UpdateSpots(game, pc, obj);
        }
        else if (menu.Page == 3)
        {
            if (pc.GetQuestData(ID) is { } payData)
            {
                new BasicQuestData(payData.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
            }
            else
            {
                game.Quests.Server.Log(0x2000000,
                    $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
        {
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            if (data != null)
                new BasicQuestData(data.Data).W06 = unchecked((ushort)game.Quests.Server.GetGameDay());
            pc.SaveQuestNow(game, ID);
        }
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf01 (0x895BC0; the player, the item): only the use of ITEM_QNO_WC_WAREHOUSE_W_2_01
    /// (CompareText), with quest data and status 7 / 8. Below 70 x _02 (InquireSameItem 2, -1): by
    /// rand() % 2 one _02 (given with status 7: slot 69, true) or one _03 (given with status 7:
    /// true); else false. (Another rand value would assert: unreachable.)
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item) =>
        CheckRaiseChange(game, this, pc, item, 70);

    /// <summary>
    /// The body of vf01 of CQNO_WC_WAREHOUSE_W_2 (0x895BC0) and CQNO_WC_WAREHOUSE_W_3 (0x8970F0,
    /// diffed: the limit 130): the item use that changes _01 into _02 or _03 below
    /// <paramref name="nLimit"/> _02.
    /// </summary>
    internal static bool CheckRaiseChange(Game game, BasicQuest quest, PlayerCharacter pc, InventoryItem item, uint nLimit)
    {
        uint dwID = quest.ID;
        if (QuestServer.CompareText(Item01, BasicQuest.CodeNameOf(item) ?? string.Empty) != 0 ||
            pc.GetQuestData(dwID) == null ||
            (pc.GetQuestStatus(dwID) != 7 && pc.GetQuestStatus(dwID) != 8))
            return false;
        int nRand = game.Quests.Server.Rand() % 2;
        if (nRand == 0)
        {
            if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item02, 2, -1)) >= nLimit)
                return false;
            pc.AddItemExt(game, 0, Item02, 1, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1 || pc.GetQuestStatus(dwID) != 7)
                return false;
            quest.CheckComplete(game, pc, 0, 0, null, 0);
            return true;
        }
        if (nRand != 1)
        {
            Diagnostics.AssertFail("CQNO_WC_WAREHOUSE_W::CheckRaise: rand");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item02, 2, -1)) >= nLimit)
            return false;
        pc.AddItemExt(game, 0, Item03, 1, out ushort wResult3, 0, 0, 0, 0, true);
        return wResult3 == 1 && pc.GetQuestStatus(dwID) == 7;
    }
}
