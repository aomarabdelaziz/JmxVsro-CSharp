using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Items;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Engine;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Europe;

/// <summary>
/// CQNO_EU_IVY_3 (QNO_EU_IVY_3.cpp, C127; object g_QNO_EU_IVY_3 0xD454D8, dynamic initializer
/// sub_8BDB30, template Q001): after QNO_EU_IVY_1 (level 20, party level 30) at NPC_EU_GENERAL; a
/// party instance quest (INS_QNO_EU_IVY_3, 21 minutes). Five gather missions (kind 1): the item
/// ITEM_QNO_EU_IVY_3_08 of MOB_QT_01_IVY and _02 .. _05 of MOB_QT_01_SOLDIER_CLON,
/// MOB_QT_03_PUNISHER_CLON, MOB_QT_01_PUNISHER (100 %) and MOB_AM_PUNISHER (5 %), then 5 x _01 at
/// the NPC (kind 4). Raising _01 near one of three places spawns the monster of the place (an
/// OnTimer and an OnDeadForEventMonster handler at it); _05 turns _02 .. _04 into _06; raising _06
/// near the gate (party leader) creates the instance world.
/// </summary>
public sealed class QNO_EU_IVY_3() : BasicQuest("QNO_EU_IVY_3"), IQuestCreateInstance
{
    private const string Ivy3Bundle = "ITEM_QNO_EU_IVY_3_01";
    private const string Ivy3Change = "ITEM_QNO_EU_IVY_3_05";
    private const string Ivy3Key = "ITEM_QNO_EU_IVY_3_06";
    private const string Ivy3Proof = "ITEM_QNO_EU_IVY_3_08";
    private const string Ivy3Content = "SN_CON_QNO_EU_IVY_3";
    private const string Ivy3Npc = "NPC_EU_GENERAL";

    /// <summary>sIvy3SpawnPlace: a spawn place of CheckRaise (region, x, y, z, the range).</summary>
    private readonly record struct SpawnPlace(ushort RegionID, int X, int Y, int Z, uint Range, string Item, string Mob);

    /// <summary>s_aIvy3Place / s_apszIvy3PlaceItem / s_apszIvy3PlaceMob: the three spawn places, the item that marks the place as done and the monster spawned there.</summary>
    private static readonly SpawnPlace[] Places =
    [
        new(27237, 1057, 218, 634, 1000, "ITEM_QNO_EU_IVY_3_04", "MOB_QT_01_PUNISHER"),
        new(25954, 1661, 180, 210, 700, "ITEM_QNO_EU_IVY_3_03", "MOB_QT_03_PUNISHER_CLON"),
        new(25187, 646, 182, 204, 600, "ITEM_QNO_EU_IVY_3_02", "MOB_QT_01_SOLDIER_CLON"),
    ];

    /// <summary>s_aIvy3Gather: the five gather missions of the setup (the monster, the item, the drop ratio).</summary>
    private static readonly (string Mob, string Item, float DropRatio)[] Gathers =
    [
        ("MOB_QT_01_IVY", "ITEM_QNO_EU_IVY_3_08", 100.0f),
        ("MOB_QT_01_SOLDIER_CLON", "ITEM_QNO_EU_IVY_3_02", 100.0f),
        ("MOB_QT_03_PUNISHER_CLON", "ITEM_QNO_EU_IVY_3_03", 100.0f),
        ("MOB_QT_01_PUNISHER", "ITEM_QNO_EU_IVY_3_04", 100.0f),
        ("MOB_AM_PUNISHER", "ITEM_QNO_EU_IVY_3_05", 5.0f),
    ];

    /// <summary>The answer of the page 20 ("_16").</summary>
    private static readonly string[] Page20Answer = ["SN_TALK_QNO_EU_IVY_3_17"];

    /// <summary>
    /// The RTTI namespace QNO_EU_IVY_3 (g_dwQuestID 0xC8271C, g_InstanceWorld 0xC676A8):
    /// OnAfterActivated (0x8BBA20, Q007), OnInstanceInvitaionAnswered (0x8BB900, Q011 party),
    /// OnLeaveWorld (0x8BD160, Q022 timer), OnSetupQuest (0x8BD840, QUEST_ON_SETUP_INSTANCE),
    /// OnEnterWorld (0x8BD250, QUEST_ON_ENTER_WORLD_INSTANCE), OnPartyStatusChanged (sub_8BBB40,
    /// QUEST_PARTY_LEAVE_REQ), OnDead (0x8BBF10, QUEST_ON_DEAD_TELEPORT "MOB_QT_01_IVY", "_21", 0,
    /// 0, 1) and OnUpdate (0x8BC5C0, C138 QUEST_ON_UPDATE_INSTANCE: the state 0 talk chain _11 ..
    /// _13 of "IVY", PreState QUEST_UPDATE_FETCH_STATE2, talks _24 / _14 / _15 / _22, the user
    /// bodies QUEST_USER_STATE_LEAVE / QUEST_USER_LEAVE_STATE).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_EU_IVY_3")
    {
        /// <inheritdoc/>
        public override GameEventHandler? NewOnAfterActivated(Game game) => new OnAfterActivatedHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitationAnsweredPartyHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorldTimerHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => new OnEnterWorldInstanceHandler(game, this, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnPartyStatusChanged(Game game) => new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Request);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnDead(Game game) =>
            new OnDeadTeleportHandler(game, this, "MOB_QT_01_IVY", "SN_TALK_QNO_EU_IVY_3_21", 0, false, true);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) =>
            new OnUpdateInstanceHandler(game, this, "MOB_QT_01_IVY", "IVY", QuestInstanceState0.Talk3,
                                        "SN_TALK_QNO_EU_IVY_3_11", "SN_TALK_QNO_EU_IVY_3_12", "SN_TALK_QNO_EU_IVY_3_13", false,
                                        "SN_TALK_QNO_EU_IVY_3_24", "SN_TALK_QNO_EU_IVY_3_14", "SN_TALK_QNO_EU_IVY_3_15",
                                        "SN_TALK_QNO_EU_IVY_3_22", QuestInstanceUserLeave.StateLeave, QuestInstanceUserLeave.LeaveState);
    }

    /// <summary>
    /// QNO_EU_IVY_3::OnDeadForEventMonster (C137; ctor 0x8BF7F0, slot 1 0x8BBC40): {dead monster,
    /// killer}: 2 without one of them or when the killer's party information fails (slot 76).
    /// Every member JID of the party (FindPCByJID; members not found are skipped) in the killer's
    /// game world whose place is within 1000 of the monster's (the monster's position read once)
    /// and who holds neither ITEM_QNO_EU_IVY_3_06 nor the item of the place (m_strItem) gets that
    /// item dropped by the monster (ForceDropItem: 1, the member's game ID). The handler unlinks
    /// itself; 0.
    /// </summary>
    /// <remarks>A killer that is not a player (no party information) or a dead object that is not a character (no ForceDropItem) answers 2.</remarks>
    private sealed class OnDeadForEventMonster(Game game, QuestNamespace ns, string item) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            object? deadObj = arg.ReadObject();
            object? killerObj = arg.ReadObject();
            if (deadObj is not CharacterObject dead || killerObj is not GameObject killer)
                return 2;
            if (killer is not PlayerCharacter { Party: { } party })
                return 2;
            PartyInfoSnapshot info = party.GetInfo();
            NavPlace entryDead = dead.Place;
            foreach (uint dwJID in info.MemberIDs)
            {
                if (Server.FindPCByJID(dwJID) is not { } member)
                    continue;
                if (killer.WorldID != member.WorldID)
                    continue;
                NavPlace entryMember = member.Place;
                NavPlace placeDead = new(entryDead.Region, entryDead.Position);
                NavPlace placeMember = new(entryMember.Region, entryMember.Position);
                if (!QuestServer.IsInRange(placeDead, placeMember, 1000))
                    continue;
                if (QuestScriptUtil.InquireItem(Game, member, "ITEM_QNO_EU_IVY_3_06", 2, -1) != 0)
                    continue;
                if (QuestScriptUtil.InquireItem(Game, member, item, 2, -1) != 0)
                    continue;
                dead.ForceDropItem(Game, item, 1, member.GameID, 0, false, false, 0, null);
            }
            Unlink();
            return 0;
        }
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8BDBA0): the stores in the binary's order; without the instance world (or one that
    /// is not of type 1) 0 before the handler and the missions. The five gather missions (kind 1,
    /// one monster, one item each; the drop ratio 100, 5 for MOB_AM_PUNISHER; TakeAll 0 except the
    /// first) and the kind-4 mission (5 x _01 at the NPC); the reward (slot 95 with 1) and _06
    /// registered: 1.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("QNO_EU_IVY_3::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_EU_IVY_1");
        cond.Flags |= 1;
        cond.PartyLevel = 30;
        cond.MinLevel = 20;
        cond.Flags |= 0x10000;
        DivideType = 1;
        RetryAfterDrop = 1;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Ivy3Npc;
        By56C = 1;
        RefGameWorld? world = game.RefData.FindGameWorldByCodeName("INS_QNO_EU_IVY_3");
        if (world == null || world.Type != 1)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, _ns), HandlerLinks);
        _ns.InstanceWorldID = unchecked((ushort)world.ID);
        _ns.InstanceRegionID = 1;
        Npcs2.Add(Ivy3Npc);
        RewardChoices = 6;
        for (int i = 0; i < Gathers.Length; ++i)
        {
            QuestMission1 gather = new()
            {
                Server = game.Quests.Server,
                QuestID = ID,
                Index = (byte)i,
                NpcCodeName = Ivy3Npc,
                Contents = Ivy3Content,
                MonsterCount = 1,
                ItemCodeName = Gathers[i].Item,
            };
            gather.Monsters[0] = Gathers[i].Mob;
            if (i != 0)
                gather.TakeAll = 0;
            gather.DropRatios[0] = Gathers[i].DropRatio;
            gather.ItemNeed = 1;
            Missions.Add(gather);
        }
        QuestMission4 bundle = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 6,
            Contents = Ivy3Content,
        };
        bundle.Dw19[0] = 1;
        bundle.NpcCodeName = Ivy3Npc;
        bundle.Items[0] = Ivy3Bundle;
        bundle.Dw19[1] = 5;
        bundle.Dw6D = 0;
        Missions.Add(bundle);
        TalkMenuTitle = "SN_NPC_EU_GENERAL_QS";
        TalkProgress = "SN_TALK_QNO_EU_IVY_3_01";
        TalkAccept = "SN_TALK_QNO_EU_IVY_3_02";
        TalkNoReward = "SN_TALK_QNO_EU_IVY_3_03";
        TalkCannot = "SN_TALK_QNO_EU_IVY_3_04";
        TalkFail = "SN_TALK_QNO_EU_IVY_3_05";
        TalkReward = "SN_TALK_QNO_EU_IVY_3_06";
        ChatComplete = "SN_TALK_QNO_EU_IVY_3_20";
        TalkParty = "SN_TALK_QNO_EU_IVY_3_23";
        if (LoadReward(game, ID, 1) == 0)
            return 0;
        RegisterAtItem(game, Ivy3Key);
        return 1;
    }

    /// <summary>Slot 23 (sub_8B5F90, folded; QNO_EU_EASTEU_21.cpp): QuestScript::StampDayThenEvent05.</summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>
    /// vf26 (0x8BE090; event 6: the monster, the player in the fourth argument). As
    /// CBasicQuest::OnEvent06 for MOB_AM_PUNISHER only (CompareStringA locale 0x400, flags 0):
    /// every gather mission's matching monster gets the event and the contents (6); a counted one
    /// marks the missions (100) and saves. No stop after the first kill. 0 without quest data, the
    /// comparison minus 2 for another monster, else 1.
    /// </summary>
    /// <remarks>
    /// The original ends with the address of the handler vector (1 here); the CompareStringA result
    /// minus CSTR_EQUAL is the sign of an ordinal comparison here.
    /// </remarks>
    public override int OnEvent06(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        int nCmp = Math.Sign(string.CompareOrdinal(CodeNameOf(obj) ?? string.Empty, "MOB_AM_PUNISHER"));
        if (nCmp != 0)
            return nCmp;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            if (Missions[i] is not QuestMission1 { Kind: QuestMissionKind.GatherFromMonster } mission)
                continue;
            for (int k = 0; k < mission.MonsterCount; ++k)
            {
                if (QuestServer.CompareText(CodeNameOf(obj) ?? string.Empty, mission.Monsters[k] ?? string.Empty) != 0)
                    continue;
                int bCounted = MissionHandlerList[i].OnEvent(game, mission, obj, nEvent, nKind, pc);
                UpdateMissionResult(game, pc, 6, mission.Index, 1);
                if (bCounted != 0)
                {
                    new BasicQuestData(entry.Data).MissionMask = 100;
                    pc.SaveQuestNow(game, ID);
                }
            }
        }
        return 1;
    }

    /// <summary>
    /// vf24 (0x8BE2B0; the player, event, kind, the monster). In a valid party the first gather
    /// mission whose handler counts the kill completes the check (slot 69); a kill of
    /// MOB_QT_01_IVY then takes every _01 and, while the player holds _06, every _06, gives _08 (its
    /// result is not read), the time limit (0, 1, 0) and the contents of the quest (2, 1 then 2,
    /// 0). The binary returns void (0 here).
    /// </summary>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || other is not GameObject mob)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        bool bGathered = false;
        for (int i = 0; i < MissionHandlerList.Count && i < Missions.Count; ++i)
        {
            QuestMission mission = Missions[i];
            if (mission.Kind != QuestMissionKind.GatherFromMonster || bGathered)
                continue;
            if (MissionHandlerList[i].OnEvent(game, mission, pc, nEvent, nKind, mob) == 0)
                continue;
            CheckComplete(game, pc, 0, 1, null, 0);
            bGathered = true;
            if (QuestServer.CompareText(CodeNameOf(mob) ?? string.Empty, "MOB_QT_01_IVY") != 0)
                continue;
            QuestTemplates.RemoveItems(game, pc, Ivy3Bundle);
            if (QuestScriptUtil.InquireItem(game, pc, Ivy3Key, 2, -1) == 0)
                continue;
            QuestTemplates.RemoveItems(game, pc, Ivy3Key);
            HelpersEUR.AddQuestItem(game, pc, Ivy3Proof, 1);
            pc.UpdateQuestTimeLimit(game, ID, 0, 1, 0);
            pc.UpdateQuestContentsString(game, ID, 1, Ivy3Content, 1, 1, 0, 0, 2, true);
            pc.UpdateQuestContentsString(game, ID, 1, Ivy3Content, 1, 1, 0, 0, 2, false);
        }
        return 0;
    }

    /// <summary>
    /// vf22 (0x8BE530; the NPC, event, the answer kind, the player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page 1 in a valid party (slot 90), else the party text (page 2); in
    /// progress with a reward the reward window (page 3) or the fail text; without one: holding
    /// _06 the text _04, holding _01 the "cannot" text, else once a game day (the BYTE By09 against
    /// the WORD of the day) the page 20; status 2 the reward window. Kind 1: the spots. Kind 2:
    /// status 4 page 1 accepts (the mission items of kind 2 first), page 2 closes; else by page (3:
    /// the pay needs _08; 10: five _01 given; 20: the text _18).
    /// </summary>
    /// <remarks>The quest data of the top is not NULL-checked in the original; 0 here where it is used without it.</remarks>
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
                BasicQuestData data = new(entry.Data);
                if (HasReward(game, pc) != 0)
                {
                    data.PayStep = 1;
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
                if (QuestScriptUtil.InquireItem(game, pc, Ivy3Key, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_3_04", 0, 1, handler);
                }
                if (QuestScriptUtil.InquireItem(game, pc, Ivy3Bundle, 2, -1) != 0)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, TalkCannot, 0, 1, handler);
                }
                ushort wDay = unchecked((ushort)game.Quests.Server.GetGameDay());
                if (data.By09 == wDay)
                {
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_3_19", 0, 1, handler);
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_EU_IVY_3_16", Page20Answer, 1, handler);
                data.By09 = unchecked((byte)wDay);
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
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                if (QuestScriptUtil.InquireItem(game, pc, Ivy3Proof, 2, -1) == 0)
                {
                    game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have Catch Mob : {CodeName}[{unchecked((int)ID)}] - >{pc.Name}");
                    break;
                }
                new BasicQuestData(payEntry.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                if (PayQuest(game, pc, obj, 1) != 0)
                    bPaid = true;
                else
                    game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{unchecked((int)ID)}] -> {pc.Name}");
                break;
            }
            case 10:
                if (HelpersEUR.HasEmptySlot(pc))
                {
                    HelpersEUR.AddQuestItem(game, pc, Ivy3Bundle, 5);
                    if (entry == null)
                        return 0;
                    new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                }
                else
                {
                    menu.Page = 0;
                }
                break;
            case 20:
                menu.Page = 10;
                return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_EU_IVY_3_18", 0, 1, handler);
        }
        return HelpersEUR.EndTalk(game, this, pc, obj, bPaid);
    }

    /// <summary>vf29 (0x8BEC10; event 8): every _06 removed, then CBasicQuest::OnEvent08 (its result).</summary>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is PlayerCharacter pc)
            QuestTemplates.RemoveItems(game, pc, Ivy3Key);
        return base.OnEvent08(game, obj, nEvent, nKind, other);
    }

    /// <summary>
    /// vf103 (0x8BEC40, group Q042): QuestScript::CreatePartyInstance, 21 minutes; the members'
    /// quest data after the world test; a member without an earlier run needs _06. The binary
    /// returns a char.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1260000, "SN_TALK_QNO_EU_IVY_3_27", Ivy3Key, false) ? 1 : 0;

    /// <summary>
    /// vf01 (0x8BEF10; the player, the item). _01 / _05 / _06 only (CompareText); a teleporting
    /// player or one without the running quest: false.
    /// _01: in a shared party (else _26) the first of the three places in range whose item the
    /// player does not hold yet (none: _25) spawns its monster near the player (world {1, 1}, a
    /// random angle 0 .. 2 pi truncated to a WORD, radius 20 .. 100); it gets an OnTimer (kind 1,
    /// event 20, once after 300000 ms) and an OnDeadForEventMonster with the place's item (kind 0,
    /// event 2). True (also when the spawn fails: asserted).
    /// _05: with a free slot and all three place items, _06 is given and one of each place item
    /// deleted (InquireItem 0, 0; a failed deletion asserts): true; else false.
    /// _06: in the default world (1) near the gate (600) in a shared party, the party leader
    /// creates the instance world (slot 103, its result not read); else the texts _10 / _08 / _09.
    /// False.
    /// </summary>
    public override bool CheckRaise(Game game, PlayerCharacter pc, InventoryItem item)
    {
        string code = CodeNameOf(item) ?? string.Empty;
        byte byRaise;
        if (QuestServer.CompareText(Ivy3Bundle, code) == 0)
            byRaise = 1;
        else if (QuestServer.CompareText(Ivy3Change, code) == 0)
            byRaise = 2;
        else if (QuestServer.CompareText(Ivy3Key, code) == 0)
            byRaise = 3;
        else
            return false;
        if (pc.TeleportState != 0 || pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID))
            return false;
        QuestServer server = game.Quests.Server;
        if (byRaise == 1)
        {
            if (IsInSharedParty(game, pc) == 0)
            {
                pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_3_26");
                return false;
            }
            NavPlace placePlayer = QuestScriptUtil.ClearPlace();
            GetObjPlace(game, pc, ref placePlayer);
            int nPlace = 0;
            for (;;)
            {
                SpawnPlace spot = Places[nPlace];
                NavPlace placeSpot = new(new RegionId(spot.RegionID), new Vector3(spot.X, spot.Y, spot.Z));
                if (QuestServer.IsInRange(placePlayer, placeSpot, spot.Range) &&
                    QuestScriptUtil.InquireItem(game, pc, spot.Item, 2, -1) == 0)
                    break;
                if (++nPlace >= Places.Length)
                {
                    pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_3_25");
                    return false;
                }
            }
            float fUnit = (float)(server.Rand() / 32767.0);
            float fAngle = (float)(fUnit * 6.2831854820251465 + 0.0);
            fUnit = (float)(server.Rand() / 32767.0);
            float fRadius = (float)(fUnit * 80.0 + 20.0);
            string mobCode = Places[nPlace].Mob;
            if (game.RefData.FindRefObjByCodeName(mobCode) is not { } refMob)
                return false;
            uint dwAI = server.GetAIOfCodeName(mobCode, 0);
            GameObject? mob = server.SpawnMonster(GameWorldManager.MakeKey(1, 1), 1, refMob.ID, dwAI, placePlayer,
                                                  unchecked((ushort)(int)fAngle), fRadius, null, 0);
            if (mob == null)
            {
                Diagnostics.AssertFail("CQNO_EU_IVY_3::CheckRaise: SpawnMonster failed");
                return true;
            }
            QuestMonsterTimeOutHandler timer = new();
            timer.SetTimer(300000, 0);
            mob.EventHandlers.AddHandler(1, 20, timer, null);
            mob.EventHandlers.AddHandler(0, 2, new OnDeadForEventMonster(game, _ns, Places[nPlace].Item), null);
            return true;
        }
        if (byRaise == 2)
        {
            if (!HelpersEUR.HasEmptySlot(pc))
                return false;
            for (int i = 0; i < Places.Length; ++i)
            {
                if (QuestScriptUtil.InquireItem(game, pc, Places[i].Item, 2, -1) == 0)
                    return false;
            }
            if (HelpersEUR.AddQuestItem(game, pc, Ivy3Key, 1) != 1)
                return false;
            for (int i = 0; i < Places.Length; ++i)
            {
                int nSlot = QuestScriptUtil.InquireItem(game, pc, Places[i].Item, 0, 0);
                pc.DelItemExt(game, 0, unchecked((byte)nSlot), 1, out ushort wResult, 0, 0);
                if (wResult != 1)
                {
                    Diagnostics.AssertFail("CQNO_EU_IVY_3::CheckRaise: DelItem_EXT failed");
                    return false;
                }
            }
            return true;
        }
        if (pc.WorldID != 1)
            return false;
        NavPlace placeAt = QuestScriptUtil.ClearPlace();
        GetObjPlace(game, pc, ref placeAt);
        NavPlace placeGate = new(new RegionId(25183), new Vector3(1882.0f, -169.0f, 632.0f));
        if (!QuestServer.IsInRange(placeAt, placeGate, 600))
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_3_10");
            return false;
        }
        if (IsInSharedParty(game, pc) == 0)
        {
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_3_08");
            return false;
        }
        if (pc.Party is not { } party)
            return false;
        if (party.MasterJID == pc.JID)
            CreateInstance(game, pc);
        else
            pc.SendQuestEventMessage("SN_TALK_QNO_EU_IVY_3_09");
        return false;
    }
}
