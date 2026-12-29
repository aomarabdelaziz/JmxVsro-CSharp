using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_5 (QNO_RM_OLDWOMAN_5.cpp, C131; object g_QNO_RM_OLDWOMAN_5 0xD37F90, dynamic
/// initializer sub_8A0060, template Q001): the change quest after QNO_RM_OLDWOMAN_4 (level 79, party
/// level 89) at NPC_RM_SLAVE2: the dig item ITEM_QNO_RM_OLDWOMAN_5_08 (1000 from MOB_RM_ROCKY) used
/// at the seven dig spots in turn (the quest data's Started: the next spot + 1) starts a time bar;
/// when it runs out (event 24) ITEM_QNO_RM_OLDWOMAN_7_03 is found with the spot's chance (25 .. 100
/// %); seven of them complete the change mission (kind 10).
/// </summary>
public sealed class QNO_RM_OLDWOMAN_5() : BasicQuest("QNO_RM_OLDWOMAN_5")
{
    private const string Oldwoman5Dig = "ITEM_QNO_RM_OLDWOMAN_5_08";
    private const string Oldwoman5Found = "ITEM_QNO_RM_OLDWOMAN_7_03";
    private const string Oldwoman5Contents = "SN_CON_QNO_RM_OLDWOMAN_5_08";
    private const string Oldwoman5Npc = "NPC_RM_SLAVE2";

    /// <summary>sOldwoman5Spot: a dig spot of vf01 (the region, the position, the range and the seconds of the time bar).</summary>
    private readonly record struct DigSpot(ushort Region, int X, int Y, int Z, uint Range, byte Seconds);

    /// <summary>s_aOldwoman5Spot: the seven dig spots (a stack table in vf01).</summary>
    private static readonly DigSpot[] Spots =
    [
        new(24180, 1081, 5775, 1631, 270, 5),
        new(24427, 1282, 5590, 285, 280, 10),
        new(23664, 44, 4767, 1898, 300, 15),
        new(23153, 1825, 4689, 1871, 270, 20),
        new(22893, 1322, 4378, 1761, 270, 25),
        new(22132, 1023, 5785, 1845, 270, 30),
        new(22379, 1013, 5910, 85, 280, 40),
    ];

    /// <summary>s_anOldwoman5Chance: vf38's chance per spot (rand() % 101 at most this).</summary>
    private static readonly int[] Chances = [25, 30, 40, 50, 60, 75, 100];

    /// <summary>vf55 (0x8A00D0): the stores in the binary's order: the change mission (kind 10) and the gather mission (kind 1); the reward (slot 95 with 1).</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_5::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_4");
        cond.Flags |= 1;
        cond.PartyLevel = 89;
        cond.MinLevel = 79;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Oldwoman5Npc;
        Npcs2.Add(Oldwoman5Npc);
        RewardChoices = 2;
        QuestMission10 change = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = Oldwoman5Contents,
            Item2CodeName = Oldwoman5Dig,
            Item2Count = 7,
            ItemCodeName = Oldwoman5Found,
            Dw21 = 1,
        };
        Missions.Add(change);
        QuestMission1 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            NpcCodeName = Oldwoman5Npc,
            Contents = "SN_CON_QNO_RM_OLDWOMAN_2",
            MonsterCount = 1,
            Dw10D = 1,
            ItemNeed = 1000,
            Dw245 = 5,
            ItemCodeName = Oldwoman5Dig,
            TakeAll = 0,
        };
        gather.DropRatios[0] = 100.0f;
        gather.B111[0] = 4;
        gather.Monsters[0] = "MOB_RM_ROCKY";
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_RM_SLAVE2_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_5_09";
        TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_5_10";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_5_11";
        TalkCannot = "SN_TALK_QNO_RM_OLDWOMAN_5_12";
        TalkReward = "SN_TALK_QNO_RM_OLDWOMAN_5_13";
        ChatComplete = "SN_TALK_QNO_RM_OLDWOMAN_5_15";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// sub_8A0E60 (UpdateDigState): a quest that is not offered (4) or done (5): after the seventh
    /// spot (Started 0 or above 7) the reward key and pay step 1, saved, slot 69; before it the
    /// contents string resent and saved (without quest data only resent). The status, or the last
    /// call's result.
    /// </summary>
    private int UpdateDigState(Game game, PlayerCharacter pc)
    {
        byte byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 4)
            return byStatus;
        byStatus = pc.GetQuestStatus(ID);
        if (byStatus == 5)
            return byStatus;
        if (pc.GetQuestData(ID) is not { } entry)
            return pc.UpdateQuestContentsString(game, ID, 1, Oldwoman5Contents, 0, 0, 0, 0, 1, false) ? 1 : 0;
        BasicQuestData data = new(entry.Data);
        if (unchecked((byte)(data.Started - 1)) > 6)
        {
            data.RewardKey = 1;
            data.PayStep = 1;
            pc.SaveQuestNow(game, ID);
            return CheckComplete(game, pc, 0, 0, null, 0);
        }
        pc.UpdateQuestContentsString(game, ID, 1, Oldwoman5Contents, 0, 0, 0, 0, 1, false);
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 3 (vf03 0x8A08E0): a running quest (1 / 7 / 8) clears the spot and the time bar, saves
    /// and resumes (slot 58). The third status read when not running, 0 without quest data.
    /// </summary>
    public override int OnAccepted(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.MissionMask = 0;
        data.RemainTime = 0;
        pc.SaveQuestNow(game, ID);
        return ResumeQuest(game, pc);
    }

    /// <summary>
    /// Slot 1 (vf01 0x8A0AA0; the player, the item used): the dig item used at the next spot (the
    /// spot index Started - 1, the player within its range, fewer than 7 found items) with a free
    /// slot starts the spot's time bar (the mission mask the spot, RemainTime the seconds); "_17" at
    /// no spot, "_16" without a free slot. Only at status 7 / 8 with quest data.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Oldwoman5Dig, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.GetQuestData(ID) is not { } entry || (pc.GetQuestStatus(ID) != 7 && pc.GetQuestStatus(ID) != 8))
            return false;
        BasicQuestData data = new(entry.Data);
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        int nSpot = 0;
        for (;; ++nSpot)
        {
            if (nSpot >= Spots.Length)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_5_17");
                return false;
            }
            DigSpot spot = Spots[nSpot];
            NavPlace placeSpot = new(new RegionId(spot.Region), new Vector3(spot.X, spot.Y, spot.Z));
            if (nSpot == data.Started - 1 &&
                QuestServer.IsInRange(placePlayer, placeSpot, spot.Range) &&
                unchecked((uint)QuestScriptUtil.InquireItem(game, pc, Oldwoman5Found, 2, -1)) < 7)
                break;
        }
        if (pc.FindEmptySlotNum(0, out _) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_5_16");
            return false;
        }
        byte bySeconds = Spots[nSpot].Seconds;
        pc.SendQuestStartTimeBar(ID, bySeconds);
        data.MissionMask = (byte)nSpot;
        data.RemainTime = bySeconds;
        return true;
    }

    /// <summary>
    /// Slot 22 (vf22 0x8A03F0; the NPC, event, the answer kind, the player). One NPC (handler 0).
    /// Kind 0: status 4 the intro page 10 ("_01" with "_02"); running with a reward the reward window
    /// (page 3, pay step 1), else "cannot" (page 0); status 2 the reward window. Kind 1: the spots.
    /// Kind 2, status 4: the intro pages 10 -> 20 -> 30 -> 40 -> 1 (the progress page with accept /
    /// deny), page 1 accepts (the answer 5: started, the accept text) and updates the state, page 2
    /// closes. Otherwise page 3 pays (slot 65 with 1); pages 0 / 2 close the menu and update the
    /// spots twice (the binary falls into the common tail); then the menu closed, COMMON_END after a
    /// pay and the spots.
    /// </summary>
    /// <remarks>
    /// The original returns void (eax is the last call's result; 0 otherwise). It writes the pay step
    /// of the running path without a test on the quest data: 0 here without it.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEventRegistration? handler = NpcHandlers01[0];
        if (nKind == 0)
        {
            if (pc.GetQuestStatus(ID) == 4)
            {
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_RM_OLDWOMAN_5_01", ["SN_TALK_QNO_RM_OLDWOMAN_5_02"], 1, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (HasReward(game, pc) != 0)
                {
                    if (pc.GetQuestData(ID) is not { } entry)
                        return 0;
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
            }
            if (pc.GetQuestStatus(ID) != 2)
                return 0;
            menu.Page = 3;
            return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
        }
        if (nKind == 1)
            return UpdateSpots(game, pc, obj);
        if (nKind != 2)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            switch (menu.Page)
            {
                case 1:
                {
                    uint dwResponse = menu.Response;
                    menu.Page = 2;
                    if (dwResponse != 5)
                        return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                    if (pc.PrepareQuestData(game, ID) == 1)
                    {
                        StartQuest(game, pc);
                        QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                    }
                    return UpdateDigState(game, pc);
                }
                case 2:
                    pc.TerminateMenu(game);
                    return UpdateSpots(game, pc, obj);
                case 10:
                    menu.Page = 20;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_RM_OLDWOMAN_5_03", ["SN_TALK_QNO_RM_OLDWOMAN_5_04"], 1, handler);
                case 20:
                    menu.Page = 30;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_RM_OLDWOMAN_5_05", ["SN_TALK_QNO_RM_OLDWOMAN_5_06"], 1, handler);
                case 30:
                    menu.Page = 40;
                    return QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_RM_OLDWOMAN_5_07", ["SN_TALK_QNO_RM_OLDWOMAN_5_08"], 1, handler);
                case 40:
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_OLDWOMAN_5_09", 1, 2, handler);
                default:
                    return 0;
            }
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
            {
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
                    break;
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                break;
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// Slot 23 (vf23 0x8A0F60; event 5, the player in the fourth argument): without quest data only
    /// CBasicQuest's slot (its result); else the game day into By09, saved, CBasicQuest's slot, then
    /// the state (its result).
    /// </summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return base.OnEvent05(game, obj, nEvent, nKind, other);
        new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
        pc.SaveQuestNow(game, ID);
        base.OnEvent05(game, obj, nEvent, nKind, other);
        return UpdateDigState(game, pc);
    }

    /// <summary>Slot 37 (sub_8C8770, folded; QNO_CA_WAREHOUSE_1.cpp): QuestScript::ClearTimeBar. NULL player: 0.</summary>
    public override int OnEvent23(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ClearTimeBar(game, this, pc) : 0;

    /// <summary>
    /// Slot 38 (vf38 0x8A0970; event 24, the time bar tick): the time counted down; at 0 the roll
    /// (rand() % 101 at most the spot's chance) gives ITEM_QNO_RM_OLDWOMAN_7_03 (a result 1 marks the
    /// change mission: slot 69 with 2), the next spot and the state; a miss sends "_18".
    /// </summary>
    /// <remarks>
    /// The original does not test the quest data (0 here without it) nor the spot index of the
    /// chance table (an index beyond the seven spots asserts and returns 0 here). It returns a char:
    /// the time BYTE or the last call's result truncated. The item code name it passes as slot 69's
    /// unread fifth argument is not passed (the C# slot takes an int there).
    /// </remarks>
    public override int OnEvent24(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        byte byTime = data.RemainTime;
        if (byTime == 0)
            return 0;
        data.RemainTime = --byTime;
        if (byTime != 0)
            return byTime;
        if (data.MissionMask >= Chances.Length)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_5::OnEvent24: spot " + data.MissionMask);
            return 0;
        }
        if (game.Quests.Server.Rand() % 101 > Chances[data.MissionMask])
            return pc.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_5_18") ? 1 : 0;
        pc.AddItemExt(game, 0, Oldwoman5Found, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
            CheckComplete(game, pc, 2, 0, null, 0);
        ++data.Started;
        return unchecked((sbyte)UpdateDigState(game, pc));
    }

    /// <summary>Slot 58 (vf58 0x8A0F40): CBasicQuest::ResumeQuest, then the state; the first result.</summary>
    public override int ResumeQuest(Game game, PlayerCharacter pc)
    {
        int nResult = base.ResumeQuest(game, pc);
        UpdateDigState(game, pc);
        return nResult;
    }
}
