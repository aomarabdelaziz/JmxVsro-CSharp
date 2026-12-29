using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Quests.Content.Roc;

/// <summary>
/// CQNO_RM_OLDWOMAN_6 (QNO_RM_OLDWOMAN_5.cpp, C127; vftable 0xB3073C, object g_QNO_RM_OLDWOMAN_6
/// 0xD38508, dynamic initializer sub_8A3030, template Q001): a party instance quest after
/// QNO_RM_OLDWOMAN_5 (level 10, party level 20) at NPC_RM_SLAVE2. The leader of a shared party
/// opens the instance world INS_QNO_RM_OLDWOMAN_6 (slot 103, 22 minutes); killing MOB_QT_01_TAHOMET
/// with ITEM_QNO_RM_OLDWOMAN_7_03 turns it into ITEM_QNO_RM_OLDWOMAN_7_01, which is gathered at the
/// NPC (mission kind 4). Own slots 103 / 104 (beyond CBasicQuest's 0 .. 102):
/// <see cref="CreateInstance"/> and <see cref="TryCreateInstance"/>.
/// </summary>
public sealed class QNO_RM_OLDWOMAN_6() : BasicQuest("QNO_RM_OLDWOMAN_6"), IQuestCreateInstance
{
    private const string Oldwoman6Item1 = "ITEM_QNO_RM_OLDWOMAN_7_01";
    private const string Oldwoman6Item3 = "ITEM_QNO_RM_OLDWOMAN_7_03";
    private const string Oldwoman6Npc = "NPC_RM_SLAVE2";
    private const string Oldwoman6Contents = "SN_CON_QNO_RM_OLDWOMAN_6";
    private const string Oldwoman6Full = "SN_TALK_QNO_RM_OLDWOMAN_6_36";

    /// <summary>The two answers of the instance page of a running quest (built on the stack in the binary).</summary>
    private static readonly string[] InstanceAnswers = ["SN_TALK_QNO_RM_OLDWOMAN_6_28", "SN_TALK_COMMON_DENY"];

    /// <summary>
    /// The RTTI namespace QNO_RM_OLDWOMAN_6 (g_dwQuestID 0xC826FC, g_InstanceWorld 0xC676A0):
    /// OnAfterActivated (0x8A1170, Q007), OnInstanceInvitaionAnswered (0x8A1050, Q011 party),
    /// OnLeaveWorld (0x8A2660, Q022 timer), OnSetupQuest (0x8A2D40, QUEST_ON_SETUP_INSTANCE),
    /// OnEnterWorld (0x8A2750, QUEST_ON_ENTER_WORLD_INSTANCE), OnPartyStatusChanged (sub_8D7270,
    /// QUEST_PARTY_LEAVE_BAN), OnDead (0x8A1290, QUEST_ON_DEAD_TELEPORT "MOB_QT_01_TAHOMET", "_12",
    /// 2, 1, 0) and OnUpdate (0x8A1940, <see cref="OnUpdate"/>).
    /// </summary>
    private sealed class HandlerNs() : QuestNamespace("QNO_RM_OLDWOMAN_6")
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
        public override GameEventHandler? NewOnPartyStatusChanged(Game game) => new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Ban);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnDead(Game game) =>
            new OnDeadTeleportHandler(game, this, "MOB_QT_01_TAHOMET", "SN_TALK_QNO_RM_OLDWOMAN_6_12", 2, true, false);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);
    }

    /// <summary>
    /// QNO_RM_OLDWOMAN_6::OnUpdate::Handle (0x8A1940; C138): QUEST_ON_UPDATE_INSTANCE's frame with
    /// other timers. {player}: 2 without one, in another world or before the layer is initialised.
    /// _ElapsedTime runs on (never reset); every timer is _ElapsedTime + n (step 1: 2 s after the
    /// spawn, 5 s per talk, 10 min at state 1) or grows by n (step 2: 5 min, 5 min, 10 s). Step 0: at
    /// 30 s step 1. Step 1 without the monster: QUEST_UPDATE_SPAWN_UNIQUE (TAHOMET; 9999 without its
    /// reference row, else 0). Step 1 state 0 is a chain of five talks (TAHOMET, player, TAHOMET,
    /// player, TAHOMET; the last one moves the state on); state 1 the monster active, step 2, every
    /// user: state 13 cleared, the time limit 20 only for status 1 or 7, "_34". Step 2 states 0 / 1
    /// send "_30" / "_31" to every user, state 2 TAHOMET says "_17", its AI stops (ActivateAI 0) and
    /// the users get the state 13; state 3 sends everyone out (the state before the leave) and closes
    /// the world. Step 3 at the timer: everyone out (the leave before the state), the world closed.
    /// The end check (from step 1 on): a user with no achievement count leaves when its quest is
    /// dropped (6), else it keeps the world open; when none kept it, every user whose quest is not
    /// dropped gets UIIT_MSG_QUEST_INS_CONDITION and is banned to the default world (slot 190), the
    /// world is closed and the handler unlinks itself. 0.
    /// </summary>
    /// <remarks>
    /// The monster's layer value keeps its game ID (the original its address). The 8-byte values the
    /// spawn writes (_TAHOMET, _EVENT_TIMER) get a 0 high DWORD (unwritten in the binary). State 1
/// needs the kept monster to be a character (CGObjChar::SetChangeObjActiveState). The talks
    /// go through the templates' MobTalk (ChattingByProxy).
    /// </remarks>
    private sealed class OnUpdate(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
    {
        private const string Mob = "MOB_QT_01_TAHOMET";
        private const string Unique = "TAHOMET";

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc || !Ns.InInstanceWorld(pc) || GetLayer(pc, "Initialized") == 0)
                return 2;
            uint dwStep = GetLayer(pc, "Step");
            uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
            SetLayer(pc, "ElapsedTime", dwElapsed);
            SetLayer(pc, "LastTime", Server.GetTick());
            if (dwStep == 0)
            {
                if (dwElapsed < 30000)
                    return 0;
                SetLayer(pc, "Step", 1);
                dwStep = 1;
            }
            else if (dwStep == 1)
            {
                if (GetLayer(pc, "UniqueSpawned") == 0)
                    return SpawnUnique(pc, dwElapsed);
                if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
                {
                    uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                    if (dwState == 0)
                    {
                        if (GetLayerObject(pc, Unique) is { } mob)
                            State0Talk(pc, mob, dwElapsed);
                    }
                    else if (dwState == 1)
                    {
                        if (GetLayerObject(pc, Unique) is CharacterObject mob)
                        {
                            mob.SetChangeObjActiveState();
                            SetLayer(pc, "EVENT_TIMER", dwElapsed + 600000);
                            SetLayer(pc, "Step", 2);
                            dwStep = 2;
                            SetLayer(pc, "CURRENT_EVENT_STATE", 0);
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 0);
                                if (user.GetQuestStatus(Ns.QuestID) == 1 || user.GetQuestStatus(Ns.QuestID) == 7)
                                    user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 20, 0);
                                user.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_6_34");
                            }
                        }
                    }
                }
            }
            else if (dwStep == 2)
            {
                uint dwTimer = GetLayer(pc, "EVENT_TIMER");
                if (dwElapsed >= dwTimer)
                {
                    uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                    switch (dwState)
                    {
                        case 0:
                            foreach (PlayerCharacter user in Users(pc))
                                user.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_6_30");
                            SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                            SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                            break;
                        case 1:
                            foreach (PlayerCharacter user in Users(pc))
                                user.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_6_31");
                            SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                            SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                            break;
                        case 2:
                            if (GetLayerObject(pc, Unique) is { } mob)
                            {
                                MobTalk(mob, "SN_TALK_QNO_RM_OLDWOMAN_6_17");
                                (mob as MonsterObject)?.ActivateAI(false);
                                SetLayer(pc, "EVENT_TIMER", dwTimer + 10000);
                                SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                                foreach (PlayerCharacter user in Users(pc))
                                    user.SetCharacterState(13, 1);
                            }
                            break;
                        case 3:
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 0);
                                user.LeaveWorldReq(Game);
                            }
                            CloseInstanceWorld(pc);
                            break;
                    }
                }
            }
            else if (dwStep == 3)
            {
                if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
                {
                    foreach (PlayerCharacter user in Users(pc))
                    {
                        user.LeaveWorldReq(Game);
                        user.SetCharacterState(13, 0);
                    }
                    CloseInstanceWorld(pc);
                }
            }
            if (dwStep < 1)
                return 0;
            bool bKeep = false;
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                    continue;
                if (byStatus == 6)
                    user.LeaveWorldReq(Game);
                else
                    bKeep = true;
            }
            if (bKeep)
                return 0;
            foreach (PlayerCharacter user in Users(pc))
            {
                if (user.GetQuestStatus(Ns.QuestID) == 6)
                    continue;
                user.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
                user.BanToDefaultWorld(Game, 0);
            }
            CloseInstanceWorld(pc);
            Unlink();
            return 0;
        }

        /// <summary>QUEST_UPDATE_SPAWN_UNIQUE with the timer _ElapsedTime + 2 s (QNO_RM_OLDWOMAN_6_EVENT_TIMER).</summary>
        private int SpawnUnique(PlayerCharacter pc, uint dwElapsed)
        {
            NavPlace place = default;
            place.Region = pc.Place.Region;
            place.Position = pc.Place.Position;
            float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
            float fRadius = (float)(RandUnit() * 80.0 + 20.0);
            if (Game.RefData.FindRefObjByCodeName(Mob) is not { } refObj)
                return 9999;
            uint dwAI = Server.GetAIOfCodeName(Mob, 0);
            NpcObject? monster = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                                     (ushort)(int)fAngle, fRadius, null, 0);
            if (monster == null)
                return 0;
            if (Ns.NewOnDead(Game) is { } dead)
                monster.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
            SetLayer64(pc, Unique, monster.GameID);
            SetLayer(pc, "UniqueSpawned", 1);
            SetLayer64(pc, "EVENT_TIMER", dwElapsed + 2000);
            foreach (PlayerCharacter user in Users(pc))
            {
                if (Ns.InInstanceWorld(user))
                    user.SetCharacterState(13, 1);
            }
            return 0;
        }

        /// <summary>Step 1 state 0: the talk chain by _CURRENT_EVENT_STATE2 (the fifth talk moves the state on); the timer _ElapsedTime + 5 s. Another state 2 asserts.</summary>
        private void State0Talk(PlayerCharacter pc, GameObject mob, uint dwElapsed)
        {
            uint dwState2 = GetLayer(pc, "CURRENT_EVENT_STATE2");
            switch (dwState2)
            {
                case 0: MobTalk(mob, "SN_TALK_QNO_RM_OLDWOMAN_6_25"); break;
                case 1: MobTalk(pc, "SN_TALK_QNO_RM_OLDWOMAN_6_08"); break;
                case 2: MobTalk(mob, "SN_TALK_QNO_RM_OLDWOMAN_6_09"); break;
                case 3: MobTalk(pc, "SN_TALK_QNO_RM_OLDWOMAN_6_10"); break;
                case 4: MobTalk(mob, "SN_TALK_QNO_RM_OLDWOMAN_6_11"); break;
                default:
                    Diagnostics.AssertFail("QNO_RM_OLDWOMAN_6::OnUpdate: state2 " + dwState2);
                    return;
            }
            SetLayer(pc, "CURRENT_EVENT_STATE2", dwState2 + 1);
            if (dwState2 == 4)
                SetLayer(pc, "CURRENT_EVENT_STATE", GetLayer(pc, "CURRENT_EVENT_STATE") + 1);
            SetLayer(pc, "EVENT_TIMER", dwElapsed + 5000);
        }
    }

    private readonly HandlerNs _ns = new();

    /// <summary>
    /// vf55 (0x8A30A0): the stores in the binary's order; without the instance world (or one that is
    /// not of type 1) 0 before the handler and the missions. The kill mission (MOB_QT_01_TAHOMET,
    /// +149 1) and the gather mission (kind 4: one _7_03 at the NPC); the reward (slot 95 with 1).
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
        {
            Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_6::SetupConfig: no set-up blocks");
            return 0;
        }
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_RM_OLDWOMAN_5");
        cond.Flags |= 1;
        cond.PartyLevel = 20;
        cond.MinLevel = 10;
        cond.Flags |= 0x10000;
        DivideType = 1;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = Oldwoman6Npc;
        By56C = 1;
        RefGameWorld? world = game.RefData.FindGameWorldByCodeName("INS_QNO_RM_OLDWOMAN_6");
        if (world == null || world.Type != 1)
            return 0;
        Value570 = unchecked((ushort)world.ID);
        Value570Set = 1;
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupInstanceHandler(game, _ns), HandlerLinks);
        _ns.InstanceWorldID = unchecked((ushort)world.ID);
        _ns.InstanceRegionID = 1;
        Npcs2.Add(Oldwoman6Npc);
        RewardChoices = 2;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = Oldwoman6Contents,
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_01_TAHOMET";
        Missions.Add(kill);
        QuestMission4 gather = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 1,
            Contents = Oldwoman6Contents,
        };
        gather.Dw19[0] = 1;
        gather.NpcCodeName = Oldwoman6Npc;
        gather.Items[0] = Oldwoman6Item3;
        gather.Dw19[1] = 1;
        gather.Dw6D = 0;
        Missions.Add(gather);
        TalkMenuTitle = "SN_NPC_RM_SLAVE2_QS";
        TalkProgress = "SN_TALK_QNO_RM_OLDWOMAN_6_01";
        TalkAccept = "SN_TALK_QNO_RM_OLDWOMAN_6_03";
        TalkNoReward = "SN_TALK_QNO_RM_OLDWOMAN_6_04";
        TalkCannot = "SN_TALK_QNO_RM_OLDWOMAN_6_07";
        TalkFail = "SN_TALK_QNO_RM_OLDWOMAN_6_27";
        TalkReward = "SN_TALK_QNO_RM_OLDWOMAN_6_19";
        ChatComplete = "SN_TALK_QNO_RM_OLDWOMAN_6_21";
        TalkParty = "SN_TALK_QNO_RM_OLDWOMAN_6_06";
        return LoadReward(game, ID, 1) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 24 (vf24 0x8A3480; the player, event, kind, the monster) in a party: every kill mission's
    /// handler checks the kill; a counted one marks the missions (100), saves, completes the quest
    /// (slot 69 with bNoMission 1), updates the mission result 4 and, while the player holds _7_03,
    /// turns it into _7_01 (a failed AddItem_EXT asserts).
    /// </summary>
    /// <remarks>0 without quest data or party; the original returns the handler vector's address (1 here).</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        pc.SetEventResultInfo(ID, 0, 0);
        if (CheckParty(game, pc) == 0)
            return 0;
        for (int nMission = 0; nMission < MissionHandlerList.Count; ++nMission)
        {
            if (Missions[nMission].Kind != QuestMissionKind.KillMonster)
                continue;
            QuestMission mission = Missions[nMission];
            if (MissionHandlerList[nMission].OnEvent(game, mission, obj, nEvent, nKind, other) == 0)
                continue;
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 1, null, 0);
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
            if (QuestScriptUtil.InquireItem(game, pc, Oldwoman6Item3, 2, -1) != 0)
            {
                QuestTemplates.RemoveItems(game, pc, Oldwoman6Item3);
                pc.AddItemExt(game, 0, Oldwoman6Item1, 1, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    Diagnostics.AssertFail("CQNO_RM_OLDWOMAN_6::OnEvent04: AddItem_EXT " + wResult);
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 22 (vf22 0x8A3690; the NPC, event, the answer kind, the player). One NPC (handler 0).
    /// Kind 0: the progress page 1 (status 4); in progress without a reward the instance page 1
    /// ("_07", or "_02" once entered: the menu flag), with a reward the reward window (page 3) or
    /// "_27"; status 2 the reward window. Kind 2: status 4 page 1 accepts (the kind-4 items given,
    /// the quest started with the game day, "_24"); else by page: 1 the instance entry of the party
    /// leader (slot 104), 2 the gather items (the game day, the deliver chat), 3 the pay (the items
    /// _7_01 deleted one at a time), 4 / 10 the kind-8 items, 20 the page 10 "_18".
    /// </summary>
    /// <remarks>
    /// The original writes through the quest data read at the start without a test (the running
    /// path, page 2): 0 here without it. The paths the binary leaves without a call return 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0 || other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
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
                    return 0;
                uint dwResponse = menu.Response;
                menu.Page = 2;
                if (dwResponse != 5)
                    return QuestScriptUtil.ShowMenu(pc, this, TalkNoReward, 0, 1, handler);
                byte byKinds = GetMissionKinds(pc);
                if ((byKinds & 2) != 0 && GiveMissionItems(game, pc, NpcHandlers01[0], byKinds) == 2)
                    return 2;
                if (pc.PrepareQuestData(game, ID) == 1)
                {
                    StartQuest(game, pc);
                    QuestScriptUtil.ShowMenu(pc, this, TalkAccept, 0, 1, handler);
                    if (pc.GetQuestData(ID) is { } added)
                    {
                        new BasicQuestData(added.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                        pc.SaveQuestNow(game, ID);
                    }
                }
                return pc.SendQuestEventMessage("SN_TALK_QNO_RM_OLDWOMAN_6_24") ? 1 : 0;
            }
            bool bPaid = false;
            switch (menu.Page)
            {
                case 0:
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                    break;
                case 1:
                {
                    if (menu.Response != 5)
                    {
                        menu.Page = 0;
                        return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_OLDWOMAN_6_05", 0, 1, handler);
                    }
                    string text = "SN_TALK_QNO_RM_OLDWOMAN_6_26";
                    if (pc.Party is { } party)
                    {
                        if (GetStartState(game, pc, 1) == 5)
                        {
                            text = "SN_TALK_QNO_RM_OLDWOMAN_6_35";
                        }
                        else if (party.MasterJID == pc.JID)
                        {
                            if (CheckParty(game, pc) != 0)
                            {
                                pc.TerminateMenu(game);
                                TryCreateInstance(game, pc);
                                menu.Flag = 1;
                                return 0;
                            }
                            text = "SN_TALK_QNO_RM_OLDWOMAN_6_06";
                        }
                    }
                    menu.Page = 0;
                    return QuestScriptUtil.ShowMenu(pc, this, text, 0, 1, handler);
                }
                case 2:
                {
                    if (pc.GetQuestData(ID) is not { } dayEntry)
                        return 0;
                    new BasicQuestData(dayEntry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
                    pc.SaveQuestNow(game, ID);
                    pc.SendQuestEventMessage(ChatDeliver);
                    pc.TerminateMenu(game);
                    UpdateSpots(game, pc, obj);
                    break;
                }
                case 3:
                {
                    if (pc.GetQuestData(ID) is not { } payEntry)
                    {
                        game.Quests.Server.Log(0x2000000, $"fail pay quest. because don`t have QuestData : {CodeName}[{ID}] - >{pc.Name}");
                        break;
                    }
                    new BasicQuestData(payEntry.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (PayQuest(game, pc, obj, 1) == 0)
                    {
                        game.Quests.Server.Log(0x2000000, $"fail pay quest : {CodeName}[{ID}] -> {pc.Name}");
                        break;
                    }
                    // the stacks of _7_01 deleted one item at a time (DelItem_EXT count 1)
                    while (QuestScriptUtil.InquireItem(game, pc, Oldwoman6Item1, 1, -1) != 0)
                    {
                        int nSlot = QuestScriptUtil.InquireItem(game, pc, Oldwoman6Item1, 0, -1);
                        if (QuestScriptUtil.DeleteItem(game, pc, nSlot, 1, 0) != 1)
                            break;
                    }
                    bPaid = true;
                    break;
                }
                case 4:
                    pc.TerminateMenu(game);
                    TryCreateInstance(game, pc);
                    goto case 10;   // the kind-8 items as page 10
                case 10:
                    if (GiveMissionItems(game, pc, NpcHandlers01[0], 8) == 2)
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
                    menu.Page = 10;
                    return QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_RM_OLDWOMAN_6_18", 0, 1, handler);
            }
            pc.TerminateMenu(game);
            if (bPaid && Dw48C != 0)
                pc.SendQuestEventMessage("SN_TALK_COMMON_END");
            return UpdateSpots(game, pc, obj);
        }
        if (nKind != 0)
            return 0;
        if (pc.GetQuestStatus(ID) == 4)
        {
            menu.Page = 1;
            return QuestScriptUtil.ShowMenu(pc, this, TalkProgress, 1, 2, handler);
        }
        if (QuestScriptUtil.IsInProgress(pc, ID))
        {
            if (HasReward(game, pc) == 0)
            {
                bool bFirst = menu.Flag == 0;
                menu.Page = 1;
                return QuestScriptUtil.ShowMenu(pc, ID,
                    bFirst ? "SN_TALK_QNO_RM_OLDWOMAN_6_07" : "SN_TALK_QNO_RM_OLDWOMAN_6_02", InstanceAnswers, 2, handler);
            }
            if (pc.GetQuestData(ID) is not { } entry)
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
            return QuestScriptUtil.ShowMenu(pc, this, TalkFail, 0, 1, handler);
        }
        if (pc.GetQuestStatus(ID) != 2)
            return 0;
        menu.Page = 3;
        return pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
    }

    /// <summary>Slot 103 (vf103 0x8A3E40): QuestScript::CreatePartyInstance, 22 minutes; the members' quest data first. 1 when the request was sent.</summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1320000, Oldwoman6Full, Oldwoman6Item3, true) ? 1 : 0;

    /// <summary>
    /// Slot 104 (vf104 0x8A4110): a running quest of the leader of a shared party in the world 1 that
    /// is not teleporting creates the instance (slot 103). 0.
    /// </summary>
    private int TryCreateInstance(Game game, PlayerCharacter pc)
    {
        if (pc.GetQuestData(ID) == null || !QuestScriptUtil.IsInProgress(pc, ID) || pc.TeleportState != 0)
            return 0;
        if (pc.WorldID != 1 || IsInSharedParty(game, pc) == 0)
            return 0;
        if (pc.Party is { } party && party.MasterJID == pc.JID)
            CreateInstance(game, pc);
        return 0;
    }

    /// <summary>
    /// Slot 23 (vf23 0x8A4260; event 5, the player in the fourth argument): without quest data
    /// CBasicQuest's slot (its result); else the game day into By09, saved, CBasicQuest's slot, the
    /// menu page 0.
    /// </summary>
    /// <remarks>The original returns the menu context's address after the page (1 here).</remarks>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (other is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return base.OnEvent05(game, obj, nEvent, nKind, other);
        new BasicQuestData(entry.Data).By09 = unchecked((byte)game.Quests.Server.GetGameDay());
        pc.SaveQuestNow(game, ID);
        base.OnEvent05(game, obj, nEvent, nKind, other);
        pc.Menu.Page = 0;
        return 1;
    }

    /// <summary>
    /// Slot 29 (vf29 0x8A42F0, event 8; group Q069 with CQNO_CA_THIEF_2's 0x8C59A0): the quest data
    /// reset (W0C 0, Started 0, mission mask 0xFF, reward key 0), saved, the quest dropped (slot 63
    /// with 1); when ready the spots, the items _7_01 removed and one repeat given back.
    /// </summary>
    /// <remarks>
    /// The original does not test the quest data (0 here without it) and returns the condition
    /// block's address when ready (1 here); slot 63's result when not ready.
    /// </remarks>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 0;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
        pc.SaveQuestNow(game, ID);
        int nResult = DropQuest(game, pc, 1);
        if (Ready == 0)
            return nResult;
        UpdateSpots(game, pc, null);
        QuestTemplates.RemoveItems(game, pc, Oldwoman6Item1);
        if (Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
            ++cond.RepeatLeft;
        return 1;
    }

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value. NULL player: 0.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;
}
