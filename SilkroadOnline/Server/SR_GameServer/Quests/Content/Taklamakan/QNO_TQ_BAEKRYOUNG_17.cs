using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Objects.Player;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Quests.Content.Templates;
using JmxVsro.GameServer.Quests.Scripting;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;
using System.Numerics;

namespace JmxVsro.GameServer.Quests.Content.Taklamakan;

/// <summary>
/// CQNO_TQ_BAEKRYOUNG_17 (QNO_TQ_BAEKRYOUNG_16.cpp, C128 / C140 porter; object
/// g_QNO_TQ_BAEKRYOUNG_17, dynamic initializer sub_8EF710, template Q001): after QNO_TQ_BAEKRYOUNG_16
/// (level 90, party level 100) at NPC_CH_MOONSHADOW: a party dungeon over the three instance worlds
/// INS_QNO_TQ_BAEKRYEONG_17_1 .. 3 (23 minutes) with the uniques MOB_QT_TQ_FLAMEMASTER,
/// MOB_QT_TQ_BLACKSNAKE and MOB_QT_TQ_WHITESNAKE; one kill of the white snake (kind 2). The accept
/// gives ITEM_QNO_TQ_BAEKRYEONG_17_01, the kill turns it into _17_02, the pay takes _17_02 and gives
/// a ring. Its script handlers are the namespace QNO_TQ_BAEKRYOUNG_17.
/// </summary>
public sealed class QNO_TQ_BAEKRYOUNG_17() : BasicQuest("QNO_TQ_BAEKRYOUNG_17"), IQuestCreateInstance, IQuestEnterInstance
{
    private const string Baek17Item1 = "ITEM_QNO_TQ_BAEKRYEONG_17_01";
    private const string Baek17Item2 = "ITEM_QNO_TQ_BAEKRYEONG_17_02";

    /// <summary>The instance worlds of the quest (the binary's switch on the index).</summary>
    private static readonly string[] Baek17Worlds =
        ["INS_QNO_TQ_BAEKRYEONG_17_1", "INS_QNO_TQ_BAEKRYEONG_17_2", "INS_QNO_TQ_BAEKRYEONG_17_3"];

    private static readonly string[] Answer24 = ["SN_TALK_QNO_TQ_BAEKRYEONG_17_23"];

    /// <summary>The handlers of the RTTI namespace QNO_TQ_BAEKRYOUNG_17 (its global 0xC82748) and the world table.</summary>
    public HandlerNs Ns { get; } = new();

    /// <summary>
    /// The namespace QNO_TQ_BAEKRYOUNG_17 (QNO_TQ_BAEKRYOUNG_16.h): OnAfterActivated (0x8EC8D0,
    /// Q007), OnSetupQuest (0x8EF420), OnInstanceInvitaionAnswered (0x8EC790), OnEnterWorld
    /// (0x8EEC70), OnLeaveWorld (0x8EEBB0, holds the OnPartyStatusChanged), OnPartyStatusChanged
    /// (sub_8D7270, QUEST_PARTY_LEAVE_BAN), OnEventZoneEntered (ReturnConst_3), OnUpdate (0x8ED660)
    /// and the unique deaths OnDeadForFlameMaster / OnDeadForBlackSnake / OnDeadForWhiteSnake.
    /// </summary>
    /// <remarks>
    /// The quest's worlds are g_aBaekryoung17WorldLayer (0xD24594; BasicQuest.h): kept here, one per
    /// quest object, instead of the global.
    /// </remarks>
    public sealed class HandlerNs() : QuestNamespace("QNO_TQ_BAEKRYOUNG_17")
    {
        /// <summary>g_aBaekryoung17WorldLayer: the three world / layer pairs (all 1 before the set-up, sub_AD0840).</summary>
        public (ushort WorldID, ushort Layer)[] WorldLayers { get; } = [(1, 1), (1, 1), (1, 1)];

        /// <summary>The world of a dungeon stage (1 .. 3; entry stage - 1 of the table): 0 for another stage.</summary>
        public ushort StageWorld(byte byStage) =>
            byStage == 0 || byStage > WorldLayers.Length ? (ushort)0 : WorldLayers[byStage - 1].WorldID;

        /// <summary>The world is one of the three of the table.</summary>
        public bool IsQuestWorld(ushort wWorldID)
        {
            for (int i = 0; i < WorldLayers.Length; ++i)
            {
                if (wWorldID == WorldLayers[i].WorldID)
                    return true;
            }
            return false;
        }

        /// <inheritdoc/>
        public override GameEventHandler? NewOnAfterActivated(Game game) => new OnAfterActivatedHandler(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnPartyStatusChanged(Game game) =>
            new OnPartyStatusChangedHandler(game, this, QuestPartyLeave.Ban);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnInstanceInvitaionAnswered(Game game) => new OnInstanceInvitaionAnswered(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnEnterWorld(Game game) => new OnEnterWorld(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnLeaveWorld(Game game) => new OnLeaveWorld(game, this);

        /// <inheritdoc/>
        public override GameEventHandler? NewOnUpdate(Game game) => new OnUpdate(game, this);
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnInstanceInvitaionAnswered::vf01 (0x8EC790; Q011 with the stage world).
    /// {player, world / layer}: a player without quest data: 0; a world other than the stage's: 2;
    /// a shared party (slot 76, bits 1 and 2): 0; else UIIT_MSG_QUEST_INS_CONDITION and 3.
    /// </summary>
    /// <remarks>Without a player (the original dereferences NULL): 0, as without quest data.</remarks>
    private sealed class OnInstanceInvitaionAnswered(Game game, HandlerNs ns) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
            uint dwPos = arg.ReadUInt32(0x00010001);
            if (pc?.GetQuestData(Ns.QuestID) is not { } entry)
                return 0;
            if ((ushort)dwPos != ns.StageWorld(new BasicQuestData(entry.Data).Started))
                return 2;
            if (InSharedParty(pc))
                return 0;
            pc.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
            return 3;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnDeadForFlameMaster / OnDeadForBlackSnake::vf01 (0x8EC9F0 / 0x8ECC50;
    /// QUEST_B17_ON_DEAD_STAGE: one shape, diffed: the monster, the text and the object whose layer
    /// gets the step). {dead object, killer}: another monster than Mob: 0; without a killer 2. Else
    /// StepObj's layer gets _Step 1, the monster says Talk, _MobKillTime takes _ElapsedTime
    /// (_EVENT_TIMER is fetched and not used), _CurrentUnique and _DungeonStage go on, every user of
    /// the killer's instance world at status 1 / 7 gets the time limit cleared (slot 113 with 0, 0,
    /// 0), the two values are set again from themselves and the handler unlinks itself. 0.
    /// </summary>
    /// <remarks>
    /// The 8-byte _Step 1 gets the high DWORD 0. The re-store of _CurrentUnique / _DungeonStage from
    /// themselves changes nothing and is left out. Without the dead object: 0.
    /// </remarks>
    private sealed class OnDeadStage(Game game, QuestNamespace ns, string mob, string talk, bool bStepOnDead)
        : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? dead = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (dead == null || Engine.QuestServer.CompareText(dead.QuestCodeName, mob) != 0)
                return 0;
            if (killer == null)
                return 2;
            SetLayer64(bStepOnDead ? dead : killer, "Step", 1);
            MobTalk(dead, talk);
            SetLayer(killer, "MobKillTime", GetLayer(killer, "ElapsedTime"));
            SetLayer(killer, "CurrentUnique", GetLayer(killer, "CurrentUnique") + 1);
            SetLayer(killer, "DungeonStage", GetLayer(killer, "DungeonStage") + 1);
            foreach (PlayerCharacter user in Users(killer))
            {
                if (user.GetQuestStatus(Ns.QuestID) == 1 || user.GetQuestStatus(Ns.QuestID) == 7)
                    user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 0, 0);
            }
            Unlink();
            return 0;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnDeadForWhiteSnake::vf01 (0x8ECEB0; QUEST_ON_DEAD_FOR_GENERAL4's shape,
    /// written out). {dead object, killer}: another monster than MOB_QT_TQ_WHITESNAKE: 0; without a
    /// killer 2. Else the killer's layer gets _Step 3, the snake says "_14", the structure
    /// INS_QUEST_TELEPORT enters the world near it (a missing structure 9999; a failed entry kills it
    /// again, 9999). The teleport point: a target (kind 2) to region 25001 (860, 0, 1112) of world 1
    /// / layer 1. Every user of the killer's instance world with quest data that is in its stage's
    /// world clears the state 13, gets the kill (RaiseEvent quest, 4, 0, the snake) in a shared
    /// party when the quest is not closed (4), joins the teleport's set, gets the time limit cleared
    /// (slot 113 with 0, 1, 0) at status 8, 1 or 7. Then _MobKillTime 0, _DungeonStage on, the
    /// teleport attached (9999 on failure), _EVENT_TIMER _ElapsedTime + 60 s and the handler unlinks
    /// itself. 0.
    /// </summary>
    /// <remarks>
    /// Quest::CGameServer::CreateNPCByCodeName is not ported (see QuestTeleportDeadHandlerBase): the
    /// handler answers 9999 as the original does without the structure. Without the dead object: 0.
    /// </remarks>
    private sealed class OnDeadForWhiteSnake(Game game, HandlerNs ns) : QuestTeleportDeadHandlerBase(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            GameObject? dead = arg.ReadObject() as GameObject;
            GameObject? killer = arg.ReadObject() as GameObject;
            if (dead == null || Engine.QuestServer.CompareText(dead.QuestCodeName, "MOB_QT_TQ_WHITESNAKE") != 0)
                return 0;
            if (killer == null)
                return 2;
            SetLayer64(killer, "Step", 3);
            MobTalk(dead, "SN_TALK_QNO_TQ_BAEKRYEONG_17_14");
            if (EnterTeleport(dead, false) is not { } teleport)
                return 9999;
            SpawnInfo info = NewInfo(GamePoint.Place(0x10001, 25001, new Vector3(860.0f, 0.0f, 1112.0f)));
            foreach (PlayerCharacter user in Users(killer))
            {
                if (user.GetQuestData(Ns.QuestID) is not { } entry ||
                    user.WorldID != ns.StageWorld(new BasicQuestData(entry.Data).Started))
                    continue;
                user.SetCharacterState(13, 0);
                if (InSharedParty(user) && user.GetQuestStatus(Ns.QuestID) != 4)
                    user.RaiseEvent(Ns.QuestID, 4, 0, dead);
                info.Condition.IDs.Add(SpawnCondition.GetID64Low(user));
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                if (byStatus == 8 || byStatus == 1 || byStatus == 7)
                    user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 1, 0);
            }
            SetLayer(killer, "MobKillTime", 0);
            SetLayer(killer, "DungeonStage", GetLayer(killer, "DungeonStage") + 1);
            if (teleport.AttachCustomTeleport(info) == 0)
                return 9999;
            SetLayer(killer, "EVENT_TIMER", GetLayer(killer, "ElapsedTime") + 60000);
            Unlink();
            return 0;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnLeaveWorld::vf01 (0x8EEBB0; QUEST_ON_LEAVE_WORLD_TIMER_TQ with the table
    /// of the worlds). {player}: 2 when the player is in none of the three worlds (no unlink); else
    /// m_pTimer (the OnPartyStatusChanged) removed, the state 13 cleared, the handler unlinks itself:
    /// 0 at step 3, else 2.
    /// </summary>
    /// <remarks>Without a player (the original dereferences NULL): 2.</remarks>
    private sealed class OnLeaveWorld(Game game, HandlerNs ns) : QuestNsHandler(game, ns), IQuestTimerHolder
    {
        /// <inheritdoc/>
        public GameEventHandler? Timer { get; set; }

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (!ns.IsQuestWorld(pc.WorldID))
                return 2;
            if (Timer != null)
                Handlers?.RemoveHandler(Timer, true);
            pc.SetCharacterState(13, 0);
            uint dwStep = GetLayer(pc, "Step");
            Unlink();
            return dwStep == 3 ? 0 : 2;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnEnterWorld::vf01 (0x8EEC70; QUEST_ON_ENTER_WORLD_INSTANCE_TQ's shape with
    /// the stage world, written out). {player}: 2 without quest data or outside the stage's world. No
    /// place save. The first player of the layer (_Initialized 0) sets _CurrentUnique to the stage -
    /// 1, _Step, _DungeonStage, _UniqueSpawned, _ElapsedTime 0, _LastTime the tick, _MobKillTime,
    /// _TimeStage, _CinematicTime 0, marks the layer and gives the layer's handlers an OnUpdate (kind
    /// 0, event 19). Step 1 with the unique spawned sets the character state 13. Then this handler's
    /// table gets an OnLeaveWorld (kind 0, event 4) that holds a new OnPartyStatusChanged (kind 1,
    /// event 22), an OnAfterActivated (kind 1, event 23) and an OnEventZoneEntered (kind 1, event
    /// 25); the handler unlinks itself. 0 after the layer set-up, else 2.
    /// </summary>
    /// <remarks>
    /// The nine layer values' unwritten high DWORDs of the binary are 0 here; the _EVENT_TIMER fetch
    /// (not used) is left out. Without a player: 2.
    /// </remarks>
    private sealed class OnEnterWorld(Game game, HandlerNs ns) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            int nResult = 2;
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (pc.GetQuestData(Ns.QuestID) is not { } entry ||
                pc.WorldID != ns.StageWorld(new BasicQuestData(entry.Data).Started))
                return 2;
            if (GetLayer(pc, "Initialized") == 0)
            {
                byte byStarted = pc.GetQuestData(Ns.QuestID) is { } stage ? new BasicQuestData(stage.Data).Started : (byte)0;
                SetLayer64(pc, "CurrentUnique", unchecked((uint)(byStarted - 1)));
                SetLayer64(pc, "Step", 0);
                SetLayer64(pc, "DungeonStage", 0);
                SetLayer64(pc, "UniqueSpawned", 0);
                SetLayer64(pc, "ElapsedTime", 0);
                SetLayer64(pc, "LastTime", Server.GetTick());
                SetLayer64(pc, "MobKillTime", 0);
                SetLayer64(pc, "TimeStage", 0);
                SetLayer64(pc, "CinematicTime", 0);
                SetLayer(pc, "Initialized", 1);
                pc.WorldLayerEventHandlers?.AddHandler(GameEvents.KindBefore, GameEvents.LayerUpdate, new OnUpdate(Game, ns));
                nResult = 0;
            }
            if (GetLayer(pc, "Step") == 1 && GetLayer(pc, "UniqueSpawned") == 1)
                pc.SetCharacterState(13, 1);
            GameEventHandler? party = ns.NewOnPartyStatusChanged(Game);
            OnLeaveWorld leave = new(Game, ns) { Timer = party };
            if (Handlers is { } handlers)
            {
                handlers.AddHandler(GameEvents.KindBefore, GameEvents.LeaveWorld, leave);
                if (party != null)
                    handlers.AddHandler(GameEvents.KindNotify, GameEvents.PartyMember, party);
                if (ns.NewOnAfterActivated(Game) is { } activated)
                    handlers.AddHandler(GameEvents.KindNotify, GameEvents.EnterGame, activated);
                if (ns.NewOnEventZoneEntered(Game) is { } zone)
                    handlers.AddHandler(GameEvents.KindNotify, 25, zone);
            }
            Unlink();
            return nResult;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnSetupQuest::vf01 (0x8EF420; QUEST_ON_SETUP_INSTANCE with a stage test).
    /// {player, quest ID}: the quest's ID looked up once; another quest, a player without quest data,
    /// without handlers or with m_bStarted 0: 2. Else the player's handlers get an OnEnterWorld (kind
    /// 0, event 3) and an OnInstanceInvitaionAnswered (kind 1, event 24). 0.
    /// </summary>
    private sealed class OnSetupQuest(Game game, HandlerNs ns) : QuestNsHandler(game, ns)
    {
        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            PlayerCharacter? pc = arg.ReadObject() as PlayerCharacter;
            uint dwQuestID = arg.ReadUInt32();
            if (Ns.LookUpQuestID(Server) != dwQuestID)
                return 2;
            if (pc?.GetQuestData(Ns.QuestID) is not { } entry)
                return 2;
            if (pc.EventHandlers is not { } handlers || new BasicQuestData(entry.Data).Started == 0)
                return 2;
            handlers.AddHandler(GameEvents.KindBefore, GameEvents.EnterWorld, new OnEnterWorld(Game, ns));
            handlers.AddHandler(GameEvents.KindNotify, 24, new OnInstanceInvitaionAnswered(Game, ns));
            return 0;
        }
    }

    /// <summary>
    /// QNO_TQ_BAEKRYOUNG_17::OnUpdate::vf01 (0x8ED660; QUEST_ON_UPDATE_TQ's shape for three uniques
    /// over three worlds). {player}: 2 without one, in none of the three worlds or before the layer
    /// set-up. Every call adds the ticks since _LastTime to _ElapsedTime.
    /// Step 0: 30 s after _MobKillTime (0 at the start of a world): step 1, not spawned.
    /// Step 1 without the unique: the unique of _CurrentUnique (another: assert, 9999; no reference
    /// row: 9999) spawned near the player (a random angle in radians truncated to a WORD, radius 90
    /// .. 100); a failed spawn asserts, 0. It gets its OnDeadFor&lt;unique&gt; (kind 0, event 2), is
    /// kept as _TOMBGENERAL, spawned 1, _CinematicTime 2000; every user in the stage's world of the
    /// PLAYER's quest data gets the state 13 (no quest data: assert, 2). 0.
    /// Step 1 after a kill (_CurrentUnique and _MobKillTime set): 60 s after the kill the party of
    /// the player goes to the next world (the player's stage entry of the table; 23 / 33 min after
    /// the flame master / black snake; m_b4 6, m_b12 / m_b13 1, empty 60 s, m_b24 26): a dead member
    /// (slot 62 = 2) leaves; a member with an achievement count or the item
    /// ITEM_QNO_TQ_BAEKRYEONG_17_01 in the player's world gets its stage + 1 (saved) and joins.
    /// Without quest data: assert, 2; without a party: 2. Else 0.
    /// Step 1 at _CinematicTime: state 0 the unique (when kept) says "_07" / "_10" / "_13", the state
    /// goes on, _CinematicTime +5 s; state 1 the unique becomes active (slot 125), _EVENT_TIMER 20 min
    /// (the white snake) or 10 min, step 2, state 0, every user clears the state 13, gets the time
    /// limit 30 / 20 (status 1 / 7) and "_21".
    /// Step 2 at _EVENT_TIMER (by _TimeStage): 0 / 1 every user gets "_19" / "_20", the timer +5 min;
    /// 2 the unique (when kept) says "_09" / "_12" / "_15", its AI starts, the timer +10 s, the users
    /// get the state 13 and UIIT_MSG_QUEST_INS_CONDITION; 3 every user clears the state 13 and
    /// leaves, the world is closed.
    /// Step 3 (the white snake dead) at _EVENT_TIMER: every user leaves and clears the state 13, the
    /// world is closed.
    /// Then from step 1 on the end check of QUEST_ON_UPDATE_TQ (the unique's "_09" / "_12" / "_15";
    /// _PartyDeadState).
    /// </summary>
    /// <remarks>
    /// _TOMBGENERAL keeps the unique's game ID (the original its address; an 8-byte value with an
    /// unwritten high DWORD, 0 here). The unique talks are QUEST_MOB_TALK (not ported, noted).
    /// ActivateAI(0) of step 2 is called on a monster object only, SetChangeObjActiveState (slot 125) of
    /// step 1 on a character object only. The player's GetPosInfo of the
    /// party move (asked, not used) is left out.
    /// </remarks>
    private sealed class OnUpdate(Game game, HandlerNs ns) : QuestNsHandler(game, ns)
    {
        /// <summary>QUEST_B17_UNIQUE_TALK: a text of the unique by _CurrentUnique (0 .. 2; another: no talk).</summary>
        private static void UniqueTalk(GameObject? obj, uint dwUnique, string t0, string t1, string t2)
        {
            switch (dwUnique)
            {
                case 0: MobTalk(obj, t0); break;
                case 1: MobTalk(obj, t1); break;
                case 2: MobTalk(obj, t2); break;
            }
        }

        /// <inheritdoc/>
        public override int Handle(GameEventArg arg)
        {
            if (arg.ReadObject() is not PlayerCharacter pc)
                return 2;
            if (!ns.IsQuestWorld(pc.WorldID))
                return 2;
            if (GetLayer(pc, "Initialized") == 0)
                return 2;
            uint dwStep = GetLayer(pc, "Step");
            uint dwUnique = GetLayer(pc, "CurrentUnique");
            uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
            SetLayer(pc, "ElapsedTime", dwElapsed);
            SetLayer(pc, "LastTime", Server.GetTick());
            uint dwKillTime = GetLayer(pc, "MobKillTime");
            if (dwStep == 0)
            {
                if (dwElapsed >= dwKillTime + 30000)
                {
                    SetLayer(pc, "Step", 1);
                    SetLayer(pc, "UniqueSpawned", 0);
                }
            }
            else if (dwStep == 1)
            {
                if (GetLayer(pc, "UniqueSpawned") == 0)
                    return SpawnUnique(pc, dwUnique);
                if (dwUnique != 0 && dwKillTime != 0)
                {
                    if (dwElapsed > dwKillTime + 60000)
                        return MoveParty(pc, dwUnique);
                    return 0;
                }
                uint dwCinematic = GetLayer(pc, "CinematicTime");
                if (dwElapsed >= dwCinematic)
                {
                    uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                    if (dwState == 0)
                    {
                        if (GetLayerObject(pc, "TOMBGENERAL") is { } mob)
                        {
                            UniqueTalk(mob, dwUnique, "SN_TALK_QNO_TQ_BAEKRYEONG_17_07", "SN_TALK_QNO_TQ_BAEKRYEONG_17_10",
                                       "SN_TALK_QNO_TQ_BAEKRYEONG_17_13");
                            SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                            SetLayer(pc, "CinematicTime", dwElapsed + 5000);
                        }
                    }
                    else if (dwState == 1)
                    {
                        if (dwCinematic > dwElapsed)
                            return 0;
                        if (GetLayerObject(pc, "TOMBGENERAL") is { } mob)
                        {
                            (mob as CharacterObject)?.SetChangeObjActiveState();
                            SetLayer(pc, "EVENT_TIMER", dwElapsed + (dwUnique == 2 ? 1200000u : 600000u));
                            SetLayer(pc, "Step", 2);
                            SetLayer(pc, "CURRENT_EVENT_STATE", 0);
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 0);
                                if (user.GetQuestStatus(Ns.QuestID) == 1 || user.GetQuestStatus(Ns.QuestID) == 7)
                                    user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, dwUnique == 2 ? 30u : 20u, 0);
                                user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_17_21");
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
                    uint dwTimeStage = GetLayer(pc, "TimeStage");
                    switch (dwTimeStage)
                    {
                        case 0:
                            foreach (PlayerCharacter user in Users(pc))
                                user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_17_19");
                            SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                            SetLayer(pc, "TimeStage", dwTimeStage + 1);
                            break;
                        case 1:
                            foreach (PlayerCharacter user in Users(pc))
                                user.SendQuestEventMessage("SN_TALK_QNO_TQ_BAEKRYEONG_17_20");
                            SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                            SetLayer(pc, "TimeStage", dwTimeStage + 1);
                            break;
                        case 2:
                        {
                            if (GetLayerObject(pc, "TOMBGENERAL") is not { } mob)
                                break;
                            UniqueTalk(mob, dwUnique, "SN_TALK_QNO_TQ_BAEKRYEONG_17_09", "SN_TALK_QNO_TQ_BAEKRYEONG_17_12",
                                       "SN_TALK_QNO_TQ_BAEKRYEONG_17_15");
                            (mob as MonsterObject)?.ActivateAI(false);
                            SetLayer(pc, "EVENT_TIMER", dwTimer + 10000);
                            SetLayer(pc, "TimeStage", dwTimeStage + 1);
                            foreach (PlayerCharacter user in Users(pc))
                            {
                                user.SetCharacterState(13, 1);
                                user.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
                            }
                            break;
                        }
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
            if (GetLayer(pc, "Step") == 0)
                return 0;
            return EndCheck(pc);
        }

        /// <summary>Step 1 without the unique (see the class summary).</summary>
        private int SpawnUnique(PlayerCharacter pc, uint dwUnique)
        {
            NavPlace place = default;
            place.Region = pc.Place.Region;
            place.Position = pc.Place.Position;
            float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
            float fRadius = (float)(RandUnit() * 10.0 + 90.0);
            string mobCode;
            switch (dwUnique)
            {
                case 0: mobCode = "MOB_QT_TQ_FLAMEMASTER"; break;
                case 1: mobCode = "MOB_QT_TQ_BLACKSNAKE"; break;
                case 2: mobCode = "MOB_QT_TQ_WHITESNAKE"; break;
                default:
                    Diagnostics.AssertFail("QNO_TQ_BAEKRYOUNG_17::OnUpdate: CurrentUnique");
                    return 9999;
            }
            if (Game.RefData.FindRefObjByCodeName(mobCode) is not { } refObj)
                return 9999;
            uint dwAI = Server.GetAIOfCodeName(mobCode, 0);
            NpcObject? mob = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                                 (ushort)(int)fAngle, fRadius, null, 0);
            if (mob == null)
            {
                Diagnostics.AssertFail("QNO_TQ_BAEKRYOUNG_17::OnUpdate: SpawnMonster " + mobCode);
                return 0;
            }
            GameEventHandler dead = dwUnique switch
            {
                0 => new OnDeadStage(Game, Ns, "MOB_QT_TQ_FLAMEMASTER", "SN_TALK_QNO_TQ_BAEKRYEONG_17_08", false),
                1 => new OnDeadStage(Game, Ns, "MOB_QT_TQ_BLACKSNAKE", "SN_TALK_QNO_TQ_BAEKRYEONG_17_11", true),
                _ => new OnDeadForWhiteSnake(Game, ns),
            };
            mob.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
            SetLayer64(pc, "TOMBGENERAL", mob.GameID);
            SetLayer(pc, "UniqueSpawned", 1);
            SetLayer(pc, "CinematicTime", 2000);
            foreach (PlayerCharacter user in Users(pc))
            {
                if (pc.GetQuestData(Ns.QuestID) is not { } entry)
                {
                    Diagnostics.AssertFail("QNO_TQ_BAEKRYOUNG_17::OnUpdate: no quest data");
                    return 2;
                }
                if (user.WorldID == ns.StageWorld(new BasicQuestData(entry.Data).Started))
                    user.SetCharacterState(13, 1);
            }
            return 0;
        }

        /// <summary>Step 1, 60 s after a kill: the party moved to the next world (see the class summary).</summary>
        private int MoveParty(PlayerCharacter pc, uint dwUnique)
        {
            if (pc.GetQuestData(Ns.QuestID) is not { } entry)
            {
                Diagnostics.AssertFail("QNO_TQ_BAEKRYOUNG_17::OnUpdate: no quest data");
                return 2;
            }
            uint dwDuration = 0;
            if (dwUnique == 1)
                dwDuration = 1380000;
            else if (dwUnique == 2)
                dwDuration = 1980000;
            byte byStage = new BasicQuestData(entry.Data).Started;
            if (byStage == 0 || byStage >= ns.WorldLayers.Length || byStage != dwUnique)
                return 0;
            QuestWorldRequest request = new()
            {
                WorldID = ns.WorldLayers[byStage].WorldID,
                Layer = ns.WorldLayers[byStage].Layer,
            };
            request.Param.Dw0 = pc.JID;
            request.Param.B4 = 6;
            request.Param.Dw8 = 0;
            request.Param.B12 = 1;
            request.Param.B13 = 1;
            request.Param.Duration = dwDuration;
            request.Param.EmptyRemainTime = 60000;
            request.Param.B24 = 26;
            if (pc.Party?.GetInfo() is not { } info)
                return 2;
            foreach (uint dwJID in info.MemberIDs)
            {
                if (Server.FindPCByJID(dwJID) is not { } member)
                    continue;
                if (member.LifeState == 2)
                    member.LeaveWorldReq(Game);
                if (member.GetQuestAchievementCount(Ns.QuestID) == 0 &&
                    QuestScriptUtil.InquireItem(Game, member, Baek17Item1, 2, -1) == 0)
                    continue;
                if (pc.WorldID != member.WorldID)
                    continue;
                if (member.GetQuestData(Ns.QuestID) is { } memberEntry)
                {
                    BasicQuestData memberData = new(memberEntry.Data);
                    if (memberData.Started == byStage)
                    {
                        ++memberData.Started;
                        member.SaveQuestNow(Game, Ns.QuestID);
                    }
                }
                request.Param.Params.Add(dwJID);
            }
            Server.CreateInstanceWorld(request);
            return 0;
        }

        /// <summary>The end check of QUEST_ON_UPDATE_TQ (from step 1 on; see the class summary).</summary>
        private int EndCheck(PlayerCharacter pc)
        {
            uint dwDeadState = GetLayer(pc, "PartyDeadState");
            bool bKept = false;
            bool bAllDead = true;
            foreach (PlayerCharacter user in Users(pc))
            {
                byte byStatus = user.GetQuestStatus(Ns.QuestID);
                ushort wCount = user.GetQuestAchievementCount(Ns.QuestID);
                if (user.LifeState != 2 && user.LifeState != 3)
                {
                    if (dwDeadState == 2)
                    {
                        dwDeadState = 1;
                        SetLayer(pc, "PartyDeadState", 1);
                    }
                    bAllDead = false;
                }
                if (wCount == 0)
                {
                    if (byStatus == 6)
                        user.LeaveWorldReq(Game);
                    else
                        bKept = true;
                }
            }
            if (bAllDead && dwDeadState != 2)
            {
                if (GetLayerObject(pc, "TOMBGENERAL") is not { } mob)
                    return 2;
                UniqueTalk(mob, GetLayer(pc, "CurrentUnique"), "SN_TALK_QNO_TQ_BAEKRYEONG_17_09",
                           "SN_TALK_QNO_TQ_BAEKRYEONG_17_12", "SN_TALK_QNO_TQ_BAEKRYEONG_17_15");
                SetLayer(pc, "PartyDeadState", 2);
            }
            if (bKept)
                return 0;
            foreach (PlayerCharacter user in Users(pc))
            {
                if (user.GetQuestStatus(Ns.QuestID) != 6)
                {
                    user.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
                    user.BanToDefaultWorld(Game, 0);
                }
            }
            Unlink();
            return 0;
        }
    }

    /// <summary>ShowBaek17Menu: QuestScript::ShowMenu with the first answer (one) and handler 0.</summary>
    private int ShowBaek17Menu(PlayerCharacter pc, string? text) =>
        QuestScriptUtil.ShowMenu(pc, this, text, 0, 1, NpcHandlers01[0]);

    /// <summary>
    /// vf55 (0x8EF780). The stores in the binary's order. The three instance worlds are looked up: a
    /// missing one or one not of type 1 returns 0; each goes to the world table (layer 1), the first
    /// also to +0x570. Then the OnSetupQuest handler (global event 17), one kill mission
    /// (MOB_QT_TQ_WHITESNAKE, +149 1) and the texts; 1 when the reward loaded.
    /// </summary>
    public override int SetupConfig(Game game)
    {
        if (Condition is not { } cond || NpcList is not { } npcList)
            return HelpersTQA.NoSetupBlocks(CodeName);
        cond.Flags |= 2;
        AchievementLimit = 1;
        PreQuests.Add("QNO_TQ_BAEKRYOUNG_16");
        cond.Flags |= 1;
        cond.PartyLevel = 100;
        cond.MinLevel = 90;
        cond.Flags |= 0x10000;
        DivideType = 0;
        RetryAfterDrop = 1;
        cond.TimerKind = 2;
        npcList.Flags |= 1;
        npcList.Count = 1;
        npcList.Npcs[0] = "NPC_CH_MOONSHADOW";
        By56C = 1;
        for (int i = 0; i < Baek17Worlds.Length; ++i)
        {
            if (HelpersTQA.FindGameWorld(game, Baek17Worlds[i]) is not { Type: 1 } world)
                return 0;
            Ns.WorldLayers[i] = (unchecked((ushort)world.ID), 1);
            if (i == 0)
            {
                Value570 = unchecked((ushort)world.ID);
                Value570Set = 1;
            }
        }
        game.Worlds.GlobalEventHandlers.AddBeforeHandler(17, new OnSetupQuest(game, Ns), HandlerLinks);
        Npcs2.Add("NPC_CH_MOONSHADOW");
        RewardChoices = 1;
        QuestMission2 kill = new()
        {
            Server = game.Quests.Server,
            QuestID = ID,
            Index = 0,
            Contents = "SN_CON_QNO_TQ_BAEKRYOUNG_17_01",
            MonsterCount = 1,
            Dw149 = 1,
        };
        kill.Monsters[0] = "MOB_QT_TQ_WHITESNAKE";
        Missions.Add(kill);
        TalkMenuTitle = "SN_NPC_CH_MOONSHADOW_QS";
        TalkProgress = "SN_TALK_QNO_TQ_BAEKRYEONG_17_01";
        TalkAccept = "SN_TALK_QNO_TQ_BAEKRYEONG_17_02";
        TalkNoReward = "SN_TALK_QNO_TQ_BAEKRYEONG_17_03";
        TalkCannot = "SN_TALK_QNO_TQ_BAEKRYEONG_17_04";
        TalkFail = "SN_TALK_QNO_TQ_BAEKRYEONG_17_05";
        TalkReward = "SN_TALK_QNO_TQ_BAEKRYEONG_17_06";
        ChatComplete = "SN_TALK_QNO_TQ_BAEKRYEONG_17_16";
        TalkParty = "SN_TALK_QNO_TQ_BAEKRYEONG_17_17";
        return LoadReward(game, ID, 0) != 0 ? 1 : 0;
    }

    /// <summary>
    /// Slot 24 (vf24 0x8EFBD0; the player, the event, the kind, the monster). As
    /// CQNO_TQ_STONEBOARD_4::OnEvent04 (group Q083) with one item: 0 without quest data; the event
    /// result info cleared; 0 without the party condition. A counted kill marks the missions (100),
    /// completes the quest and updates the result of mission kind 4; while the player holds _01 it
    /// is removed and _02 given (a failed AddItem_EXT is logged with the JID).
    /// </summary>
    /// <remarks>The original returns the address of the handler vector at the end (1 here). Without a player: 0.</remarks>
    public override int OnEvent04(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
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
            new BasicQuestData(entry.Data).MissionMask = 100;
            pc.SaveQuestNow(game, ID);
            CheckComplete(game, pc, 0, 1, null, 0);
            UpdateMissionResult(game, pc, 4, mission.Index, 1);
            if (QuestScriptUtil.InquireItem(game, pc, Baek17Item1, 2, -1) != 0)
            {
                QuestTemplates.RemoveItems(game, pc, Baek17Item1);
                pc.AddItemExt(game, 0, Baek17Item2, 1, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    HelpersTQA.LogAddItemFailed(game, pc);
            }
        }
        return 1;
    }

    /// <summary>
    /// Slot 22 (vf22 0x8EFE00; NPC, event, the answer kind, player). One NPC (handler 0). Kind 0:
    /// status 4 the progress page 1 (no party check); running with a reward the reward window (page
    /// 3) or the fail text; without one in a valid party (slot 90) the party leader gets the page 20
    /// (_24 with the answer _23; saved), another member _26, no party info _25 (page 2); not in a
    /// valid party _25; status 2 the reward window. Kind 1: the spots. Kind 2, status 4: page 1
    /// accepts with a free slot (_01 given; a failed AddItem_EXT is logged and ends), page 2 closes.
    /// Else by page: 3 pays (_02 taken, slot 105; then 6740100 exp at the NPC's ID, the achievement,
    /// status 4 saved and slot 62), 10 gives the mission items of kind 8, 20 in a shared party: the
    /// leader whose start state is 5 gets _28 (page 2); otherwise (also a member that is not the
    /// leader: _18, or without party info: _26) m_bStarted 1 and slot 104 enter the instance, the
    /// menu closed. Early exits keep the last result or the kind / page subtraction.
    /// </summary>
    /// <remarks>
    /// Kind 0 with a reward but no quest data (the original writes through NULL): 0. The pay's
    /// experience source is the NPC's game ID (0 without an NPC; the original dereferences it).
    /// Without a player: 0.
    /// </remarks>
    public override int OnEvent01(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (Ready == 0)
            return 0;
        if (other is not PlayerCharacter pc)
            return 0;
        QuestMenuContext menu = pc.Menu;
        QuestEntry? data = pc.GetQuestData(ID);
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
                if (HasReward(game, pc) != 0)
                {
                    if (data == null)
                        return 0;
                    new BasicQuestData(data.Data).PayStep = 1;
                    pc.SaveQuestNow(game, ID);
                    if (CanPayQuest(game, pc) == 0)
                    {
                        menu.Page = 0;
                        return ShowBaek17Menu(pc, TalkFail);
                    }
                    int nResult = pc.ShowRewardWindow(ID, 4, TalkReward ?? string.Empty, handler);
                    menu.Page = 3;
                    return nResult;
                }
                if (CheckParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_25");
                }
                if (!pc.GetPartyType(out _, out uint dwMasterJID))
                {
                    menu.Page = 2;
                    return ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_25");
                }
                if (dwMasterJID != pc.JID)
                {
                    menu.Page = 0;
                    return ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_26");
                }
                menu.Page = 20;
                QuestScriptUtil.ShowMenu(pc, ID, "SN_TALK_QNO_TQ_BAEKRYEONG_17_24", Answer24, 1, handler);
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
                return ShowBaek17Menu(pc, TalkNoReward);
            if (pc.FindEmptySlotNum(0, out _) < 1)
                return ShowBaek17Menu(pc, TalkFail);
            pc.AddItemExt(game, 0, Baek17Item1, 1, out ushort wResult, 0, 0, 0, 0, true);
            if (wResult != 1)
                return HelpersTQA.LogAddItemFailed(game, pc);
            int nPrepared = pc.PrepareQuestData(game, ID);
            if (nPrepared != 1)
                return nPrepared;
            StartQuest(game, pc);
            return ShowBaek17Menu(pc, TalkAccept);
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
                if (pc.GetQuestData(ID) is not { } payData)
                {
                    HelpersTQA.LogNoQuestData(game, this, pc);
                    break;
                }
                new BasicQuestData(payData.Data).PayStep = 1;
                pc.SaveQuestNow(game, ID);
                QuestTemplates.RemoveItems(game, pc, Baek17Item2);
                if (PayRing(game, pc) == 0)
                {
                    HelpersTQA.LogPayFailed(game, this, pc);
                    break;
                }
                pc.OffsetExpPoint(game, obj?.GameID ?? 0, 6740100, 0, false);
                bPaid = true;
                pc.AddQuestAchievementCount(game, ID);
                pc.UpdateQuestStatus(game, ID, 4, true, true);
                pc.SaveQuestNow(game, ID);
                CloseQuest(game, pc);
                break;
            }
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
            {
                if (IsInSharedParty(game, pc) == 0)
                {
                    menu.Page = 2;
                    return ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_25");
                }
                if (pc.GetPartyType(out _, out uint dwMasterJID))
                {
                    if (dwMasterJID == pc.JID)
                    {
                        if (GetStartState(game, pc, 1) == 5)
                        {
                            menu.Page = 2;
                            return ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_28");
                        }
                    }
                    else
                    {
                        menu.Page = 0;
                        ShowBaek17Menu(pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_18");
                    }
                }
                else
                {
                    menu.Page = 2;
                    QuestScriptUtil.ShowMenu(pc, this, "SN_TALK_QNO_TQ_BAEKRYEONG_17_26", 1, 2, handler);
                }
                if (pc.GetQuestData(ID) is { } started)
                    new BasicQuestData(started.Data).Started = 1;
                EnterInstance(game, pc);
                pc.TerminateMenu(game);
                return 0;
            }
        }
        pc.TerminateMenu(game);
        if (bPaid && Dw48C != 0)
            pc.SendQuestEventMessage("SN_TALK_COMMON_END");
        return UpdateSpots(game, pc, obj);
    }

    /// <summary>
    /// Slot 103 (vf103 0x8F0680): QuestScript::CreatePartyInstance, 23 minutes; world 0 of the world
    /// table; the members' quest data first; a member without an earlier run needs _01; each added
    /// member saves its teleport position (slot 153). The binary's char as 1 / 0.
    /// </summary>
    public int CreateInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.CreatePartyInstance(game, this, pc, 1380000, "SN_TALK_QNO_TQ_BAEKRYEONG_17_28", Baek17Item1, true,
                                            null, Ns.WorldLayers[0], true) ? 1 : 0;

    /// <summary>Slot 104 (vf104 0x8F0970, group Q081): QuestScript::LeaderRaiseInstance ("_21" / "_26").</summary>
    public int EnterInstance(Game game, PlayerCharacter pc) =>
        QuestScriptUtil.LeaderRaiseInstance(game, this, pc, "SN_TALK_QNO_TQ_BAEKRYEONG_17_21", "SN_TALK_QNO_TQ_BAEKRYEONG_17_26");

    /// <summary>
    /// Slot 29 (vf29 0x8F0AF0; event 8). As template Q012, but m_bStarted becomes 1: +C 0, m_bStarted
    /// 1, the missions 0xFF, the reward key 0, saved; DropQuest (1); a ready quest updates the spots,
    /// takes _01 and _02 and gives a counted start back.
    /// </summary>
    /// <remarks>
    /// The original does not check the quest data (a NULL write; 0 here) and returns the condition's
    /// address when ready (1 here). Without a player: 0.
    /// </remarks>
    public override int OnEvent08(Game game, GameObject? obj, int nEvent, int nKind, object? other)
    {
        if (obj is not PlayerCharacter pc || pc.GetQuestData(ID) is not { } entry)
            return 0;
        BasicQuestData data = new(entry.Data);
        data.W0C = 0;
        data.Started = 1;
        data.MissionMask = 0xFF;
        data.RewardKey = 0;
        pc.SaveQuestNow(game, ID);
        int nResult = DropQuest(game, pc, 1);
        if (Ready == 0)
            return nResult;
        UpdateSpots(game, pc, null);
        QuestTemplates.RemoveItems(game, pc, Baek17Item1);
        QuestTemplates.RemoveItems(game, pc, Baek17Item2);
        if (Condition is { } cond && cond.RepeatMax > 0 && cond.RepeatLeft < cond.RepeatMax)
            ++cond.RepeatLeft;
        return 1;
    }

    /// <summary>
    /// Slot 23 (sub_8B5F90, folded; QNO_EU_EASTEU_21.cpp): QuestScript::StampDayThenEvent05 (the game
    /// day in By09 of the player's quest data, then CBasicQuest::OnEvent05).
    /// </summary>
    public override int OnEvent05(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        QuestScriptUtil.StampDayThenEvent05(game, this, obj, nEvent, nKind, other, base.OnEvent05);

    /// <summary>Slot 43 (sub_8E3FB0, folded; QNO_TQ_BAEKRYOUNG_10.cpp): QuestScript::KeepEvent26Value.</summary>
    public override int OnEvent26(Game game, GameObject? obj, int nEvent, int nKind, object? other) =>
        obj is PlayerCharacter pc ? QuestScriptUtil.KeepEvent26Value(game, this, pc, other) : 0;

    /// <summary>Slot 105 (vf105 0x8F0B90): GiveRing.</summary>
    public int PayRing(Game game, PlayerCharacter pc) => GiveRing(game, pc);

    /// <summary>
    /// sub_8F0BA0: a PC with a free slot gets ITEM_EU_RING_10_C (a European character:
    /// RefObjCommon::Country) or ITEM_CH_RING_10_C with the magic options MATTR_LUCK and
    /// MATTR_ATHANASIA (value 3, used). A missing reference object asserts. 1 when AddItem_EXT gives
    /// 1; else asserted, 0.
    /// </summary>
    /// <remarks>A missing reference object (the original goes on with NULL) gives the Chinese ring.</remarks>
    public int GiveRing(Game game, PlayerCharacter pc)
    {
        if (pc.FindEmptySlotNum(0, out _) == 0)
            return 0;
        AddItemMagicOpt[] opts = [new("MATTR_LUCK", 3, true), new("MATTR_ATHANASIA", 3, true)];
        var refObj = game.RefData.FindRefObj(pc.Ref?.ID ?? 0);
        if (refObj == null)
            Diagnostics.AssertFail("CQNO_TQ_BAEKRYOUNG_17::GiveRing: no reference object");
        string ring = refObj != null && refObj.Country != 0 ? "ITEM_EU_RING_10_C" : "ITEM_CH_RING_10_C";
        pc.AddItemExt(game, 0, ring, 1, out ushort wResult, 0, 0, 0, 0, true, magicOpts: opts);
        if (wResult != 1)
        {
            Diagnostics.AssertFail("CQNO_TQ_BAEKRYOUNG_17::GiveRing: AddItem_EXT");
            return 0;
        }
        return 1;
    }
}
