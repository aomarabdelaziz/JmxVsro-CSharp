using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_EASTEU_19 (QNO_EU_EASTEU_21.cpp, C131; object g_QNO_EU_EASTEU_19, dynamic initializer
/// sub_8B20C0, template Q001): level 9 (party level 19) at NPC_EU_WITCH: a gather mission of
/// ITEM_QNO_EU_EASTEU_19_02 from MOB_QT_01_LADON (50 %) and an NPC mission (kind 4) of 30
/// ITEM_QNO_EU_EASTEU_19_03. Using _03 near the place (region 25420) starts a time bar giving
/// ITEM_QNO_EU_EASTEU_19_01; using _01 there spawns MOB_QT_01_LADON. Own slot 103
/// (<see cref="TakeQuestItems"/>).
/// </summary>
public sealed class QNO_EU_EASTEU_19() : BasicQuest("QNO_EU_EASTEU_19")
{
    private const string Item1 = "ITEM_QNO_EU_EASTEU_19_01";
    private const string Item2 = "ITEM_QNO_EU_EASTEU_19_02";
    private const string Item3 = "ITEM_QNO_EU_EASTEU_19_03";
    private const string Mob = "MOB_QT_01_LADON";

    /// <summary>The answer of the give-again page (10).</summary>
    private static readonly string[] GiveAgainAnswer = ["SN_TALK_QNO_EU_EASTEU_19_08"];

    /// <summary>The place of vf01 (region 25420, 126 / -41 / 1863; +0A a stack value, 0 here).</summary>
    private static NavPlace East19Place() => new(new RegionId(25420), new Vector3(126.0f, -41.0f, 1863.0f));

    /// <summary>
    /// vf55 (0x8B2130): the stores in the binary's order; the gather mission's item count is not set
    /// (the constructor leaves it). With the reward (slot 95 with 1) ITEM_QNO_EU_EASTEU_19_01 is
    /// registered (its result not read) and 1 returned.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_EASTEU_19::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        cond.Flags |= 1;
        cond.PartyLevel = 19;
        cond.MinLevel = 9;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_EU_WITCH";
        Npcs2.Add("NPC_EU_WITCH");
        RewardChoices = 2;
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_WITCH",
            Contents = "SN_CON_QNO_EU_EASTEU_19",
            MonsterCount = 1,
            ItemCodeName = Item2,
        };
        gather.DropRatios[0] = 50.0f;
        gather.Monsters[0] = Mob;
        Missions.Add(gather);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_EASTEU_19",
            NpcCodeName = "NPC_EU_WITCH",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Item3;
        bring.Dw19[1] = 30;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_EU_WITCH_QS";
        TalkProgress = "SN_TALK_QNO_EU_EASTEU_19_01";
        TalkAccept = "SN_TALK_QNO_EU_EASTEU_19_02";
        TalkNoReward = "SN_TALK_QNO_EU_EASTEU_19_03";
        TalkCannot = "SN_TALK_QNO_EU_EASTEU_19_04";
        TalkFail = "SN_TALK_QNO_EU_EASTEU_19_14";
        TalkReward = "SN_TALK_QNO_EU_EASTEU_19_05";
        ChatComplete = "SN_TALK_QNO_EU_EASTEU_19_06";
        int nResult = LoadReward(game, ID, 1);
        if (nResult == 0)
            return nResult;
        RegisterAtItem(game, Item1);
        return 1;
    }

    /// <summary>Slot 3 (sub_8C8620, QNO_CA_WAREHOUSE_1.cpp by address, folded): QuestScript::ResumeWithoutTimeBar.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>
    /// vf22 (0x8B2420; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page 1; status 2 page 3 with m_pszTalkReward as a menu (the OK answer);
    /// running (1 / 7 / 8) with a reward: pay step 1, saved, the reward window (page 3) or the fail
    /// text (page 0); without one: holding _03 m_pszTalkCannot (page 0), else the same game day
    /// "_10" (page 0) or the give-again page 10 ("_07", the answer "_08"). Kind 1: the spots. Kind 2,
    /// status 4: page 1 accepts with a free slot (30 _03 given, the result not read; no slot: the
    /// fail text with the OK answer), page 2 closes; otherwise page 3 pays and takes the items
    /// (QuestScript::PayAndTakeItems, slot 103), page 10 gives the NPC mission items (kind 2) again
    /// (2: page 0; else the game day, saved, closed and the spots), pages 0 / 2 close and update the
    /// spots; then the close.
    /// </summary>
    /// <remarks>The original writes the pay step and the day through the data read at the start without a test (skipped without data here).</remarks>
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
            if (pc.GetQuestStatus(ID) == 2)
            {
                menu.Page = 3;
                return QuestScriptUtil.ShowMenu(pc, this, TalkReward, 5, 1, handler);
            }
            if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
            {
                byte byStatus = pc.GetQuestStatus(ID);
                if (byStatus != 8)
                    return byStatus;
            }
            if (HasReward(game, pc) != 0)
                return HelpersEAST.RewardOrFail(game, this, pc, handler);
            if (QuestScriptUtil.InquireItem(game, pc, Item3, 2, -1) != 0)
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
            }
            if (entry != null && new BasicQuestData(entry.Data).W0C == HelpersEAST.GameDay(game))
            {
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_EASTEU_19_10", 0, 1, handler);
            }
            menu.Page = 10;
            return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_EASTEU_19_07", GiveAgainAnswer, 1, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            uint dwPage = menu.Page;
            if (dwPage != 1)
            {
                if (dwPage != 2)
                    return unchecked((int)(dwPage - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            if (pc.FindEmptySlotNum(0, out _) == 0)
                return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 5, 1, handler);
            pc.AddItemExt(game, 0, Item3, 30, out _, 0, 0, 0, 0, true);
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
            case 2:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 3:
                bPaid = QuestScriptUtil.PayAndTakeItems(game, this, pc, obj, TakeQuestItems);
                break;
            case 10:
                if (GiveMissionItems(game, pc, handler, 2) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry != null)
                        new BasicQuestData(entry.Data).W0C = HelpersEAST.GameDay(game);
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
        }
        return HelpersEAST.CloseTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>Slot 23 (sub_8AEC40, QNO_EU_EASTEU_12.cpp by address): <see cref="SharedEAST.SaveGameDayEvent05"/>.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        SharedEAST.SaveGameDayEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>vf103 (0x8B29E0; the quest is not read): the items _01, _02 and _03 removed (QuestScript_RemoveItems); true.</summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc)
    {
        QuestTemplates.RemoveItems(game, pc, Item1);
        QuestTemplates.RemoveItems(game, pc, Item2);
        QuestTemplates.RemoveItems(game, pc, Item3);
        return true;
    }

    /// <summary>Slot 37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>vf38 (0x8B2A10, event 24): QuestScript::TimeBarItemRoll without a roll: ITEM_QNO_EU_EASTEU_19_01 always.</summary>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.TimeBarItemRoll(game, this, pc, -1, Item1, null) : 0;

    /// <summary>
    /// vf01 (0x8B2AB0; the player, the item). _03 (not running or no data:
    /// UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM): within 400 of the place, below 20 _01 and with a free
    /// slot the time bar of 10 (the data +4), else "_12" / "cannot use" / "_11". _01 (also not at
    /// status 8): below 20 _02, within 400: MOB_QT_01_LADON spawned in the quest's world (m_570) at
    /// the player's position with a random angle (rand() / 32767 * 2 pi, as a WORD) and distance (20
    /// .. 100); else "cannot use" / "_13". The monster's result is not read.
    /// </summary>
    /// <remarks>
    /// The original copies the position through GetPosInfo into a new'd entry point (a failing
    /// allocation: 0); the player's place is read here. The messages' extra arguments (1, 0) are
    /// not passed (the C# message takes the text only).
    /// </remarks>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        string itemCode = CodeNameOf(item) ?? string.Empty;
        byte byRaise = 1;
        if (QuestServer.CompareText(Item3, itemCode) != 0)
        {
            if (QuestServer.CompareText(Item1, itemCode) != 0)
                return false;
            byRaise = 2;
        }
        if (pc.GetQuestData(ID) is not { } entry || !QuestScriptUtil.IsInProgress(pc, ID))
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        if (byRaise == 1)
        {
            GetObjPlace(game, pc, ref placePlayer);
            if (!QuestServer.IsInRange(placePlayer, East19Place(), 400))
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_19_12");
                return false;
            }
            if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item1, 2, -1)) >= 20)
            {
                pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
                return false;
            }
            if (pc.FindEmptySlotNum(0, out _) == 0)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_19_11");
                return false;
            }
            pc.SendQuestStartTimeBar(ID, 10);
            new BasicQuestData(entry.Data).RemainTime = 10;
            pc.SaveQuestNow(game, ID);
            return true;
        }
        if (pc.GetQuestStatus(ID) == 8 || unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item2, 2, -1)) >= 20)
        {
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_ERR_CANNOT_USE_ITEM");
            return false;
        }
        GetObjPlace(game, pc, ref placePlayer);
        if (!QuestServer.IsInRange(placePlayer, East19Place(), 400))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_EASTEU_19_13");
            return false;
        }
        QuestServer server = game.Quests.Server;
        float fUnit = (float)(server.Rand() / 32767.0);
        float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
        fUnit = (float)(server.Rand() / 32767.0);
        float fRadius = (float)(fUnit * 80.0 + 20.0);
        NavPlace placeSpawn = new(pc.Place.Region, pc.Place.Position);
        if (game.RefData.FindRefObjByCodeName(Mob) is not { } refMob)
            return false;
        uint dwAI = server.GetAIOfCodeName(Mob, 0);
        uint dwAngle = unchecked((ushort)(int)fAngle);
        uint dwWorld = Value570 | (uint)Value570Set << 16;
        server.SpawnMonster(dwWorld, 1, refMob.ID, dwAI, placeSpawn, dwAngle, fRadius, null, 0);
        return true;
    }
}
