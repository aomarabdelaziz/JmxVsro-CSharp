using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Templates;

// The handler shapes of the party instance quests of QuestTemplates.h: C137 / C138
// (QNO_RM_OLDWOMAN_6, QNO_EU_EASTEU_21, QNO_EU_IVY_3, QNO_CA_GORIA_7: the unique monster and its
// teleport) and the C138 / C139 four-general fights of QNO_TQ_GENERALORDER_4 / ORNAMENT_4 /
// STONEBOARD_4.

/// <summary>
/// The shared part of QUEST_ON_DEAD_TELEPORT and QUEST_ON_DEAD_FOR_GENERAL4: the structure
/// INS_QUEST_TELEPORT made in the dead monster's world and entered near it, and the teleport given
/// to the users of the killer's instance world.
/// </summary>
public abstract class QuestTeleportDeadHandlerBase(Game game, QuestNamespace ns) : QuestNsHandler(game, ns)
{
    /// <summary>
    /// The teleport structure (CreateNPCByCodeName("INS_QUEST_TELEPORT") in the dead object's
    /// world) entered near the dead object: X and Z offset 20 .. 100 (Y too with
    /// <paramref name="bOffsetY"/>), a random angle in degrees as radians. Null (the handler
    /// answers 9999) when there is no structure or (killed again with SetLifeState 3) it does not
    /// enter.
    /// </summary>
    /// <remarks>
    /// Quest::CGameServer::CreateNPCByCodeName is not ported (null): the handlers then answer 9999
    /// as the original does without the structure.
    /// </remarks>
    protected CharacterObject? EnterTeleport(GameObject dead, bool bOffsetY)
    {
        uint dwWorld = GameWorldManager.MakeKey(dead.WorldID, dead.LayerID);
        if (Server.CreateNPCByCodeName("INS_QUEST_TELEPORT", dwWorld) is not { } structure)
            return null;
        NavPlace place = default;
        place.Region = dead.Place.Region;
        Vector3 pos = dead.Place.Position;
        float fX = (float)(RandUnit() * 80.0 + 20.0 + pos.X);
        float fY = bOffsetY ? (float)(RandUnit() * 80.0 + 20.0 + pos.Y) : pos.Y;
        float fZ = (float)(RandUnit() * 80.0 + 20.0 + pos.Z);
        place.Position = new Vector3(fX, fY, fZ);
        float fAngle = (float)((RandUnit() * 360.0 + 0.0) * (Math.PI / 180.0));
        if (!structure.EnterWorld(dead.WorldID, dead.LayerID, place, place, fAngle, 1))
        {
            structure.SetLifeState(3);
            return null;
        }
        return structure;
    }

    /// <summary>
    /// The users of the killer's instance world that are in the quest's world: the state 13
    /// cleared, the kill (RaiseEvent quest, 4, 0, the dead object) for a user in a shared party
    /// whose quest is not closed (4), the user's ID into the teleport's set, then the time limit
    /// cleared (slot 113 with 0, 1, 0) when <paramref name="nTimeLimit"/> says so (1 always, 2 at
    /// status 8 only, 0 never).
    /// </summary>
    protected void GiveTeleport(GameObject killer, GameObject dead, SpawnInfo info, int nTimeLimit)
    {
        foreach (PlayerCharacter user in Users(killer))
        {
            if (!Ns.InInstanceWorld(user))
                continue;
            user.SetCharacterState(13, 0);
            if (InSharedParty(user) && user.GetQuestStatus(Ns.QuestID) != 4)
                user.RaiseEvent(Ns.QuestID, 4, 0, dead);
            info.Condition.IDs.Add(SpawnCondition.GetID64Low(user));
            if (nTimeLimit == 1 || (nTimeLimit == 2 && user.GetQuestStatus(Ns.QuestID) == 8))
                user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 1, 0);
        }
    }

    /// <summary>The spawn info of the teleport: the point and the kind GOBJ_SPAWN_IN_SET.</summary>
    protected static SpawnInfo NewInfo(GamePoint point)
    {
        SpawnInfo info = new();
        info.Points.Add(point);
        info.Condition.Kind = SpawnCondition.InSet;
        return info;
    }

    /// <summary>GAME_POINT::InitTarget, then dw00 0: the return point (QUEST_TQ_POINT_RETURN).</summary>
    protected static GamePoint ReturnPoint()
    {
        GamePoint point = default;
        point.InitTarget();
        point.Kind = GamePoint.KindReturnPoint;
        return point;
    }
}

/// <summary>
/// QUEST_ON_DEAD_TELEPORT (OnDead::Handle, kind 0, event 2 of the quest's unique monster; 0x8A1290 /
/// 0x8B3280 / 0x8BBF10 / 0x8C1EF0): {dead object, killer}: another monster than <c>mob</c>: 0.
/// Without a killer 2. Else the killer's layer gets &lt;quest&gt;_Step 3, the monster says
/// <c>talk</c> and a structure INS_QUEST_TELEPORT enters the world near the monster (a missing
/// structure or a failed entry: 9999). Every user of the killer's instance world in the quest's
/// world clears the state 13, gets the kill in a shared party, joins the teleport's set and gets
/// the time limit by <c>nTimeLimit</c> (1 always, 2 at status 8, 0 never). Then _EVENT_TIMER is
/// _ElapsedTime + 60000 (<c>bKeepElapsed</c>) or _ElapsedTime 0 and _EVENT_TIMER 60000; the teleport
/// (the return point, GOBJ_SPAWN_IN_SET) is attached (a failure: 9999) and the handler unlinks
/// itself; 0.
/// </summary>
/// <remarks>The _Step 8-byte value's unwritten high DWORD is 0 here.</remarks>
public sealed class OnDeadTeleportHandler(Game game, QuestNamespace ns, string mob, string talk, int nTimeLimit, bool bKeepElapsed,
                                          bool bOffsetY) : QuestTeleportDeadHandlerBase(game, ns)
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
        SetLayer64(killer, "Step", 3);
        MobTalk(dead, talk);
        if (EnterTeleport(dead, bOffsetY) is not { } teleport)
            return 9999;
        SpawnInfo info = NewInfo(ReturnPoint());
        GiveTeleport(killer, dead, info, nTimeLimit);
        if (bKeepElapsed)
        {
            SetLayer(killer, "EVENT_TIMER", GetLayer(killer, "ElapsedTime") + 60000);
        }
        else
        {
            SetLayer(killer, "ElapsedTime", 0);
            SetLayer(killer, "EVENT_TIMER", 60000);
        }
        if (teleport.AttachCustomTeleport(info) == 0)
            return 9999;
        Unlink();
        return 0;
    }
}

/// <summary>State 0 of step 1 of QUEST_ON_UPDATE_INSTANCE (the State0 / PreState arguments).</summary>
public enum QuestInstanceState0
{
    /// <summary>QUEST_UPDATE_STATE0_TALK (QNO_EU_EASTEU_21 / QNO_CA_GORIA_7; PreState (void)0).</summary>
    Talk,
    /// <summary>QUEST_UPDATE_STATE0_TALK3 with PreState QUEST_UPDATE_FETCH_STATE2 (QNO_EU_IVY_3).</summary>
    Talk3,
}

/// <summary>The user bodies Case3User / Step3User of QUEST_ON_UPDATE_INSTANCE.</summary>
public enum QuestInstanceUserLeave
{
    /// <summary>QUEST_USER_STATE_LEAVE_TIME: state 13 cleared, LeaveWorldReq, the time limit (0, 1, 0).</summary>
    StateLeaveTime,
    /// <summary>QUEST_USER_STATE_LEAVE: state 13 cleared, LeaveWorldReq.</summary>
    StateLeave,
    /// <summary>QUEST_USER_LEAVE_STATE: LeaveWorldReq, state 13 cleared.</summary>
    LeaveState,
}

/// <summary>
/// C138 QUEST_ON_UPDATE_INSTANCE (OnUpdate::Handle, event 19 of the layer: QNO_EU_EASTEU_21 0x8B3910,
/// QNO_CA_GORIA_7 0x8C25B0, QNO_EU_IVY_3 0x8BC5C0). {player}: 2 without one, in another world or
/// before the layer is initialised. Every call adds the ticks since _LastTime to _ElapsedTime.
/// Step 0: at 30 s _ElapsedTime 0, step 1. Step 1 without the monster: QUEST_UPDATE_SPAWN_UNIQUE
/// (the monster near the player, its OnDead, kept as _&lt;unique&gt;, _UniqueSpawned 1, the timer
/// reset to 2 s, every user in the quest's world gets the state 13; 0; no reference row 9999, a
/// failed spawn 0). Step 1 at _EVENT_TIMER: state 0 the talk(s) (<paramref name="state0"/>), state
/// 1 the monster active (slot 125), the timer 10 min, _ElapsedTime 0, step 2, the state 0 and every
/// user: state 13 cleared, time limit 20, <paramref name="talk1"/>. Step 2 at the timer: state 0 /
/// 1 the player's <paramref name="talk20"/> / <paramref name="talk21"/> (the timer 15 / 20 min),
/// state 2 the monster says <paramref name="talk22"/>, its AI stops (slot 191 with 0; the timer
/// 20 min 10 s) and the users get the state 13, state 3 every user (<paramref name="case3User"/>)
/// and the world is closed. Step 3 at the timer: every user (<paramref name="step3User"/>) and the
/// world is closed. Then from step 1 on QUEST_UPDATE_INSTANCE_END_CHECK.
/// </summary>
/// <remarks>
/// <paramref name="bRefetchState"/>: state 1 asks _CURRENT_EVENT_STATE again before it clears it
/// (the same value here: the layer values are read and written by name). The monster's layer value
/// keeps its game ID (the original its address). The talks of the monsters (ChattingByProxy) are
/// not ported (noted). QNO_EU_IVY_3's state 2 (_CURRENT_EVENT_STATE2) is read where the talk uses
/// it (the original fetches its address before the state test; no effect).
/// </remarks>
public sealed class OnUpdateInstanceHandler(Game game, QuestNamespace ns, string mob, string unique, QuestInstanceState0 state0,
                                            string state0Talk0, string? state0Talk1, string? state0Talk2, bool bRefetchState,
                                            string talk1, string talk20, string talk21, string talk22,
                                            QuestInstanceUserLeave case3User, QuestInstanceUserLeave step3User)
    : QuestNsHandler(game, ns)
{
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
            SetLayer(pc, "ElapsedTime", 0);
            SetLayer(pc, "Step", 1);
        }
        else if (dwStep == 1)
        {
            if (GetLayer(pc, "UniqueSpawned") == 0)
                return SpawnUnique(pc);
            if (GetLayer(pc, "ElapsedTime") >= GetLayer(pc, "EVENT_TIMER"))
            {
                uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                if (dwState == 0)
                {
                    if (state0 == QuestInstanceState0.Talk)
                        State0Talk(pc);
                    else
                        State0Talk3(pc);
                }
                else if (dwState == 1)
                {
                    if (GetLayerObject(pc, unique) is CharacterObject uniqueMob)
                    {
                        uniqueMob.SetChangeObjActiveState();
                        _ = bRefetchState;
                        SetLayer(pc, "EVENT_TIMER", 600000);
                        SetLayer(pc, "ElapsedTime", 0);
                        SetLayer(pc, "Step", 2);
                        SetLayer(pc, "CURRENT_EVENT_STATE", 0);
                        foreach (PlayerCharacter user in Users(pc))
                        {
                            user.SetCharacterState(13, 0);
                            user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 20, 0);
                            user.SendQuestEventMessage(talk1);
                        }
                    }
                }
            }
        }
        else if (dwStep == 2)
        {
            if (GetLayer(pc, "ElapsedTime") >= GetLayer(pc, "EVENT_TIMER"))
            {
                uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                switch (dwState)
                {
                    case 0:
                        pc.SendQuestEventMessage(talk20);
                        SetLayer(pc, "EVENT_TIMER", 900000);
                        SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                        break;
                    case 1:
                        pc.SendQuestEventMessage(talk21);
                        SetLayer(pc, "EVENT_TIMER", 1200000);
                        SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                        break;
                    case 2:
                        if (GetLayerObject(pc, unique) is { } uniqueMob)
                        {
                            MobTalk(uniqueMob, talk22);
                            (uniqueMob as MonsterObject)?.ActivateAI(false);
                            SetLayer(pc, "EVENT_TIMER", 1210000);
                            SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                            foreach (PlayerCharacter user in Users(pc))
                                user.SetCharacterState(13, 1);
                        }
                        break;
                    case 3:
                        foreach (PlayerCharacter user in Users(pc))
                            UserLeave(user, case3User);
                        CloseInstanceWorld(pc);
                        break;
                }
            }
        }
        else if (dwStep == 3)
        {
            if (GetLayer(pc, "ElapsedTime") >= GetLayer(pc, "EVENT_TIMER"))
            {
                foreach (PlayerCharacter user in Users(pc))
                    UserLeave(user, step3User);
                CloseInstanceWorld(pc);
            }
        }
        return EndCheck(pc);
    }

    /// <summary>QUEST_UPDATE_SPAWN_UNIQUE with QUEST_UPDATE_TIMER_RESET(NS, 2000).</summary>
    private int SpawnUnique(PlayerCharacter pc)
    {
        NavPlace place = default;
        place.Region = pc.Place.Region;
        place.Position = pc.Place.Position;
        float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
        float fRadius = (float)(RandUnit() * 80.0 + 20.0);
        if (Game.RefData.FindRefObjByCodeName(mob) is not { } refObj)
            return 9999;
        uint dwAI = Server.GetAIOfCodeName(mob, 0);
        NpcObject? monster = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                                 (ushort)(int)fAngle, fRadius, null, 0);
        if (monster == null)
            return 0;
        if (Ns.NewOnDead(Game) is { } dead)
            monster.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
        SetLayer64(pc, unique, monster.GameID);
        SetLayer(pc, "UniqueSpawned", 1);
        SetLayer(pc, "ElapsedTime", 0);
        SetLayer64(pc, "EVENT_TIMER", 2000);
        foreach (PlayerCharacter user in Users(pc))
        {
            if (Ns.InInstanceWorld(user))
                user.SetCharacterState(13, 1);
        }
        return 0;
    }

    /// <summary>QUEST_UPDATE_STATE0_TALK: the monster (when kept) says the talk, the state goes on, _ElapsedTime 0, the timer 5 s.</summary>
    private void State0Talk(PlayerCharacter pc)
    {
        if (GetLayerObject(pc, unique) is not { } uniqueMob)
            return;
        MobTalk(uniqueMob, state0Talk0);
        SetLayer(pc, "CURRENT_EVENT_STATE", GetLayer(pc, "CURRENT_EVENT_STATE") + 1);
        SetLayer(pc, "ElapsedTime", 0);
        SetLayer(pc, "EVENT_TIMER", 5000);
    }

    /// <summary>
    /// QUEST_UPDATE_STATE0_TALK3 (QNO_EU_IVY_3): without the monster nothing; by
    /// _CURRENT_EVENT_STATE2: 0 the monster says Talk0, 1 the player says Talk1, 2 the monster says
    /// Talk2 and the state goes on; state 2 goes on, _ElapsedTime 0, the timer 5 s. Another state 2
    /// asserts.
    /// </summary>
    private void State0Talk3(PlayerCharacter pc)
    {
        if (GetLayerObject(pc, unique) is not { } uniqueMob)
            return;
        uint dwState2 = GetLayer(pc, "CURRENT_EVENT_STATE2");
        switch (dwState2)
        {
            case 0:
                MobTalk(uniqueMob, state0Talk0);
                SetLayer(pc, "CURRENT_EVENT_STATE2", dwState2 + 1);
                SetLayer(pc, "ElapsedTime", 0);
                SetLayer(pc, "EVENT_TIMER", 5000);
                break;
            case 1:
                MobTalk(pc, state0Talk1 ?? string.Empty);
                SetLayer(pc, "CURRENT_EVENT_STATE2", dwState2 + 1);
                SetLayer(pc, "ElapsedTime", 0);
                SetLayer(pc, "EVENT_TIMER", 5000);
                break;
            case 2:
                MobTalk(uniqueMob, state0Talk2 ?? string.Empty);
                SetLayer(pc, "CURRENT_EVENT_STATE2", dwState2 + 1);
                SetLayer(pc, "ElapsedTime", 0);
                SetLayer(pc, "CURRENT_EVENT_STATE", GetLayer(pc, "CURRENT_EVENT_STATE") + 1);
                SetLayer(pc, "EVENT_TIMER", 5000);
                break;
            default:
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: state2 " + dwState2);
                break;
        }
    }

    /// <summary>The QUEST_USER_* bodies.</summary>
    private void UserLeave(PlayerCharacter user, QuestInstanceUserLeave kind)
    {
        switch (kind)
        {
            case QuestInstanceUserLeave.StateLeaveTime:
                user.SetCharacterState(13, 0);
                user.LeaveWorldReq(Game);
                user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 1, 0);
                break;
            case QuestInstanceUserLeave.StateLeave:
                user.SetCharacterState(13, 0);
                user.LeaveWorldReq(Game);
                break;
            default:
                user.LeaveWorldReq(Game);
                user.SetCharacterState(13, 0);
                break;
        }
    }

    /// <summary>
    /// QUEST_UPDATE_INSTANCE_END_CHECK (from step 1 on): a user with no achievement count of the
    /// quest ends the check (0) unless its quest is dropped (6): then it gets
    /// UIIT_MSG_QUEST_INS_CONDITION and leaves. When no user ended it every user gets the message,
    /// the world is closed and the handler unlinks itself. 0.
    /// </summary>
    private int EndCheck(PlayerCharacter pc)
    {
        if (GetLayer(pc, "Step") < 1)
            return 0;
        foreach (PlayerCharacter user in Users(pc))
        {
            byte byStatus = user.GetQuestStatus(Ns.QuestID);
            if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                continue;
            if (byStatus != 6)
                return 0;
            user.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
            user.LeaveWorldReq(Game);
        }
        foreach (PlayerCharacter user in Users(pc))
            user.SendQuestEventMessage("UIIT_MSG_QUEST_INS_CONDITION");
        CloseInstanceWorld(pc);
        Unlink();
        return 0;
    }
}

/// <summary>
/// Q006 QUEST_ON_DEAD_FOR_GENERAL (9 copies, &lt;quest&gt;::OnDeadForGeneral1 .. 3 of
/// QNO_TQ_GENERALORDER_4 / ORNAMENT_4 / STONEBOARD_4): {dead object, killer}: when the dead object is
/// the monster <c>mob</c>, the killer's world layer gets &lt;quest&gt;_Step = 0, the dead monster
/// says <c>talk</c>, &lt;quest&gt;_MobKillTime takes _ElapsedTime (_EVENT_TIMER is fetched and not
/// used), &lt;quest&gt;_CurrentUnique is incremented and the handler unlinks itself. Another monster
/// 0; 2 without a killer (then no unlink), else 0.
/// </summary>
/// <remarks>The _Step 8-byte value's unwritten high DWORD is 0 here.</remarks>
public sealed class OnDeadForGeneralHandler(Game game, QuestNamespace ns, string mob, string talk) : QuestNsHandler(game, ns)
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
        SetLayer64(killer, "Step", 0);
        MobTalk(dead, talk);
        SetLayer(killer, "MobKillTime", GetLayer(killer, "ElapsedTime"));
        SetLayer(killer, "CurrentUnique", GetLayer(killer, "CurrentUnique") + 1);
        Unlink();
        return 0;
    }
}

/// <summary>The RadiusSetup argument of QUEST_ON_UPDATE_TQ.</summary>
public enum QuestTqRadius
{
    /// <summary>QUEST_TQ_RADIUS_GENERAL (QNO_TQ_GENERALORDER_4): 190 .. 200 for the first general, else 90 .. 100.</summary>
    General,
    /// <summary>QUEST_TQ_RADIUS_WIDE (ORNAMENT_4 / STONEBOARD_4): 20 .. 100.</summary>
    Wide,
}

/// <summary>
/// C139 QUEST_ON_UPDATE_TQ (OnUpdate::Handle, event 19 of the layer; 0x8D2F00 / 0x8D7E20 /
/// 0x8DC800): the four-general fight. {player}: 2 without a player, in another world or before the
/// layer is initialised. Every call adds the ticks since _LastTime to _ElapsedTime.
/// Step 0: 30 s after the start, 10 s after a general's death (_MobKillTime set): _MobKillTime 0,
///   step 1, not spawned.
/// Step 1 without the general: the general mobs[_CurrentUnique] (an unknown one: assert, 9999; no
///   reference row: 9999) spawned near the player (a random angle, then the radius by
///   <paramref name="radius"/>); a failed spawn asserts, 0. It gets the namespace's
///   OnDeadForGeneral&lt;unique + 1&gt; (kind 0, event 2), is kept as _TOMBGENERAL, spawned 1,
///   _CinematicTime 2000, every user in the quest's world gets the state 13. 0.
/// Step 1 at _CinematicTime: state 0 the general says talk0s[unique], the state goes on,
///   _CinematicTime +5 s; state 1 the general becomes active (slot 125); the first general sets
///   _EVENT_TIMER to +20 min, then step 2, state 0 (QUEST_TQ_START_COMBAT; after the users with
///   <paramref name="bNotifyFirst"/>), and every user clears the state 13, gets (first general,
///   quest status 1 / 7) the time limit 30 and the message <paramref name="msg1"/>.
/// Step 2 at _EVENT_TIMER (by _TimeStage): 0 / 1 every user gets msg20 / msg21, the timer +5 min;
///   2 the general says talk2s[unique], its AI stops (slot 191 with 0), the timer +10 s, the users
///   get the state 13; 3 every user clears the state 13 and leaves, the world is closed.
/// Step 3 (QUEST_ON_DEAD_FOR_GENERAL4) at _EVENT_TIMER: every user leaves and clears the state 13,
///   the world is closed.
/// Then from step 1 on the end check: a user that is not dead turns _PartyDeadState 2 into 1 and
///   marks the party alive; a user with no achievement count leaves when its quest is dropped (6),
///   else it keeps the instance. A party that is all dead (and _PartyDeadState not 2 yet) hears the
///   general's talk2s[unique] once (_PartyDeadState 2; without the general: 2). When no user keeps
///   the instance every user whose quest is not dropped gets UIIT_MSG_QUEST_INS_CONDITION and is
///   sent to the default world (slot 190), and the handler unlinks itself. 0.
/// </summary>
/// <remarks>
/// _TOMBGENERAL keeps the general's game ID (the original its address; its 8-byte value's
/// unwritten high DWORD is 0 here). The generals' talks (ChattingByProxy) are not ported (noted).
/// </remarks>
public sealed class OnUpdateTqHandler : QuestNsHandler
{
    private readonly string[] _mobs;
    private readonly QuestTqRadius _radius;
    private readonly string[] _talk0;
    private readonly string _msg1;
    private readonly string _msg20;
    private readonly string _msg21;
    private readonly string[] _talk2;
    private readonly bool _bNotifyFirst;

    /// <param name="game">The game.</param>
    /// <param name="ns">The quest's namespace.</param>
    /// <param name="mobs">Mob0 .. Mob3.</param>
    /// <param name="radius">RadiusSetup.</param>
    /// <param name="talk0">Talk00 .. Talk03 (state 0 of step 1).</param>
    /// <param name="msg1">Msg1.</param>
    /// <param name="msg20">Msg20.</param>
    /// <param name="msg21">Msg21.</param>
    /// <param name="talk2">Talk20 .. Talk23 (step 2 stage 2, the dead party).</param>
    /// <param name="bNotifyFirst">bNotifyFirst (STONEBOARD_4: the users before the layer state).</param>
    public OnUpdateTqHandler(Game game, QuestNamespace ns, string[] mobs, QuestTqRadius radius, string[] talk0, string msg1,
                             string msg20, string msg21, string[] talk2, bool bNotifyFirst) : base(game, ns)
    {
        _mobs = mobs;
        _radius = radius;
        _talk0 = talk0;
        _msg1 = msg1;
        _msg20 = msg20;
        _msg21 = msg21;
        _talk2 = talk2;
        _bNotifyFirst = bNotifyFirst;
    }

    /// <summary>QUEST_TQ_UNIQUE_TALK: the text of the general by _CurrentUnique (0 .. 3; another: no talk).</summary>
    private static void UniqueTalk(GameObject obj, uint dwUnique, string[] talks)
    {
        if (dwUnique < 4)
            MobTalk(obj, talks[dwUnique]);
    }

    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc || !Ns.InInstanceWorld(pc) || GetLayer(pc, "Initialized") == 0)
            return 2;
        uint dwStep = GetLayer(pc, "Step");
        uint dwUnique = GetLayer(pc, "CurrentUnique");
        uint dwKillTime = GetLayer(pc, "MobKillTime");
        uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
        SetLayer(pc, "ElapsedTime", dwElapsed);
        SetLayer(pc, "LastTime", Server.GetTick());
        if (dwStep == 0)
        {
            if (dwElapsed >= (dwKillTime != 0 ? 10000u : 30000u) + dwKillTime)
            {
                SetLayer(pc, "MobKillTime", 0);
                SetLayer(pc, "Step", 1);
                SetLayer(pc, "UniqueSpawned", 0);
            }
        }
        else if (dwStep == 1)
        {
            if (GetLayer(pc, "UniqueSpawned") == 0)
                return SpawnGeneral(pc, dwUnique);
            uint dwCinematic = GetLayer(pc, "CinematicTime");
            if (dwElapsed >= dwCinematic)
            {
                uint dwState = GetLayer(pc, "CURRENT_EVENT_STATE");
                if (dwState == 0)
                {
                    if (GetLayerObject(pc, "TOMBGENERAL") is { } general)
                    {
                        UniqueTalk(general, dwUnique, _talk0);
                        SetLayer(pc, "CURRENT_EVENT_STATE", dwState + 1);
                        SetLayer(pc, "CinematicTime", dwElapsed + 5000);
                    }
                }
                else if (dwState == 1)
                {
                    if (dwCinematic > dwElapsed)
                        return 0;
                    if (GetLayerObject(pc, "TOMBGENERAL") is CharacterObject general)
                    {
                        general.SetChangeObjActiveState();
                        if (!_bNotifyFirst)
                            StartCombat(pc, dwUnique, dwElapsed);
                        foreach (PlayerCharacter user in Users(pc))
                        {
                            user.SetCharacterState(13, 0);
                            if (dwUnique == 0 && (user.GetQuestStatus(Ns.QuestID) == 1 || user.GetQuestStatus(Ns.QuestID) == 7))
                                user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 30, 0);
                            user.SendQuestEventMessage(_msg1);
                        }
                        if (_bNotifyFirst)
                            StartCombat(pc, dwUnique, dwElapsed);
                    }
                }
            }
        }
        else if (dwStep == 2)
        {
            uint dwTimer = GetLayer(pc, "EVENT_TIMER");
            if (dwElapsed >= dwTimer)
            {
                uint dwStage = GetLayer(pc, "TimeStage");
                switch (dwStage)
                {
                    case 0:
                        foreach (PlayerCharacter user in Users(pc))
                            user.SendQuestEventMessage(_msg20);
                        SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                        SetLayer(pc, "TimeStage", dwStage + 1);
                        break;
                    case 1:
                        foreach (PlayerCharacter user in Users(pc))
                            user.SendQuestEventMessage(_msg21);
                        SetLayer(pc, "EVENT_TIMER", dwTimer + 300000);
                        SetLayer(pc, "TimeStage", dwStage + 1);
                        break;
                    case 2:
                        if (GetLayerObject(pc, "TOMBGENERAL") is not { } general)
                            break;
                        UniqueTalk(general, dwUnique, _talk2);
                        (general as MonsterObject)?.ActivateAI(false);
                        SetLayer(pc, "EVENT_TIMER", dwTimer + 10000);
                        SetLayer(pc, "TimeStage", dwStage + 1);
                        foreach (PlayerCharacter user in Users(pc))
                            user.SetCharacterState(13, 1);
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
        if (GetLayer(pc, "Step") == 0)
            return 0;
        bool bKept = false;
        bool bAllDead = true;
        foreach (PlayerCharacter user in Users(pc))
        {
            byte byStatus = user.GetQuestStatus(Ns.QuestID);
            ushort wCount = user.GetQuestAchievementCount(Ns.QuestID);
            if (user.LifeState != 2 && user.LifeState != 3)
            {
                if (GetLayer(pc, "PartyDeadState") == 2)
                    SetLayer(pc, "PartyDeadState", 1);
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
        if (bAllDead && GetLayer(pc, "PartyDeadState") != 2)
        {
            if (GetLayerObject(pc, "TOMBGENERAL") is not { } general)
                return 2;
            UniqueTalk(general, GetLayer(pc, "CurrentUnique"), _talk2);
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

    /// <summary>QUEST_TQ_START_COMBAT: the first general sets the timer to +20 min; step 2, the state 0.</summary>
    private void StartCombat(PlayerCharacter pc, uint dwUnique, uint dwElapsed)
    {
        if (dwUnique == 0)
            SetLayer(pc, "EVENT_TIMER", dwElapsed + 1200000);
        SetLayer(pc, "Step", 2);
        SetLayer(pc, "CURRENT_EVENT_STATE", 0);
    }

    /// <summary>Step 1 without the general: the spawn of mobs[unique] near the player.</summary>
    private int SpawnGeneral(PlayerCharacter pc, uint dwUnique)
    {
        NavPlace place = default;
        place.Region = pc.Place.Region;
        place.Position = pc.Place.Position;
        float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
        float fRadius;
        if (_radius == QuestTqRadius.General)
        {
            fRadius = dwUnique == 0 ? (float)(RandUnit() * 10.0 + 190.0) : (float)(RandUnit() * 10.0 + 90.0);
        }
        else
        {
            fRadius = (float)(RandUnit() * 80.0 + 20.0);
        }
        if (dwUnique > 3)
        {
            Diagnostics.AssertFail(Ns.Name + "::OnUpdate: unique " + dwUnique);
            return 9999;
        }
        string mob = _mobs[dwUnique];
        if (Game.RefData.FindRefObjByCodeName(mob) is not { } refObj)
            return 9999;
        uint dwAI = Server.GetAIOfCodeName(mob, 0);
        NpcObject? general = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                                 (ushort)(int)fAngle, fRadius, null, 0);
        if (general == null)
        {
            Diagnostics.AssertFail(Ns.Name + "::OnUpdate: SpawnMonster " + mob);
            return 0;
        }
        if (Ns.NewOnDeadForGeneral(Game, (int)dwUnique + 1) is { } dead)
            general.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
        SetLayer64(pc, "TOMBGENERAL", general.GameID);
        SetLayer(pc, "UniqueSpawned", 1);
        SetLayer(pc, "CinematicTime", 2000);
        foreach (PlayerCharacter user in Users(pc))
        {
            if (Ns.InInstanceWorld(user))
                user.SetCharacterState(13, 1);
        }
        return 0;
    }
}

/// <summary>The PointSetup argument of QUEST_ON_DEAD_FOR_GENERAL4.</summary>
public enum QuestTqPoint
{
    /// <summary>QUEST_TQ_POINT_RETURN (ORNAMENT_4 / STONEBOARD_4): kind 0, the return point.</summary>
    Return,
    /// <summary>QUEST_TQ_POINT_GENERAL (GENERALORDER_4): kind 2 to region 25255 (594, 0, 233) of world 1 / instance 1 (0x10001).</summary>
    General,
}

/// <summary>
/// C139 QUEST_ON_DEAD_FOR_GENERAL4 (OnDeadForGeneral4::Handle, kind 0, event 2 of the fourth
/// general; 0x8D27E0 / 0x8D7730 / 0x8DC110): QUEST_ON_DEAD_TELEPORT's shape with another user body:
/// another monster than <c>mob</c>: 0; without a killer 2. Else the killer's layer gets _Step 3, the
/// general says <c>talk</c>, the structure INS_QUEST_TELEPORT enters the world near it (X / Z
/// offsets; a missing structure or a failed entry 9999) with the point <c>point</c>. Every user of
/// the killer's instance world in the quest's world clears the state 13, gets the kill in a shared
/// party when the quest is not closed (4), joins the teleport's set and (status 8) gets the time
/// limit cleared (0, 1, 0); then _ElapsedTime and _MobKillTime are 0, _EVENT_TIMER 60 s and the
/// teleport is attached (a failure 9999). The handler unlinks itself; 0.
/// </summary>
public sealed class OnDeadForGeneral4Handler(Game game, QuestNamespace ns, string mob, string talk, QuestTqPoint point)
    : QuestTeleportDeadHandlerBase(game, ns)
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
        SetLayer64(killer, "Step", 3);
        MobTalk(dead, talk);
        if (EnterTeleport(dead, false) is not { } teleport)
            return 9999;
        GamePoint target = point == QuestTqPoint.General
            ? GamePoint.Place(0x10001, 25255, new Vector3(594.0f, 0.0f, 233.0f))
            : ReturnPoint();
        SpawnInfo info = NewInfo(target);
        GiveTeleport(killer, dead, info, 2);
        SetLayer(killer, "ElapsedTime", 0);
        SetLayer(killer, "MobKillTime", 0);
        SetLayer(killer, "EVENT_TIMER", 0 + 60000);
        if (teleport.AttachCustomTeleport(info) == 0)
            return 9999;
        Unlink();
        return 0;
    }
}
