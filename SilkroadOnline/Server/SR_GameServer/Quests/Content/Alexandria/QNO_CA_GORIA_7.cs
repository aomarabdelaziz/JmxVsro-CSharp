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

namespace JmxVsro.GameServer.Quests.Content.Alexandria;

/// <summary>
/// CQNO_CA_GORIA_7 (QNO_CA_THIEF_2.cpp, C132; object g_QNO_CA_GORIA_7 0xD475A8, dynamic initializer
/// sub_8C3960, template Q001): after QNO_CA_GORIA_6 (level 29, party level 40) at NPC_CA_HUNTER; a
/// party instance quest (INS_QNO_CA_GORIA_7, 21 minutes; the shared party's leader raises
/// ITEM_QNO_CA_GORIA_7_03 at the gate). One kill of MOB_QT_01_HUNLANCER (kind 2) and the key _03
/// brought back (kind 4); CQNO_EU_EASTEU_21's shape with its own talk. The handlers of the RTTI
/// namespace QNO_CA_GORIA_7 are those of <see cref="HandlerNs"/>.
/// </summary>
public sealed class QNO_CA_GORIA_7() : BasicQuest("QNO_CA_GORIA_7"), IQuestCreateInstance
{
    private const string Key = "ITEM_QNO_CA_GORIA_7_03";
    private const string Lancer = "MOB_QT_01_HUNLANCER";

    /// <summary>The once-a-day answer of page 10.</summary>
    private static readonly string[] FetchAnswer = ["SN_TALK_QNO_CA_GORIA_7_06"];

    /// <summary>
    /// The RTTI namespace QNO_CA_GORIA_7 (0xC82724 g_dwQuestID, 0xC676AC g_InstanceWorld {1, 1}, set
    /// by the setup) and its handlers: OnAfterActivated (0x8C1DD0, Q007), OnLeaveWorld (0x8C30A0,
    /// Q022, the timer variant), OnEnterWorld (0x8C3190, C137), OnPartyStatusChanged (sub_8BBB40,
    /// folded; QUEST_PARTY_LEAVE_REQ), OnDead (0x8C1EF0; QUEST_ON_DEAD_TELEPORT with the lancer,
    /// "_15", 1, 0, 1), OnUpdate (0x8C25B0, C138; step 3: the state before the leave). OnSetupQuest
    /// (0x8C3780) is the instance quests' copy without the OnInstanceInvitaionAnswered.
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_CA_GORIA_7")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnAfterActivated(Game game) => new OnAfterActivatedHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldTimerHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => new OnEnterWorldInstanceHandler(game, this, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnPartyStatusChanged(Game game) =>
            new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Request);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnDead(Game game) =>
            new OnDeadTeleportHandler(game, this, Lancer, "SN_TALK_QNO_CA_GORIA_7_15", 1, false, true);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) =>
            new OnUpdateInstanceHandler(game, this, Lancer, "GORIA", QuestInstanceState0.Talk, "SN_TALK_QNO_CA_GORIA_7_14", null, null, true,
                                        "SN_TALK_QNO_CA_GORIA_7_25", "SN_TALK_QNO_CA_GORIA_7_16", "SN_TALK_QNO_CA_GORIA_7_17",
                                        "SN_TALK_QNO_CA_GORIA_7_23", QuestInstanceUserLeave.StateLeaveTime, QuestInstanceUserLeave.StateLeave);
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8C39D0): CQNO_EU_EASTEU_21's setup with the hunter's texts (diffed): the timer kind 0,
    /// the gather mission's index BYTE is 6 (the binary's), no deliver chat, the completion chat
    /// null. Without the instance world (or one that is not of type 1) 0 before the handler and the
    /// missions; else m_570 {the world ID, 1}, OnSetupQuest added before event 17, the namespace's
    /// instance world {the world ID, 1}, the reward (slot 95 with 1): 1 when it loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_CA_GORIA_7::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_CA_GORIA_6");
        cond.Flags |= 1;
        cond.PartyLevel = 40;
        cond.MinLevel = 29;
        cond.Flags |= 0x10000;
        DivideType = 1;
        RetryAfterDrop = 1;
        cond.TimerKind = 0;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CA_HUNTER";
        By56C = 1;
        if (game.RefData.FindGameWorldByCodeName("INS_QNO_CA_GORIA_7") is not { } world || world.Type != 1)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, _ns, false), HandlerLinks);
        _ns.InstanceWorldID = unchecked((ushort)world.ID);
        _ns.InstanceRegionID = 1;
        Npcs2.Add("NPC_CA_HUNTER");
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_CA_GORIA_7",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = Lancer;
        Missions.Add(kill);
        QuestMission4 bring = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 6,
            Contents = "SN_CON_QNO_CA_GORIA_7",
            NpcCodeName = "NPC_CA_HUNTER",
            Dw6D = 0,
        };
        bring.Dw19[0] = 1;
        bring.Items[0] = Key;
        bring.Dw19[1] = 1;
        Missions.Add(bring);
        TalkMenuTitle = "SN_NPC_CA_HUNTER_QS";
        TalkProgress = "SN_TALK_QNO_CA_GORIA_7_01";
        TalkAccept = "SN_TALK_QNO_CA_GORIA_7_02";
        TalkNoReward = "SN_TALK_QNO_CA_GORIA_7_03";
        TalkCannot = "SN_TALK_QNO_CA_GORIA_7_04";
        TalkFail = "SN_TALK_QNO_CA_GORIA_7_08";
        TalkReward = "SN_TALK_QNO_CA_GORIA_7_09";
        ChatComplete = null;
        TalkParty = "SN_TALK_QNO_CA_GORIA_7_24";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// vf24 (0x8C3DA0; the player, event, kind, the monster). The kill missions (kind 2) in a valid
    /// party (slot 90; the result info cleared first, no quest data test): a counted kill completes
    /// the quest (slot 69 with no mission test), updates the result of mission kind 4 and removes
    /// _03 (no mission mask, no save). 0 without a party, else 1.
    /// </summary>
    /// <remarks>The original returns the handler vector's address (the loop's end test) after the loop.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            QuestMission mission = Missions[nMission];
            if (mission.Kind != QuestMissionKind.KillMonster)
                continue;
            if (MissionHandlerList[nMission].OnEvent(game, mission, pc, nEvent, nKind, other) == 0)
                continue;
            CheckComplete(game, pc, 0, 1, null, 0);
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
            QuestTemplates.RemoveItems(game, pc, Key);
        }
        return 1;
    }

    /// <summary>
    /// vf22 (0x8C3F20; the NPC, event, the answer kind, the player). Kind 0: status 4 the progress
    /// page 1 in a valid party (slot 90), else the party text (page 2); running with a reward the
    /// pay step 1, saved, the reward window (page 3) or the fail text (page 0); without one holding
    /// _03 the "cannot" text, the same game day (the BYTE m_by09 against the day) "_19" (page 0),
    /// otherwise page 10 with "_05" (the answer "_06"; the day in m_by09, saved); status 2 the
    /// reward window. Kind 1: the spots. Kind 2, status 4: page 1 accepts (answer 5; the mission
    /// items of kind 2 first, the day in m_by09), page 2 closes. Otherwise: pages 0 / 2 close and
    /// update the spots, page 3 pays (no item removed, no COMMON_END), page 10 gives the items again
    /// (2: page 0; else the day, saved, closed, the spots), page 20 shows "_18" (page 10); then
    /// always the menu closed and the spots.
    /// </summary>
    /// <remarks>
    /// The original uses the quest data read at the start without a test (the running path and page
    /// 10: NULL writes); 0 here without it. The day test compares the BYTE m_by09 with the WORD day
    /// (as the binary). Not ready: 0.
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
                if (CheckParty(game, pc) != 0)
                {
                    menu.Page = 1;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
                }
                menu.Page = 2;
                return QuestScriptUtil.ShowMenu(pc, this, TalkParty, 0, 1, handler);
            }
            if (QuestScriptUtil.IsInProgress(pc, ID))
            {
                if (entry == null)
                    return 0;
                if (HasReward(game, pc) != 0)
                {
                    new BasicQuestData(entry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (CanPayQuest(game, pc) != 0)
                    {
                        int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                        menu.Page = 3;
                        return nResult;
                    }
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Key, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (new BasicQuestData(entry.Data).By09 == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_GORIA_7_19", 0, 1, handler);
                }
                menu.Page = 10;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_CA_GORIA_7_05", FetchAnswer, 1, handler);
                new BasicQuestData(entry.Data).By09 = unchecked((byte)wDay);
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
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
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                byte byKinds = GetMissionKinds(pc);
                if ((byKinds & 2) != 0 && GiveMissionItems(game, pc, handler, byKinds) == 2)
                    return 2;
                int nPrepared = pc.PrepareQuestData(game, ID);
                if (nPrepared != 1)
                    return nPrepared;
                StartQuest(game, pc);
                QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                if (pc.GetQuestData(ID) is not { } newEntry)
                    return 0;
                new BasicQuestData(newEntry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                return pc.SaveQuestNow(game, ID) ? 1 : 0;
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
                if (pc.GetQuestData(ID) is not { } payEntry)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) == 0)
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                break;
            case 10:
                if (GiveMissionItems(game, pc, handler, 8) == 2)
                {
                    menu.Page = 0;
                }
                else
                {
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                break;
            case 20:
                menu.Page = 10;
                QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_CA_GORIA_7_18", 0, 1, handler);
                break;
        }
        pc.TerminateMenu(game);
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// vf103 (0x8C4510, group Q042 with CQNO_EU_IVY_3 / CQNO_EU_EASTEU_21): QuestScript::
    /// CreatePartyInstance, 21 minutes, "_26" when full; a member without an earlier run needs _03.
    /// The binary returns a char (1 / 0 here).
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1260000, "SN_TALK_QNO_CA_GORIA_7_26", Key, false) ? 1 : 0;

    /// <summary>
    /// vf01 (0x8C47E0; the player, the item): CQNO_EU_EASTEU_21::CheckRaise with the shared party
    /// test before the range test: _03 used while not teleporting, with quest data, in progress, in
    /// the default world (1); in a shared party (else "_11"), within 700 of the gate (region 26991,
    /// 1154 / 142 / 1506; else "_13"), the party leader (else "_12") opens the instance (slot 103,
    /// its result not read; no party information: nothing). Always false.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        if (QuestServer.CompareText(Key, CodeNameOf(item) ?? string.Empty) != 0)
            return false;
        if (pc.TeleportState != 0 || pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID))
            return false;
        if (pc.WorldID != 1)
            return false;
        if (IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_GORIA_7_11");
            return false;
        }
        NavPlace placePlayer = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placePlayer);
        NavPlace placeGate = new(new RegionId(26991), new Vector3(1154.0f, 142.0f, 1506.0f));
        if (!QuestServer.IsInRange(placePlayer, placeGate, 700))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_CA_GORIA_7_13");
            return false;
        }
        if (pc.GetPartyType(out _, out uint dwMasterJID))
        {
            if (dwMasterJID != pc.JID)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_CA_GORIA_7_12");
                return false;
            }
            CreateInstance(game, pc);
        }
        return false;
    }

    /// <summary>Slot 23 (sub_8B5F90, folded; QNO_EU_EASTEU_21.cpp): QuestScript::StampDayThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
