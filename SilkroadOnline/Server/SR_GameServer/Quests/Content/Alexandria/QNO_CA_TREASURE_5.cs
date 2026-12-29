using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Europe;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_TREASURE_5 (QNO_CA_TREASURE_5.cpp, C136 porter, chunk 135; dynamic initializer
/// sub_8C6ED0, template Q001): after QNO_CA_TREASURE_4, level 23 (party level 34) at
/// NPC_CA_SMITH. Five treasure maps ITEM_QNO_CA_TREASURE_5_01 are given on accept; one used near
/// the treasure spot spawns MOB_QT_01_ONG, whose item _02 (100 %) is gathered (mission kind 1),
/// then a kind 4 mission (m_by08 1) of the maps.
/// </summary>
public sealed class QNO_CA_TREASURE_5() : BasicQuest("QNO_CA_TREASURE_5")
{
    private const string Map = "ITEM_QNO_CA_TREASURE_5_01";
    private const string Mob = "MOB_QT_01_ONG";

    private static readonly string[] Answer10 = ["SN_TALK_QNO_CA_TREASURE_5_10"];
    private static readonly string[] Answer06 = ["SN_TALK_QNO_CA_TREASURE_5_06"];
    private static readonly string[] Answer12 = ["SN_TALK_QNO_CA_TREASURE_5_12"];
    private static readonly string[] Answer15 = ["SN_TALK_QNO_CA_TREASURE_5_15"];

    /// <summary>
    /// vf55 (0x8C6F40): the stores in the binary's order: the gather mission (kind 1) of the ghost's
    /// item _02 (100 %), then a kind 4 mission (m_by08 1) of the five _01; the reward: 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_TREASURE_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_TREASURE_4");
        cond.Flags |= 1;
        cond.PartyLevel = 34;
        cond.MinLevel = 23;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_SMITH";
        Npcs2.Add("NPC_CA_SMITH");
        RewardChoices = 1;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_CA_SMITH",
            Contents = "SN_CON_QNO_CA_TREASURE_5",
            MonsterCount = 1,
            ItemNeed = 1,
            ItemCodeName = "ITEM_QNO_CA_TREASURE_5_02",
        };
        gather.DropRatios[0] = 100.0f;
        gather.Monsters[0] = Mob;
        Missions.Add(gather);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_CA_TREASURE_5",
            NpcCodeName = "NPC_CA_SMITH",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Map;
        bring.Dw19[1] = 5;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_CA_SMITH_QS";
        TalkProgress = "SN_TALK_QNO_CA_TREASURE_5_01";
        TalkAccept = "SN_TALK_QNO_CA_TREASURE_5_02";
        TalkNoReward = "SN_TALK_QNO_CA_TREASURE_5_03";
        TalkCannot = "SN_TALK_QNO_CA_TREASURE_5_04";
        TalkFail = "SN_TALK_QNO_CA_TREASURE_5_05";
        TalkReward = "SN_TALK_QNO_CA_TREASURE_5_16";
        ChatComplete = "SN_TALK_QNO_CA_TREASURE_5_14";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf22 (0x8C7260; the NPC, event, the answer kind, the player; from the asm). Handler 0 for
    /// every page. Kind 0: status 4 the progress page 1 (accept / deny); running (1 / 7 / 8):
    /// missions done: the story page 30 ("_09" / "_10"), else with an _01 held the cannot text (page
    /// 0), without one the give-again page 20 ("_05" / "_06"); status 2 the reward window (page 3).
    /// Kind 1: the spots. Kind 2, status 4: page 1 (page 2 then) answer 5: with a free slot five _01
    /// are given (a failed AddItem asserts), the quest is prepared and started with the accept text
    /// (no free slot: the fail text; another answer: the no-reward text); page 2 closes. Kind 2
    /// otherwise, by page: 0 / 2 close and update the spots (then again: twice); 3 pays (step 1,
    /// slot 65 with 1): every _01 removed, the menu closed (again with the end chat when m_dw48C);
    /// 10 gives the mission items (kind 8; 2: page 0, else as page 2); 20 gives five _01 again
    /// ("_07", page 10; no free slot: "_08", page 2; a failed AddItem asserts and ends the slot); 30
    /// / 40 the story pages "_11" / "_13" (pages 40 / 50); 50 the pay step 1 (saved) and the reward
    /// window (page 3) or the fail text (page 0). Every kind 2 page then updates the spots.
    /// </summary>
    /// <remarks>
    /// The original does not test the quest data read at the start (page 50 writes through NULL);
    /// page 50 without quest data returns 0 here. A failed AddItem returns BSAssertFail's 0. Not
    /// ready: eax is not set (0 here).
    /// </remarks>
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
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
            }
            if (pc.GetQuestStatus(ID) == 1 || pc.GetQuestStatus(ID) == 7 || pc.GetQuestStatus(ID) == 8)
            {
                if (HasReward(game, pc) != 0)
                {
                    menu.Page = 30;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_09", Answer10, 1, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Map, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                menu.Page = 20;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_05", Answer06, 1, handler);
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
            if (menu.Page == 2)
            {
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            if (menu.Page != 1)
                return unchecked((int)(menu.Page - 2));
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            if (pc.FindEmptySlotNum(0, out _) == 0)
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
            pc.AddItemExt(game, 0, Map, 5, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
            {
                Diagnostics.AssertFail("CQNO_CA_TREASURE_5::OnEvent01: AddItem " + Map);
                return 0;
            }
            int nResult = pc.PrepareQuestData(game, ID);
            if (nResult != 1)
                return nResult;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
        }
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{(int)ID}] - >{pc.Name}");
                    break;
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{(int)ID}] -> {pc.Name}");
                    break;
                }
                QuestTemplates.RemoveItems(game, pc, Map);
                pc.TerminateMenu(game);
                if (Dw48C != 0)
                {
                    pc.TerminateMenu(game);
                    pc.SendQuestEventMessage("SN_TALK_COMMON_END");
                }
                break;
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                if (pc.FindEmptySlotNum(0, out _) == 0)
                {
                    menu.Page = 2;
                    QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_08", Answers, 1, handler);
                    break;
                }
                pc.AddItemExt(game, 0, Map, 5, out ushort wAdded, 0, 0, 0, 0, true);
                if (wAdded != 1)
                {
                    Diagnostics.AssertFail("CQNO_CA_TREASURE_5::OnEvent01: AddItem " + Map);
                    return 0;
                }
                menu.Page = 10;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_07", Answers, 1, handler);
                break;
            case 30:
                menu.Page = 40;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_11", Answer12, 1, handler);
                break;
            case 40:
                menu.Page = 50;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_TREASURE_5_13", Answer15, 1, handler);
                break;
            case 50:
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) == 0)
                {
                    menu.Page = 0;
                    QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                }
                else
                {
                    pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                }
                break;
        }
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf01 (0x8C7910; player, item; from the asm, x87). The item _01 used by a player with quest
    /// data (else 0) while the quest runs (7 / 1; else "cannot use"): the player's place (slot 86),
    /// a random angle (rand() / 32767 * 2 pi, as a WORD) and distance (20 .. 100), then within 400
    /// of the treasure spot (region 26219, 1525 / 152 / 1495; else "_17") MOB_QT_01_ONG is spawned
    /// at the spot in the quest's world m_570 ({1, 1}) and gets an OnTimer (kind 1, event 20, once
    /// after 300000 ms; QNO_CA_TREASURE_5::OnTimer is <see cref="QuestMonsterTimeOutHandler"/>, the
    /// folded body sub_8BBBE0). A missing reference row: 0 (no assert); else 1.
    /// </summary>
    /// <remarks>The original returns the int 0 / 1; false / true here.</remarks>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        QuestServer server = game.Quests.Server;
        if (QuestServer.CompareText(Map, CodeNameOf(item) ?? string.Empty) != 0 || pc.GetQuestData(ID) == null)
            return false;
        if (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 1)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        float fUnit = (float)(server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
        fUnit = (float)(server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 80.0 + 20.0);
        NavPlace placeSpot = new(new RegionId(26219), new Vector3(1525.0f, 152.0f, 1495.0f));
        if (!QuestServer.IsInRange(placePlayer, placeSpot, 400))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_TREASURE_5_17");
            return false;
        }
        if (game.RefData.FindRefObjByCodeName(Mob) is not { } refMob)
            return false;
        uint dwAI = server.GetAIOfCodeName(Mob, 0);
        GameObject? mob = server.SpawnMonster(GameWorldManager.MakeKey(Value570, Value570Set), 1, refMob.ID, dwAI, placeSpot,
                                              unchecked((ushort)(int)fAngle), fRadius, null, 0);
        if (mob == null)
            return true;
        QuestMonsterTimeOutHandler timer = new();
        timer.SetTimer(300000, 0);
        mob.EventHandlers.AddHandler(1, 20, timer, null);
        return true;
    }
}
