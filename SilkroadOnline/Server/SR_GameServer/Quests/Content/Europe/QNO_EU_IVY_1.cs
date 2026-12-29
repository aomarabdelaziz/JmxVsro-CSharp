using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_IVY_1 (QNO_EU_IVY_1.cpp, C127; object g_QNO_EU_IVY_1 0xD449E8, dynamic initializer
/// sub_8B9750, template Q001): after QNO_CA_HUNTER_1 (level 20, party level 30) at NPC_EU_GENERAL
/// (NPC_EU_ADVENTURER as the second name, count 1); a catch-style mission (kind 8, made item
/// ITEM_QNO_EU_IVY_1_02, 30) and 15 kills of MOB_QT_02_PUNISHER_CLON (kind 2). Killing
/// MOB_QT_01_PUNISHER_CLON (event 29) gives a chance of ITEM_QNO_EU_IVY_1_01 and 30 seconds (m_w0A
/// 10); while they run every second in a battle-field region spawns a MOB_QT_02_PUNISHER_CLON near
/// the player (event 14). The handlers OnSetupQuest (17) and OnAbortQuest (18) are registered by
/// the setup.
/// </summary>
public sealed class QNO_EU_IVY_1() : BasicQuest("QNO_EU_IVY_1")
{
    private const string Ivy1Item = "ITEM_QNO_EU_IVY_1_01";
    private const string Ivy1Punisher = "MOB_QT_02_PUNISHER_CLON";

    /// <summary>IVY1_SECONDS: the seconds of the timed item (sBasicQuestData::m_byRemainTime).</summary>
    private const byte Ivy1Seconds = 30;

    /// <summary>
    /// The RTTI namespace QNO_EU_IVY_1 (0xC82714 g_pQuestServer, 0xC82718 g_dwQuestID) and its
    /// OnPreUseItem (vftable 0xb342a4, slot 1 0x8B93A0: QUEST_ON_PRE_USE_ITEM).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_EU_IVY_1")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnPreUseItem(Game game) =>
            new OnPreUseItemHandler(game, this, "ITEM_QNO_EU_IVY_2_01", "SN_TALK_QNO_EU_IVY_1_08", Ivy1Item,
                                    "SN_TALK_QNO_EU_IVY_1_13");
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8B97C0): the stores in the binary's order: the handler server, OnSetupQuest (0x8B94C0,
    /// event 17) and OnAbortQuest (0x8B96A0, event 18; ITEM_QNO_EU_IVY_2_01, _1_01) added before the
    /// global events, the catch mission (kind 8) and the kill mission (kind 2, 15 kills), the texts
    /// and the reward (slot 95 with 0): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_IVY_1::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_HUNTER_1");
        cond.Flags |= 1;
        cond.PartyLevel = 30;
        cond.MinLevel = 20;
        BlockOperation = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        cond.TimerKind = 1;
        npcList.Npcs[0] = "NPC_EU_GENERAL";
        npcList.Npcs[1] = "NPC_EU_ADVENTURER";
        _ns.Server = game.Quests.Server;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupPreUseItemHandler(game, _ns), HandlerLinks);
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(18, new OnAbortPreUseItemHandler(game, _ns, "ITEM_QNO_EU_IVY_2_01", Ivy1Item),
                                                         HandlerLinks);
        Npcs2.Add("NPC_EU_GENERAL");
        RewardChoices = 2;
        QuestMission8 catchMission = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            NpcCodeName = "NPC_EU_GENERAL",
            Contents = "SN_CON_QNO_EU_IVY_1_01",
            Dw6D = 30,
            By79 = 1,
            CatchItemCodeName = "ITEM_QNO_EU_IVY_1_02",
        };
        catchMission.Dw19[0] = 0;
        Missions.Add(catchMission);
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = "SN_CON_QNO_EU_IVY_1_02",
            MonsterCount = 1,
            Dw149 = 15,
        };
        kill.Monsters[0] = Ivy1Punisher;
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_IVY_1_01";
        TalkAccept = "SN_TALK_QNO_EU_IVY_1_02";
        TalkNoReward = "SN_TALK_QNO_EU_IVY_1_03";
        TalkFail = "SN_TALK_QNO_EU_IVY_1_08";
        TalkCannot = "SN_TALK_QNO_EU_IVY_1_04";
        TalkReward = "SN_TALK_QNO_EU_IVY_1_06";
        ChatComplete = "SN_TALK_QNO_EU_IVY_1_16";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf32 (0x8B9B60; event 14). While the timed item runs: the player's position (slot 61); in a
    /// battle-field region (RefRegionRow::IsBattleField) a MOB_QT_02_PUNISHER_CLON is spawned (kind 1)
    /// at it with a random angle (0 .. 2 pi, truncated to a WORD) and radius (0 .. 20). Then the
    /// seconds counted down: at 0 one stack of the item loses one (a failed deletion asserts, logs
    /// and ends), the status 1 (1, 1), the time limit 0, _10, m_w0A 5 and slot 69; at 10 / 5 the
    /// texts _11 / _12. Every 10 seconds the time limit is resent; saved.
    /// </summary>
    /// <remarks>The binary returns void: the save's result here. The 0x0E-byte position block is the player's place.</remarks>
    public override int OnEvent14(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry || new BasicQuestData(entry.Data).RemainTime == 0)
            return 0;
        QuestServer server = game.Quests.Server;
        NavPlace pos = pc.Place;
        if (game.RefData.FindRegion(pos.Region.Value) is not { } region)
            return 0;
        if (region.IsBattleField != 0)
        {
            NavPlace place = new(pos.Region, pos.Position);
            float fUnit = (float)(server.Rand() / 32767.0);
            float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
            fUnit = (float)(server.Rand() / 32767.0);
            float fRadius = (float)(fUnit * 20.0 + 0.0);
            if (game.RefData.FindRefObjByCodeName(Ivy1Punisher) is not { } refMob)
                return 0;
            uint dwAI = server.GetAIOfCodeName(Ivy1Punisher, 0);
            uint dwAngle = unchecked((ushort)(int)fAngle);
            server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refMob.ID, dwAI, place, dwAngle, fRadius, null, 0);
        }
        BasicQuestData data = new(entry.Data);
        byte byLeft = --data.RemainTime;
        if (byLeft == 0)
        {
            if (QuestScriptUtil.InquireItem(game, pc, Ivy1Item, 2, -1) != 0)
            {
                int nSlot = QuestScriptUtil.InquireItem(game, pc, Ivy1Item, 0, -1);
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) != 1)
                {
                    Diagnostics.AssertFail("CQNO_EU_IVY_1::OnEvent14: the deletion failed");
                    return LogDeleteFailed(game, pc);
                }
            }
            pc.UpdateQuestStatus(game, ID, 1, true, true);
            pc.UpdateQuestTimeLimit(game, ID, 0, 0, 0);
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_1_10");
            new BasicQuestData(entry.Data).W0A = 5;
            CheckComplete(game, pc, 0, 0, null, 0);
        }
        else if (byLeft == 10)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_1_11");
        }
        else if (byLeft == 5)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_1_12");
        }
        byte byTime = new BasicQuestData(entry.Data).RemainTime;
        if (byTime % 10 == 0)
            pc.UpdateQuestTimeLimit(game, ID, (uint)(byTime / 60), (uint)(byTime % 60), 0);
        return pc.SaveQuestNow(game, ID) ? 1 : 0;
    }

    /// <summary>"fail Delete CatchMob Item : %s[%d] -&gt; %s" (0x2000000); the log's result.</summary>
    private int LogDeleteFailed(Game game, PlayerCharacter pc) =>
        game.Quests.Server.Log(0x2000000, $"fail Delete CatchMob Item : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");

    /// <summary>vf39 (0x8B9FA0; event 25, group Q041): QuestScript::HandInTimedItem (_10).</summary>
    public override int OnEvent25(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.HandInTimedItem(game, this, pc, other as GameObject, Ivy1Item, "SN_TALK_QNO_EU_IVY_1_10")
            : 0;

    /// <summary>
    /// vf22 (0x8BA080; the NPC, the event, the answer kind, the player). The single NPC's handler is
    /// m_adwNPCHandler01[0]; slot 83 gets it as its NPC argument. The pay page (3) deletes one item
    /// ITEM_QNO_EU_IVY_1_01 and every ITEM_QNO_EU_IVY_2_01. An unready quest returns 0.
    /// </summary>
    /// <remarks>
    /// Statuses 1, 7 and 8 and page 10 use the quest data read at the start without a NULL check in
    /// the original; 0 here without it.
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
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                int nCount = QuestScriptUtil.InquireItem(game, pc, Ivy1Item, 2, -1);
                if (HasReward(game, pc) != 0 && nCount > 0)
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
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_1_05", 0, 1, handler);
                }
                pc.GetQuestStatus(ID);    // read again, the result is not used
                menu.Page = 0;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_1_04", 0, 1, handler);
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
            if (menu.Page != 1)
            {
                if (menu.Page != 2)
                    return unchecked((int)(menu.Page - 2));
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            }
            uint dwResponse = menu.Response;
            menu.Page = 2;
            if (dwResponse != 5)
                return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
            byte byKinds = GetMissionKinds(pc);
            if ((byKinds & 8) != 0 && GiveMissionItems(game, pc, handler, byKinds) == 2)
                return 2;
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
            if (pc.GetQuestData(ID) is not { } newEntry)
                return 0;
            new BasicQuestData(newEntry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
            return pc.SaveQuestNow(game, ID) ? 1 : 0;
        }
        bool bPaid = false;
        switch (menu.Page)
        {
            case 0:
                pc.TerminateMenu(game);
                UpdateSpots(game, pc, obj);
                break;
            case 2:
                // The binary goes to the status 4 page 2 code: one TerminateMenu, then slot 70.
                pc.TerminateMenu(game);
                return UpdateSpots(game, pc, obj);
            case 3:
            {
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                if (QuestScriptUtil.InquireItem(game, pc, Ivy1Item, 2, -1) == 0)
                {
                    // The menu stays.
                    return game.Quests.Server.Log(0x2000000,
                        $"fail pay quest. because don`t have Catch Mob : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                    break;
                }
                int nSlot = QuestScriptUtil.InquireItem(game, pc, Ivy1Item, 0, -1);
                if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) != 1)
                {
                    Diagnostics.AssertFail("CQNO_EU_IVY_1::OnEvent01: the deletion failed");
                    return LogDeleteFailed(game, pc);
                }
                QuestTemplates.RemoveItems(game, pc, "ITEM_QNO_EU_IVY_2_01");
                bPaid = true;
                break;
            }
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).W0C = unchecked((ushort)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_1_13", 0, 1, handler);
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>
    /// vf41 (0x8BA700; event 29: the killed monster in the fourth argument): QuestScript::
    /// TryTimedItemDrop of MOB_QT_01_PUNISHER_CLON (30 seconds, the hit text _07).
    /// </summary>
    public override int OnEvent29(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc
            ? QuestScriptUtil.TryTimedItemDrop(game, this, pc, nKind, other as GameObject, "MOB_QT_01_PUNISHER_CLON", Ivy1Item,
                                               Ivy1Seconds, "SN_TALK_QNO_EU_IVY_1_08", "SN_TALK_QNO_EU_IVY_1_13",
                                               "SN_TALK_QNO_EU_IVY_1_17", "SN_TALK_QNO_EU_IVY_1_07")
            : 0;

    /// <summary>vf63 (0x8BA8F0): slot 103 (<see cref="TakeQuestItems"/>), then CBasicQuest::DropQuest.</summary>
    public override int DropQuest(Game game, PlayerCharacter pc, int nArg)
    {
        TakeQuestItems(game, pc);
        return base.DropQuest(game, pc, nArg);
    }

    /// <summary>
    /// vf103 (0x8BA920; group Q080 with CQNO_CA_THIEF_2's 0x8C5980): every ITEM_QNO_EU_IVY_1_01
    /// removed (QuestScript_RemoveItems); 1.
    /// </summary>
    public int TakeQuestItems(Game game, PlayerCharacter pc)
    {
        QuestTemplates.RemoveItems(game, pc, Ivy1Item);
        return 1;
    }

    /// <summary>
    /// sub_8BA940 (C127; slot 42 of CQNO_EU_IVY_1 and, by identical code folding, of
    /// CQNO_EU_EASTEU_14_1 / CQNO_CA_GORIA_6 / CQNO_EU_GENERAL_1): QuestScript::ResendCatchTime.
    /// </summary>
    public override int OnEvent30(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.ResendCatchTime(game, this, pc) : 0;
}
