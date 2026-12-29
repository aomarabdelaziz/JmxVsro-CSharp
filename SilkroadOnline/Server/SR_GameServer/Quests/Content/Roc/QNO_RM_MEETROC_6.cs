using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_MEETROC_6 (QNO_RM_MEETROC_6.cpp; vftable 0xB3D2A4, object g_QNO_RM_MEETROC_6 0xD60FD0,
/// dynamic initializer sub_90C300, template Q001; C125): the Roc quest after QNO_RM_MEETROC_2 (any
/// of; level 80, party level 100): seven kill missions of the clones MOB_QT_01 .. 07_ROCKY_CLON2
/// (one bit each of the quest data's W06) and a gather mission of ITEM_QNO_RM_MEETROC_6_03 at
/// NPC_RM_VILLAGECHIEF. All seven killed (mask 0x7F) turns ITEM_QNO_RM_MEETROC_6_03 into
/// ITEM_QNO_RM_MEETROC_6_02 and completes the quest. The drop and the reward reset the quest
/// data of QNO_RM_MEETROC_2.
/// </summary>
public sealed class QNO_RM_MEETROC_6() : BasicQuest("QNO_RM_MEETROC_6")
{
    private const string Meetroc6Item2 = "ITEM_QNO_RM_MEETROC_6_02";
    private const string Meetroc6Item3 = "ITEM_QNO_RM_MEETROC_6_03";
    private const string Meetroc6Chief = "NPC_RM_VILLAGECHIEF";

    /// <summary>MEETROC6_ALL_KILLED: the kill mask of the seven clones (W06).</summary>
    private const ushort Meetroc6AllKilled = 0x7F;

    /// <summary>AddMeetroc6Kill: a kill mission of the set-up (one monster, +149 1, +14D 0).</summary>
    private void AddMeetroc6Kill(Game game, byte byIndex, string contents, string monster)
    {
        QuestMission2 mission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = byIndex,
            Contents = contents,
            MonsterCount = 1,
            Dw149 = 1,
            By14D = 0,
        };
        mission.Monsters[0] = monster;
        Missions.Add(mission);
    }

    /// <summary>vf55 (0x90C370): the stores in the binary's order, then the reward (slot 95 with 7).</summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_MEETROC_6::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        AnyPreQuests.Add("QNO_RM_MEETROC_2");
        cond.Flags |= 1;
        cond.Flags |= 0x10000;
        DivideType = 4;
        cond.PartyLevel = 100;
        cond.MinLevel = 80;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Meetroc6Chief;
        Npcs2.Add(Meetroc6Chief);
        RewardChoices = 8;
        AddMeetroc6Kill(game, 0, "SN_CON_QNO_RM_MEETROC_6_01", "MOB_QT_01_ROCKY_CLON2");
        AddMeetroc6Kill(game, 1, "SN_CON_QNO_RM_MEETROC_6_02", "MOB_QT_02_ROCKY_CLON2");
        AddMeetroc6Kill(game, 2, "SN_CON_QNO_RM_MEETROC_6_03", "MOB_QT_03_ROCKY_CLON2");
        AddMeetroc6Kill(game, 3, "SN_CON_QNO_RM_MEETROC_6_04", "MOB_QT_04_ROCKY_CLON2");
        AddMeetroc6Kill(game, 4, "SN_CON_QNO_RM_MEETROC_6_05", "MOB_QT_05_ROCKY_CLON2");
        AddMeetroc6Kill(game, 5, "SN_CON_QNO_RM_MEETROC_6_06", "MOB_QT_06_ROCKY_CLON2");
        AddMeetroc6Kill(game, 6, "SN_CON_QNO_RM_MEETROC_6_07", "MOB_QT_07_ROCKY_CLON2");
        QuestMission4 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 7,
            // the contents string of the gather mission is the seventh kill's (as in the binary)
            Contents = "SN_CON_QNO_RM_MEETROC_6_07",
            NpcCodeName = Meetroc6Chief,
            Dw6D = 0,
        };
        gather.Dw19[0] = 1;
        gather.Items[0] = Meetroc6Item3;
        gather.Dw19[1] = 1;
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_RM_VILLAGECHIEF_QS";
        TalkProgress = "SN_TALK_QNO_RM_MEETROC_6_01";
        TalkAccept = "SN_TALK_QNO_RM_MEETROC_6_02";
        TalkNoReward = "SN_TALK_QNO_RM_MEETROC_6_03";
        TalkCannot = "SN_TALK_QNO_RM_MEETROC_6_04";
        TalkReward = "SN_TALK_QNO_RM_MEETROC_6_05";
        TalkFail = "SN_TALK_QNO_RM_MEETROC_6_07";
        ChatComplete = "SN_TALK_QNO_RM_MEETROC_6_06";
        return LoadReward(game, ID, 7) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 24 (vf24 0x90C9D0; the player, event, kind, the monster): with quest data, the event
    /// result info reset; a party sharing experience and items is needed (GetPartyInfo flags 1 and
    /// 2). Every kill mission: the killed monster's gets its bit of W06 and the contents (1 done,
    /// kind 2); the others their contents (done / kind 1 when not done); saved each. All seven
    /// bits, no _02 yet and an _03 held: the _03 removed, one _02 given: the reward key W06, the
    /// complete chat, the NPC IDs 2, status 8 (1, 1), pay step 1, saved; a failed give asserts and
    /// logs. 0.
    /// </summary>
    /// <remarks>The binary returns nothing (0 here). Without a player or a monster: 0.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        pc.SetEventResultInfo(ID, 0, 0);
        if (!pc.GetPartyType(out byte byType, out _) || (byType & 1) == 0 || (byType & 2) == 0)
            return 0;
        string mob = BasicQuest.CodeNameOf(other) ?? string.Empty;
        for (int i = 0; i < MissionHandlerList.Count; ++i)
        {
            if (Missions[i].Kind != QuestMissionKind.KillMonster)
                continue;
            QuestMission2 mission = (QuestMission2)Missions[i];
            int nBit = 1 << mission.Index;
            if (EqualsIgnoreCase(mission.Monsters[0], mob))
            {
                data.W06 = unchecked((ushort)(data.W06 | nBit));
                ushort wMask = data.W06;
                pc.UpdateQuestContentsString(game, ID, mission.Index, Missions[i].Contents ?? string.Empty, 1,
                                             (wMask & nBit) != 0 ? 1u : 0u, 0, 0, 2, false);
            }
            else
            {
                bool bDone = (data.W06 & nBit) != 0;
                pc.UpdateQuestContentsString(game, ID, mission.Index, Missions[i].Contents ?? string.Empty, 1,
                                             bDone ? 1u : 0u, 0, 0, bDone ? (byte)0 : (byte)1, false);
            }
            pc.SaveQuestNow(game, ID);
        }
        if (data.W06 != Meetroc6AllKilled)
            return 0;
        if (QuestScriptUtil.InquireItem(game, pc, Meetroc6Item2, 2, -1) != 0)
            return 0;
        if (QuestScriptUtil.InquireItem(game, pc, Meetroc6Item3, 2, -1) == 0)
            return 0;
        QuestTemplates.RemoveItems(game, pc, Meetroc6Item3);
        pc.AddItemExt(game, 0, Meetroc6Item2, 1, out ushort wResult, 0, 0, 0, 0, true);
        if (wResult == 1)
        {
            data.RewardKey = unchecked((byte)data.W06);
            pc.SendQuestEventMessage(ChatComplete);
            SendNpcIDs2(game, pc);
            pc.UpdateQuestStatus(game, ID, 8, true, true);
            data.PayStep = 1;
            pc.SaveQuestNow(game, ID);
        }
        else
        {
            Diagnostics.AssertFail("CQNO_RM_MEETROC_6::OnEvent04: AddItem_EXT");
            game.Quests.Server.Log(0x2000000, $"Failed to add item to player [JID: {unchecked((int)pc.JID)}]");
        }
        return 0;
    }

    /// <summary>
    /// The tail of slots 29 / 67 (DropAndResetMeetroc2; inlined twice in the binary): DropQuest (1),
    /// the spots, the items, the repeat count; then QNO_RM_MEETROC_2's quest data reset (W0C, the
    /// started flag, the reward key 0, the mission mask 0xFF), its achievement count 0, saved and
    /// its event 8 raised. The RaiseEvent result (<paramref name="bFound"/> true); without that
    /// data an assert, 0 (<paramref name="bFound"/> false).
    /// </summary>
    private int DropAndResetMeetroc2(Game game, PlayerCharacter pc, out bool bFound)
    {
        DropQuest(game, pc, 1);
        if (Ready != 0)
        {
            UpdateSpots(game, pc, null);
            QuestTemplates.RemoveItems(game, pc, Meetroc6Item2);
            QuestTemplates.RemoveItems(game, pc, Meetroc6Item3);
            if (Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
                ++cond.RepeatLeft;
        }
        uint dwQuest2 = game.Quests.Server.GetQuestIDByCodeName("QNO_RM_MEETROC_2");
        if (pc.GetQuestData(dwQuest2) is not { } entry2)
        {
            bFound = false;
            Diagnostics.AssertFail("CQNO_RM_MEETROC_6: no quest data of QNO_RM_MEETROC_2");
            return 0;
        }
        bFound = true;
        BasicQuestData data2 = new(entry2.Data);
        data2.W0C = 0;
        data2.Started = 0;
        data2.MissionMask = 0xFF;
        data2.RewardKey = 0;
        pc.SetQuestAchievementCount(game, dwQuest2, 0);
        pc.SaveQuestNow(game, dwQuest2);
        return pc.RaiseEvent(dwQuest2, 8, 0, null);
    }

    /// <summary>
    /// Slot 29 (vf29 0x90CE00; event 8, the quest dropped): with quest data the drop tail
    /// (DropAndResetMeetroc2). Its result; 0 without quest data.
    /// </summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) == null)
            return 0;
        return DropAndResetMeetroc2(game, pc, out _);
    }

    /// <summary>
    /// Slot 61 (vf61 0x90CEF0): CBasicQuest::StartQuest, then the kill missions' contents
    /// (UpdateKindContents: by index, the kind -1, no send 1).
    /// </summary>
    /// <remarks>The binary returns nothing (the end of the handler vector: 1 here); 0 without quest data.</remarks>
    public override int StartQuest(Game game, PlayerCharacter pc)
    {
        base.StartQuest(game, pc);
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        QuestScriptUtil.UpdateKindContents(game, pc, this, QuestMissionKind.KillMonster, new BasicQuestData(entry.Data).W06, true, -1, 1);
        return 1;
    }

    /// <summary>
    /// Slot 58 (vf58 0x90D090): CBasicQuest::ResumeQuest, then the event 30 handler (registered on
    /// the player, kept in the volatile slot +30) when the first mission is a kill mission. 1; 0
    /// without quest data.
    /// </summary>
    public override int ResumeQuest(Game game, PlayerCharacter pc)
    {
        base.ResumeQuest(game, pc);
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        if (Missions[0].Kind == QuestMissionKind.KillMonster)
        {
            if (pc.RegisterEventHandler(1, ID, 30) is { } handler)
                entry.Volatile[BasicQuestHandlerSlot.Event30] = handler;
        }
        return 1;
    }

    /// <summary>
    /// Slot 42 (vf42 0x90D140; event 30): in progress (1 / 7 / 8) the kill missions' contents sent
    /// again (by the mission, the kind 1, no send 1). The status otherwise; 0 without quest data.
    /// </summary>
    /// <remarks>The original returns the address of the handler vector (1 here).</remarks>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        if (pc.GetQuestStatus(ID) != 1 && pc.GetQuestStatus(ID) != 7)
        {
            byte byStatus = pc.GetQuestStatus(ID);
            if (byStatus != 8)
                return byStatus;
        }
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        QuestScriptUtil.UpdateKindContents(game, pc, this, QuestMissionKind.KillMonster, new BasicQuestData(entry.Data).W06, false, 1, 1);
        return 1;
    }

    /// <summary>
    /// Slot 69 (vf69 0x90D2D0): the kill missions' contents (by the mission, the kind -1); with a
    /// reward the complete chat (not at status 8 yet), the NPC IDs 2, status 8 (notify when
    /// <paramref name="nArg"/> is 0), By08 1 -> 2 and saved (the base slot is not called). 0
    /// without quest data; HasReward's 0; else SaveQuestNow's result.
    /// </summary>
    public override int CheckComplete(Game game, PlayerCharacter pc, int nArg, int bNoMission, string? codeName, int nArg5)
    {
        if (pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        QuestScriptUtil.UpdateKindContents(game, pc, this, QuestMissionKind.KillMonster, data.W06, false, -1, 1);
        int nResult = HasReward(game, pc);
        if (nResult == 0)
            return nResult;
        if (ChatComplete != null && pc.GetQuestStatus(ID) != 8)
            pc.SendQuestEventMessage(ChatComplete);
        SendNpcIDs2(game, pc);
        pc.UpdateQuestStatus(game, ID, 8, nArg == 0, true);
        if (data.By08 == 1)
            data.By08 = 2;
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>
    /// Slot 67 (vf67 0x90D4C0; the player, the NPC): CBasicQuest::GiveReward, then the handlers of
    /// events 4 and 30 off, the items removed, log 201 (the achievement count), and with quest data
    /// the drop tail. 1 after the drop (0 when QNO_RM_MEETROC_2 has no quest data); 0 without the
    /// volatile data or the quest data.
    /// </summary>
    public override int GiveReward(Game game, PlayerCharacter pc, GameObject? npc)
    {
        base.GiveReward(game, pc, npc);
        if (pc.GetVolatileQuestData(ID) is not { } handlers)
            return 0;
        pc.UnregisterEventHandler(handlers[BasicQuestHandlerSlot.Event04] as QuestEventRegistration);
        pc.UnregisterEventHandler(handlers[BasicQuestHandlerSlot.Event30] as QuestEventRegistration);
        QuestTemplates.RemoveItems(game, pc, Meetroc6Item3);
        QuestTemplates.RemoveItems(game, pc, Meetroc6Item2);
        ushort wCount = pc.GetQuestAchievementCount(ID);
        game.Quests.Server.LogChar(pc, 201, ID, wCount);
        if (pc.GetQuestData(ID) == null)
            return 0;
        DropAndResetMeetroc2(game, pc, out bool bFound);
        return bFound ? 1 : 0;
    }
}
