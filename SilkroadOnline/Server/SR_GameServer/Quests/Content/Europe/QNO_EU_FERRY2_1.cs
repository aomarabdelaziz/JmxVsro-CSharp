using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_FERRY2_1 (QNO_EU_FERRY2_1.cpp, C135; object g_QNO_EU_FERRY2_1 0xD43980, dynamic
/// initializer sub_8B6BC0, template Q001): level 11 (party level 21, the party condition) at
/// NPC_EU_FERRY2; one ITEM_QNO_EU_FERRY2_1_01 gathered from MOB_QT_01_CRAB_CLON (kind 1, 50 %); the
/// pay gives _02 or _03 by the answer of the reward window.
/// </summary>
public sealed class QNO_EU_FERRY2_1() : BasicQuest("QNO_EU_FERRY2_1")
{
    /// <summary>The answer of the page after the item gift.</summary>
    private static readonly string[] ExitAnswer = ["SN_TALK_COMMON_EXIT"];

    /// <summary>
    /// vf55 (0x8B6C30): the stores in the binary's order; the gather mission (kind 1): the item from
    /// the crab clone (50 %), one needed, paid at NPC_EU_FERRY2; the reward (slot 95 with 0): 1 when
    /// it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_FERRY2_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 21;
        cond.MinLevel = 11;
        cond.Flags |= 0x10000;
        DivideType = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_FERRY2";
        Npcs2.Add("NPC_EU_FERRY2");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            MonsterCount = 1,
            ItemNeed = 1,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_FERRY2",
            Contents = "SN_CON_QNO_EU_FERRY2_1",
            ItemCodeName = "ITEM_QNO_EU_FERRY2_1_01",
        };
        gather.DropRatios[0] = 50.0f;
        gather.Monsters[0] = "MOB_QT_01_CRAB_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_EU_FERRY2_QS";
        TalkProgress = "SN_TALK_QNO_EU_FERRY2_1_01";
        TalkAccept = "SN_TALK_QNO_EU_FERRY2_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_FERRY2_1_03";
        TalkCannot = "SN_TALK_QNO_EU_FERRY2_1_04";
        TalkFail = "SN_TALK_QNO_EU_FERRY2_1_05";
        TalkReward = "SN_TALK_QNO_EU_FERRY2_1_06";
        ChatComplete = "SN_TALK_QNO_EU_FERRY2_1_09";
        TalkParty = "SN_TALK_QNO_EU_FERRY2_1_11";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8B6E70; the NPC, the event, the answer kind, the player). Handler 0. Kind 0: status 4:
    /// with the party condition the progress page 1 (two answers), else the party text (page 2);
    /// running: with the missions done the pay step 1 (saved), then with a free inventory slot the
    /// reward window (page 3), else the fail text (page 0); missions open the "cannot" text (page
    /// 0); status 2 the reward window (page 3). Kind 1: the spots. Kind 2, status 4: page 1 (page 2)
    /// with the answer 5 prepares the quest data and starts the quest with the accept text, another
    /// answer the no-reward text; page 2 closes and updates the spots. Kind 2 otherwise, by page:
    /// 0 / 2 close the menu and update the spots twice; 3 pays (step 1, slot 65 with 1; the logs as
    /// in the item quests) and gives the item of the reward answer (5: _02, 6: _03; another answer is
    /// not paid) with "_10" and COMMON_EXIT (page 2; else the give log), the menu stays; 4 closes,
    /// updates the spots, sends COMMON_END, then closes and updates again; another page (and a failed
    /// pay) closes and updates.
    /// </summary>
    /// <remarks>The running branch writes the quest data without a test in the original (a NULL write); 0 here without it.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                if (CheckParty(game, pc) != 0)
                {
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
                }
                menu.Page = 2;
                return QuestScriptUtil.ShowMenu(pc, this, TalkParty, 0, 1, handler);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                if (HasReward(game, pc) == 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (HelpersEUR.HasEmptySlot(pc))
                {
                    int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
            }
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 2)
                return byStatus;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            if (menu.Page == 1)
            {
                int nAnswer = unchecked((int)menu.Response - 5);
                menu.Page = 2;
                if (nAnswer != 0)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                int nResult = pc.PrepareQuestData(game, ID);
                if (nResult != 1)
                    return nResult;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            if (menu.Page != 2)
                return unchecked((int)(menu.Page - 2));
            pc.TerminateMenu(game);
            return UpdateSpots(game, pc, obj);
        }
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
            {
                if (entry == null)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                // Only the two reward answers (5: _02, 6: _03) are paid; another answer closes the menu.
                uint dwResponse = menu.Response;
                if (dwResponse != 5 && dwResponse != 6)
                    break;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                    break;
                }
                string item = dwResponse == 5 ? "ITEM_QNO_EU_FERRY2_1_02" : "ITEM_QNO_EU_FERRY2_1_03";
                if (HelpersEUR.AddQuestItem(game, pc, item, 1) == 1)
                {
                    menu.Page = 2;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_FERRY2_1_10", ExitAnswer, 1, handler);
                }
                return game.Quests.Server.Log(0x2000000,
                    $"fail pay quest. because fail give item : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
            }
            case 4:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                pc.SendQuestEventMessage(HelpersEUR.CommonEnd);
                break;
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>sub_8B73B0 (slot 24, folded with CQNO_EU_GENERAL_2): QuestScript::PartyGatherMissions.</summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.PartyGatherMissions(game, this, pc, nEvent, nKind, other as GameObject) : 0;
}
