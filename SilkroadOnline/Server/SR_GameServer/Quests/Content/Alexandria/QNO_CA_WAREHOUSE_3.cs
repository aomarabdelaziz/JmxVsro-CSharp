using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_WAREHOUSE_3 (QNO_CA_WAREHOUSE_3.cpp, C127; object g_QNO_CA_WAREHOUSE_3 0xD4A168, dynamic
/// initializer sub_8C9E50, template Q001): level 25 (party level 35) at NPC_CA_WAREHOUSE; 20 items
/// ITEM_QNO_CA_WAREHOUSE_3_01 from MOB_CA_HUNARCHER_CLON (kind 1, drop ratio 30, own drop slot
/// 104) changed into 20 ITEM_QNO_CA_WAREHOUSE_3_02 (kind 10): the item use (slot 1) near the place
/// (region 26219, 1525 / 152 / 1495) starts a 10-second bar (data +4, slot 38), then a 50 % chance
/// of one _02. Own slots 103 / 104.
/// </summary>
public sealed class QNO_CA_WAREHOUSE_3() : BasicQuest("QNO_CA_WAREHOUSE_3")
{
    private const string Drop = "ITEM_QNO_CA_WAREHOUSE_3_01";
    private const string Item = "ITEM_QNO_CA_WAREHOUSE_3_02";
    private const string Warehouse3Contents = "SN_CON_QNO_CA_WAREHOUSE_3";

    /// <summary>vf55 (0x8C9EC0): the stores in the binary's order, then the reward (slot 95 with 1): 1 when it loaded.</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_WAREHOUSE_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 3;
        cond.Flags |= 1;
        cond.PartyLevel = 35;
        cond.MinLevel = 25;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_WAREHOUSE";
        Npcs2.Add("NPC_CA_WAREHOUSE");
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = Warehouse3Contents,
            Item2CodeName = Drop,
            Item2Count = 20,
            ItemCodeName = Item,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = "NPC_CA_WAREHOUSE",
            Contents = Warehouse3Contents,
            MonsterCount = 1,
            ItemNeed = 20,
            ItemCodeName = Drop,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 30.0f;
        gather.Monsters[0] = "MOB_CA_HUNARCHER_CLON";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_CA_WAREHOUSE_QS";
        TalkProgress = "SN_TALK_QNO_CA_WAREHOUSE_3_01";
        TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_3_03";
        TalkNoReward = "SN_TALK_QNO_CA_WAREHOUSE_3_05";
        TalkCannot = "SN_TALK_QNO_CA_WAREHOUSE_3_06";
        TalkReward = "SN_TALK_QNO_CA_WAREHOUSE_3_07";
        ChatComplete = "SN_TALK_QNO_CA_WAREHOUSE_3_09";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>Slot 3 (sub_8C8620, QNO_CA_WAREHOUSE_1.cpp by address; folded): QuestScript::ResumeWithoutTimeBar.</summary>
    public override int OnAccepted(Game game, PlayerCharacter pc) => QuestScriptUtil.ResumeWithoutTimeBar(game, this, pc);

    /// <summary>Slot 37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp; C131): QuestScript::ClearTimeBar.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>vf103 (0x8CA640; group Q037; the quest is not read): every stack of _01 deleted (QuestScript::DeleteStacksByCount).</summary>
    public bool TakeQuestItems(Game game, PlayerCharacter pc) => QuestScriptUtil.DeleteStacksByCount(game, pc, Drop);

    /// <summary>
    /// vf22 (0x8CA170; the NPC, event, the answer kind, the player). One NPC (handler 0). The first
    /// talk of a player who can take the quest switches the accept text of the quest object
    /// (<see cref="BasicQuest.TalkAccept"/>, shared by every player) by the achievement count: "_04"
    /// after an earlier run (shown with "_02"), else "_03" (as CQNO_EU_EASTEU_1). Running: with a
    /// reward and 20 _02 the pay step 1 (saved) and the reward window (page 3) or the fail text
    /// (page 0), else the cannot text; status 2 the reward window. Kind 2 as CQNO_CA_WAREHOUSE_1's.
    /// </summary>
    /// <remarks>The original does not test the quest data before the pay step (a NULL write); 0 here.</remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? entry = pc.GetQuestData(ID);
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind == 2)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                uint dwPage = menu.Page;
                if (dwPage == 2)
                {
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                }
                if (dwPage != 1)
                    return unchecked((int)(dwPage - 2));
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                return QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            }
            bool bPaid = false;
            uint dwPage2 = menu.Page;
            if (dwPage2 == 0 || dwPage2 == 2)
            {
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
            }
            else if (dwPage2 == 3)
            {
                bPaid = QuestScriptUtil.PayAndTakeItems(game, this, pc, obj, TakeQuestItems);
            }
            pc.TerminateMenu(game);
            if (bPaid && Dw48C != 0)
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 0)
            return nKind - 2;
        if (pc.GetQuestStatus(ID) == 4)
        {
            ushort wDone = pc.GetQuestAchievementCount(ID);
            menu.Page = 1;
            if (wDone != 0)
            {
                TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_3_04";
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_WAREHOUSE_3_02", 1, 2, handler);
            }
            TalkAccept = "SN_TALK_QNO_CA_WAREHOUSE_3_03";
            return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
        }
        if (QuestScriptUtil.IsInProgress(pc, ID))
        {
            int nCount = QuestScriptUtil.InquireItem(game, pc, Item, 2, -1);
            string? text;
            if (HasReward(game, pc) != 0 && nCount >= 20)
            {
                if (entry == null)
                    return 0;
                new BasicQuestData(entry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (CanPayQuest(game, pc) != 0)
                {
                    int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                menu.Page = 0;
                text = TalkFail;
            }
            else
            {
                menu.Page = 0;
                text = TalkCannot;
            }
            return QuestScriptUtil.ShowMenu(pc, this, text, 0, 1, handler);
        }
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus != 2)
            return byStatus;
        menu.Page = 3;
        return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
    }

    /// <summary>
    /// vf38 (0x8CA6E0, event 24; the CQNO_EU_EASTEU_1 shape, group Q073, with the chance the other
    /// way round): the data +4 counted down (saved); at 0 rand() % 101 &gt;= 50 gives one _02 (then
    /// slot 69 without the code name), else "_08".
    /// </summary>
    /// <remarks>The original returns the quest data's address with AL cleared when no time is left (0 here).</remarks>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        byte byLeft = data.RemainTime;
        if (byLeft == 0)
            return 0;
        data.RemainTime = (byte)(byLeft - 1);
        int nResult = pc.SaveQuestNow(game, ID) ? 1 : 0;
        if (new BasicQuestData(entry.Data).RemainTime != 0)
            return nResult;
        if (game.Quests.Server.Rand() % 101 >= 50)
        {
            nResult = pc.AddItemExt(game, 0, Item, 1, out ushort wResult, 0, 0, 0, 0, true) ? 1 : 0;
            if (wResult == 1)
                nResult = CheckComplete(game, pc, 0, 0, null, 0);
        }
        else
        {
            nResult = pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_3_08") ? 1 : 0;
        }
        return nResult;
    }

    /// <summary>
    /// vf01 (0x8CA7B0; the player, the item): the use of ITEM_QNO_CA_WAREHOUSE_3_01 by a running
    /// player with quest data (else false without a message): within 500 of the place (region
    /// 26219, 1525 / 152 / 1495; else "_10"), below 20 made items, with a free slot (else "_11"):
    /// the time bar of 10 (data +4, saved). True when it started.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Drop, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry || !QuestScriptUtil.IsInProgress(pc, ID))
            return false;
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        NavPlace placeTarget = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        placeTarget.Position = new System.Numerics.Vector3(1525.0f, 152.0f, 1495.0f);
        placeTarget.Region = new RegionId(26219);
        if (!QuestServer.IsInRange(placePlayer, placeTarget, 500))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_3_10");
            return false;
        }
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Item, 2, -1)) >= 20)
            return false;
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_WAREHOUSE_3_11");
            return false;
        }
        pc.SendQuestStartTimeBar(ID, 10);
        new BasicQuestData(entry.Data).RemainTime = 10;
        pc.SaveQuestNow(game, ID);
        return true;
    }

    /// <summary>
    /// vf104 (0x8CA990; this is not read, retn 14h): the drop of the kind-1 mission (the mission,
    /// the monster, the event, the kind, the player): a running quest, the drop ratio of the monster
    /// index (CheckPercent), below 20 items (asked with the fourth argument 0), the mission's
    /// PayKind 1: ForceDropItem (the item, +245, the player's game ID); 1. Else 0.
    /// </summary>
    /// <remarks>No code of the C++ calls this slot (it has no caller in the port either).</remarks>
    public int DropMissionItem(Game game, QuestMission mission, GameObject? obj, int nEvent, int nKind, PlayerCharacter pc)
    {
        if (mission is not QuestMission1 p || obj is not CharacterObject monster)
            return 0;
        if (!QuestScriptUtil.IsInProgress(pc, p.QuestID))
            return 0;
        if (pc.GetQuestData(p.QuestID) is not { } entry)
            return 0;
        byte byIndex = new BasicQuestData(entry.Data).By05;
        if (p.Server is not { } server || !server.CheckPercent(p.DropRatios[byIndex]))
            return 0;
        if (unchecked((uint)QuestScriptUtil.InquireItem(game, pc, p.ItemCodeName, 2, 0)) >= 20)
            return 0;
        if (p.PayKind != 1)
            return 0;
        uint dwGameID = pc.GameID;
        monster.ForceDropItem(game, p.ItemCodeName ?? string.Empty, unchecked((int)p.Dw245), dwGameID, 0, false, false, 0, null);
        return 1;
    }
}
