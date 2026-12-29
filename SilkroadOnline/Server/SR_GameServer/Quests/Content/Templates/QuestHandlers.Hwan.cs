using System.Numerics;
using JmxVsro.GameServer.Events;
using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Quests.Basic;
using JmxVsro.GameServer.Util;
using JmxVsro.GameServer.World;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.Quests.Content.Templates;

// The handler shapes of the Hwan instance quests of QuestTemplates.h (C139 / C140 porter): the
// ghost (QNO_CH_HWAN_1_5 / QNO_EU_HWAN_1_5 / QNO_CH_HWAN_2_5 / QNO_EU_HWAN_2_5) and the soldier
// (QNO_CH_HWAN_1_1 / QNO_EU_HWAN_1_1 / QNO_CH_HWAN_2_1 / QNO_EU_HWAN_2_1) script instances. The
// layer values: _Initialized, _Step, _ElapsedTime, _LastTime, _EVENT_TIMER, _bsNextSpawnObjTime,
// _SOLDIER, _SOLDIER_DOCTOR.

/// <summary>
/// Q027 QUEST_ON_DEAD_FOR_GHOST (OnDeadForGhost::Handle, kind 0, event 2 of the ghost; 0x8F64F0 /
/// 0x8FDD70 / 0x903AA0): {dead object, killer}: another monster than <c>mob</c>: 0; without a killer
/// 2. Else the killer's layer: _EVENT_TIMER _ElapsedTime + 10 s, _Step 4; a killer whose body mode
/// (slot 64) is not 1 gets <c>noBodyText</c> and 2 (no unlink). Else every user clears the state
/// 13, a user holding <c>item1</c> has every <c>item1</c> removed and gets one <c>item2</c> (slot
/// 139; a result other than 1 asserts), and a user whose quest runs (1 / 7) gets the time limit
/// cleared (slot 113 with 0, 0, 0). The handler unlinks itself; 0.
/// </summary>
/// <remarks>A killer that is not a character has the body mode 0 here; the message goes to players only.</remarks>
public sealed class OnDeadForGhostHandler(Game game, QuestNamespace ns, string mob, string noBodyText, string item1,
                                          string item2) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        object? dead = arg.ReadObject();
        GameObject? killer = arg.ReadObject() as GameObject;
        if (Engine.QuestServer.CompareText(BasicQuest.CodeNameOf(dead) ?? string.Empty, mob) != 0)
            return 0;
        if (killer == null)
            return 2;
        uint dwElapsed = GetLayer(killer, "ElapsedTime");
        SetLayer(killer, "EVENT_TIMER", dwElapsed + 10000);
        SetLayer(killer, "Step", 4);
        if ((killer as CharacterObject)?.BodyMode != 1)
        {
            (killer as PlayerCharacter)?.SendQuestEventMessage(noBodyText);
            return 2;
        }
        foreach (PlayerCharacter user in Users(killer))
        {
            user.SetCharacterState(13, 0);
            if (user.InquireSameItem(Game, 0, item1, 2, -1, true) != 0)
            {
                QuestTemplates.RemoveItems(Game, user, item1);
                user.AddItemExt(Game, 0, item2, 1, out ushort wResult, 0, 0, 0, 0, true);
                if (wResult != 1)
                    Diagnostics.AssertFail(Ns.Name + "::OnDeadForGhost: AddItem_EXT " + item2);
            }
            if (user.GetQuestStatus(Ns.QuestID) == 1 || user.GetQuestStatus(Ns.QuestID) == 7)
                user.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 0, 0);
        }
        Unlink();
        return 0;
    }
}

/// <summary>
/// QUEST_ON_UPDATE_HWAN_GHOST (OnUpdate::Handle, event 19 of the layer; 0x8F6720 / 0x8FDFA0 /
/// 0x903CD0): {player}: 2 without one, in another world or before the layer set-up. The ticks
/// since _LastTime go to _ElapsedTime. Step 0: the player enters the script mode (slot 196: #NS,
/// 12; a failure asserts and the player leaves), _Step 1. Step 1: while the body mode (slot 64) is
/// 2 nothing (0, no end check); else after 12 s step 2. Step 2: the quest data (when there) gets
/// m_bStarted 2 and 10 remaining minutes; the ghost <c>mob</c> (no reference row asserts and the
/// player leaves, 0) is spawned at the fixed place with a random angle in radians truncated to a
/// WORD, radius 0, the AI of GetAIOfCodeName(mob, nAI) and the flags byFlags; the ghost gets the
/// namespace's OnDeadForGhost (kind 0, event 2), becomes active (slot 125) and is kept as
/// _SOLDIER; a failed spawn asserts and the player leaves. Then _EVENT_TIMER 5 min on, the time
/// limit 10 (slot 113), step 3. Step 3 at the timer: the time limit 5, the player's
/// <c>talk10</c>, the timer 5 min on, step 4. Step 4 at the timer: the world is closed (slot 30).
/// Then the end check: a user with no achievement count ends it (0) unless its quest is closed (4)
/// or dropped (6): then it leaves; when none ended it the world is closed and the handler unlinks
/// itself. 0.
/// </summary>
/// <remarks>
/// The step 0 value is an 8-byte value with an unwritten high DWORD in the binary (0 here). The
/// player's GetPosInfo of step 2 (asked, not used) is left out. _SOLDIER keeps the ghost's game ID
/// (the original its address).
/// </remarks>
public sealed class OnUpdateHwanGhostHandler(Game game, QuestNamespace ns, string mob, ushort wRegion, float fX, float fY,
                                             float fZ, byte nAI, byte byFlags, string talk10) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (GetLayer(pc, "Initialized") == 0)
            return 2;
        uint dwStep = GetLayer(pc, "Step");
        uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
        SetLayer(pc, "ElapsedTime", dwElapsed);
        SetLayer(pc, "LastTime", Server.GetTick());
        if (dwStep == 0)
        {
            if (pc.EnterScriptMode(Ns.Name, 12) == 0)
            {
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: EnterScriptMode");
                pc.LeaveWorldReq(Game);
            }
            SetLayer64(pc, "Step", 1);
        }
        else if (dwStep == 1)
        {
            if (pc.BodyMode == 2)
                return 0;
            if (dwElapsed >= 12000)
                SetLayer(pc, "Step", 2);
        }
        else if (dwStep == 2)
        {
            if (pc.GetQuestData(Ns.QuestID) is { } entry)
            {
                BasicQuestData data = new(entry.Data);
                data.Started = 2;
                data.RemainTime = 10;
            }
            NavPlace place = new(new RegionId(wRegion), new Vector3(fX, fY, fZ));
            float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
            if (Game.RefData.FindRefObjByCodeName(mob) is not { } refObj)
            {
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: no reference object " + mob);
                pc.LeaveWorldReq(Game);
                return 0;
            }
            uint dwAI = Server.GetAIOfCodeName(mob, nAI);
            NpcObject? ghost = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                                   (ushort)(int)fAngle, 0.0f, null, byFlags);
            if (ghost != null)
            {
                if (Ns.NewOnDeadForGhost(Game) is { } dead)
                    ghost.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
                ghost.SetChangeObjActiveState();
                SetLayer(pc, "SOLDIER", ghost.GameID);
            }
            else
            {
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: SpawnMonster " + mob);
                pc.LeaveWorldReq(Game);
            }
            SetLayer(pc, "EVENT_TIMER", GetLayer(pc, "ElapsedTime") + 300000);
            pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 10, 0);
            SetLayer(pc, "Step", 3);
        }
        else if (dwStep == 3)
        {
            if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
            {
                pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 5, 0);
                pc.SendQuestEventMessage(talk10);
                SetLayer(pc, "EVENT_TIMER", dwElapsed + 300000);
                SetLayer(pc, "Step", 4);
            }
        }
        else if (dwStep == 4)
        {
            if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
                CloseInstanceWorld(pc);
        }
        foreach (PlayerCharacter user in Users(pc))
        {
            byte byStatus = user.GetQuestStatus(Ns.QuestID);
            if (user.GetQuestAchievementCount(Ns.QuestID) != 0)
                continue;
            if (byStatus != 6 && byStatus != 4)
                return 0;
            user.LeaveWorldReq(Game);
        }
        CloseInstanceWorld(pc);
        Unlink();
        return 0;
    }
}

/// <summary>
/// Q025 QUEST_ON_DEAD_FOR_SOLDIER (OnDeadForSoldier_1_1 / _2_1::Handle; 0x8F0FC0 / 0x8F8C70 /
/// 0x900260): {dead object, killer}: another monster than <c>mob</c>: 0; without a killer 2. Else
/// the killer's layer: _Step 3, _EVENT_TIMER the current _ElapsedTime; every user whose quest runs
/// (1 / 7) gets the time limit cleared (slot 113 with 0, 0, 0); the handler unlinks itself. 0.
/// </summary>
public sealed class OnDeadForSoldierHandler(Game game, QuestNamespace ns, string mob) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        object? dead = arg.ReadObject();
        GameObject? killer = arg.ReadObject() as GameObject;
        if (Engine.QuestServer.CompareText(BasicQuest.CodeNameOf(dead) ?? string.Empty, mob) != 0)
            return 0;
        if (killer == null)
            return 2;
        uint dwElapsed = GetLayer(killer, "ElapsedTime");
        SetLayer(killer, "Step", 3);
        SetLayer(killer, "EVENT_TIMER", dwElapsed);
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
/// Q102 QUEST_ON_DEAD_FOR_SOLDIER_RESPAWN (OnDeadForSoldier_2_2::Handle; 0x9003D0): {dead object,
/// killer}: 2 without a killer; the monster <c>mob</c> moves the killer's _bsNextSpawnObjTime 10 min
/// past _ElapsedTime and the handler unlinks itself (0); another monster 0.
/// </summary>
public sealed class OnDeadForSoldierRespawnHandler(Game game, QuestNamespace ns, string mob) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        object? dead = arg.ReadObject();
        if (arg.ReadObject() is not GameObject killer)
            return 2;
        if (Engine.QuestServer.CompareText(BasicQuest.CodeNameOf(dead) ?? string.Empty, mob) != 0)
            return 0;
        SetLayer(killer, "bsNextSpawnObjTime", GetLayer(killer, "ElapsedTime") + 600000);
        Unlink();
        return 0;
    }
}

/// <summary>
/// Q103 QUEST_ON_TIMER_WAKE_SOLDIER (OnTimer_Second::Handle; 0x900470): {object}: 2 without one;
/// one of the soldiers <c>mob1</c> / <c>mob2</c> starts its AI (slot 191 with 1): 4; another
/// object 2.
/// </summary>
/// <remarks>A soldier that is not a monster object (slot 191 is the monster's) only answers 4.</remarks>
public sealed class OnTimerWakeSoldierHandler(Game game, QuestNamespace ns, string mob1, string mob2) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not GameObject obj)
            return 2;
        string codeName = obj.QuestCodeName;
        if (Engine.QuestServer.CompareText(codeName, mob1) == 0 || Engine.QuestServer.CompareText(codeName, mob2) == 0)
        {
            (obj as MonsterObject)?.ActivateAI(true);
            return 4;
        }
        return 2;
    }
}

/// <summary>A soldier of QUEST_ON_UPDATE_HWAN_SOLDIER: the code name and its fixed place (wRegion, fX, fY, fZ).</summary>
/// <param name="Mob">The monster's code name.</param>
/// <param name="RegionID">wRegion.</param>
/// <param name="X">fX.</param>
/// <param name="Y">fY.</param>
/// <param name="Z">fZ.</param>
public readonly record struct QuestSoldierPlace(string Mob, ushort RegionID, float X, float Y, float Z);

/// <summary>
/// C140 QUEST_ON_UPDATE_HWAN_SOLDIER (OnUpdate::Handle, event 19 of the layer; 0x8F1130 / 0x8F8DE0
/// (1_1) and 0x900510 / 0x9062D0 (2_1)). {player}: 2 without one, in another world or before the
/// layer set-up. Every call adds the ticks since _LastTime to _ElapsedTime.
/// Step 0: after 10 s step 1.
/// Step 1: the quest data (when there) gets m_bStarted 2 and the remaining time 10; soldier 1
///   spawned at its place with the namespace's soldier dead handler 1 (QUEST_SOLDIER_SPAWN without
///   the reference test) and kept as _SOLDIER; _EVENT_TIMER 5 min on, the time limit 10 (slot 113),
///   _bsNextSpawnObjTime 0, step 2.
/// Step 2: at _bsNextSpawnObjTime soldier 2 spawned at its place with dead handler 2 (with the
///   reference test; <paramref name="bKeepSecond"/> keeps it as _SOLDIER_DOCTOR), the next spawn
///   <paramref name="nNextSpawn"/> on. At _EVENT_TIMER the time limit 5, the player's
///   <paramref name="talk2"/>, the timer 5 min on, step 3.
/// Step 3 at the timer (<paramref name="bWaitStep3"/>: before it 0 without the end check): every
///   user with quest data gets the reward key 1, status 8 (1, 1), the kill counter 1, the pay step
///   1, saved, and <paramref name="talk3"/>; then step 4 and the player's time limit 0.
/// Step 4 at the timer: the world is closed (slot 30).
/// Then the end check: per user a user that is not dead (slot 62 not 2 / 3) marks the party alive;
///   (<paramref name="bCountTest"/>: a user with an achievement count is skipped) a user whose
///   quest is dropped (6) or closed (4) leaves, the others keep the instance. A party that is all
///   dead with the soldier alive (slot 62 not 3) before step 3: the soldier is killed (slot 124
///   with 3, 0xFF, 0), the timer 15 s, step 4, the player's <paramref name="talkEnd"/> (no soldier:
///   assert, 2). When no user keeps the instance the world is closed and the handler unlinks
///   itself. 0.
/// </summary>
/// <remarks>
/// QUEST_SOLDIER_SPAWN: the player's place is asked and not used (left out); a random angle in
/// radians truncated to a WORD, radius 90 .. 100, the AI of GetAIOfCodeName(Mob, 1), the flags 1;
/// a failed spawn asserts and the player leaves; without the reference row the handler answers 0
/// (soldier 2 asserts and the player leaves first). The layer values keep the soldiers' game IDs
/// (the original their addresses; the high DWORDs are kept). The original's SetLifeState (3, 0xFF,
/// 0.0) is the port's SetLifeState (3).
/// </remarks>
public sealed class OnUpdateHwanSoldierHandler(Game game, QuestNamespace ns, QuestSoldierPlace soldier1, QuestSoldierPlace soldier2,
                                               bool bKeepSecond, uint nNextSpawn, string talk2, string talk3, string talkEnd,
                                               bool bWaitStep3, bool bCountTest) : QuestNsHandler(game, ns)
{
    /// <inheritdoc/>
    public override int Handle(GameEventArg arg)
    {
        if (arg.ReadObject() is not PlayerCharacter pc)
            return 2;
        if (!Ns.InInstanceWorld(pc))
            return 2;
        if (GetLayer(pc, "Initialized") == 0)
            return 2;
        uint dwStep = GetLayer(pc, "Step");
        uint dwElapsed = GetLayer(pc, "ElapsedTime") + (Server.GetTick() - GetLayer(pc, "LastTime"));
        SetLayer(pc, "ElapsedTime", dwElapsed);
        SetLayer(pc, "LastTime", Server.GetTick());
        if (dwStep == 0)
        {
            if (dwElapsed >= 10000)
                SetLayer(pc, "Step", 1);
        }
        else if (dwStep == 1)
        {
            if (pc.GetQuestData(Ns.QuestID) is { } entry)
            {
                BasicQuestData data = new(entry.Data);
                data.Started = 2;
                data.RemainTime = 10;
            }
            if (!SpawnSoldier(pc, soldier1, 1, false, "SOLDIER"))
                return 0;
            SetLayer(pc, "EVENT_TIMER", dwElapsed + 300000);
            pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 10, 0);
            SetLayer(pc, "bsNextSpawnObjTime", 0);
            SetLayer(pc, "Step", 2);
        }
        else if (dwStep == 2)
        {
            if (dwElapsed >= GetLayer(pc, "bsNextSpawnObjTime"))
            {
                if (!SpawnSoldier(pc, soldier2, 2, true, bKeepSecond ? "SOLDIER_DOCTOR" : null))
                    return 0;
                SetLayer(pc, "bsNextSpawnObjTime", dwElapsed + nNextSpawn);
            }
            if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
            {
                pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 5, 0);
                pc.SendQuestEventMessage(talk2);
                SetLayer(pc, "EVENT_TIMER", dwElapsed + 300000);
                SetLayer(pc, "Step", 3);
            }
        }
        else if (dwStep == 3)
        {
            uint dwTimer = GetLayer(pc, "EVENT_TIMER");
            if (bWaitStep3 && dwElapsed < dwTimer)
                return 0;
            if (dwElapsed >= dwTimer)
            {
                foreach (PlayerCharacter user in Users(pc))
                {
                    if (user.GetQuestData(Ns.QuestID) is not { } entry)
                        continue;
                    new BasicQuestData(entry.Data).RewardKey = 1;
                    user.UpdateQuestStatus(Game, Ns.QuestID, 8, true, true);
                    BasicQuestData data = new(entry.Data);
                    data.W06 = 1;
                    data.PayStep = 1;
                    user.SaveQuestNow(Game, Ns.QuestID);
                    user.SendQuestEventMessage(talk3);
                }
                SetLayer(pc, "Step", 4);
                pc.UpdateQuestTimeLimit(Game, Ns.QuestID, 0, 0, 0);
            }
        }
        else if (dwStep == 4)
        {
            if (dwElapsed >= GetLayer(pc, "EVENT_TIMER"))
                CloseInstanceWorld(pc);
        }
        bool bKept = false;
        bool bAllDead = true;
        foreach (PlayerCharacter user in Users(pc))
        {
            byte byStatus = user.GetQuestStatus(Ns.QuestID);
            ushort wCount = user.GetQuestAchievementCount(Ns.QuestID);
            if (user.LifeState != 2 && user.LifeState != 3)
                bAllDead = false;
            if (bCountTest && wCount != 0)
                continue;
            if (byStatus == 6 || byStatus == 4)
            {
                user.LeaveWorldReq(Game);
                continue;
            }
            bKept = true;
        }
        if (bAllDead)
        {
            if (GetLayerObject(pc, "SOLDIER") is not CharacterObject soldier)
            {
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: no soldier");
                return 2;
            }
            if (soldier.LifeState != 3 && GetLayer(pc, "Step") < 3)
            {
                soldier.SetLifeState(3);
                SetLayer(pc, "EVENT_TIMER", GetLayer(pc, "ElapsedTime") + 15000);
                SetLayer(pc, "Step", 4);
                pc.SendQuestEventMessage(talkEnd);
            }
        }
        if (!bKept)
        {
            CloseInstanceWorld(pc);
            Unlink();
        }
        return 0;
    }

    /// <summary>
    /// QUEST_SOLDIER_SPAWN: the soldier spawned at its place with the namespace's dead handler
    /// <paramref name="nDead"/> (kind 0, event 2), made active and kept in the layer value
    /// <paramref name="keep"/> (null: not kept). False when the handler must end (0): no
    /// reference row.
    /// </summary>
    private bool SpawnSoldier(PlayerCharacter pc, QuestSoldierPlace soldier, int nDead, bool bRefCheck, string? keep)
    {
        NavPlace place = new(new RegionId(soldier.RegionID), new Vector3(soldier.X, soldier.Y, soldier.Z));
        float fAngle = (float)(RandUnit() * (2.0 * Math.PI) + 0.0);
        float fRadius = (float)(RandUnit() * 10.0 + 90.0);
        if (Game.RefData.FindRefObjByCodeName(soldier.Mob) is not { } refObj)
        {
            if (bRefCheck)
            {
                Diagnostics.AssertFail(Ns.Name + "::OnUpdate: no reference object " + soldier.Mob);
                pc.LeaveWorldReq(Game);
            }
            return false;
        }
        uint dwAI = Server.GetAIOfCodeName(soldier.Mob, 1);
        NpcObject? mob = Server.SpawnMonster(GameWorldManager.MakeKey(pc.WorldID, pc.LayerID), 1, refObj.ID, dwAI, place,
                                             (ushort)(int)fAngle, fRadius, null, 1);
        if (mob != null)
        {
            if (Ns.NewOnDeadForSoldier(Game, nDead) is { } dead)
                mob.EventHandlers.AddHandler(GameEvents.KindBefore, GameEvents.Killed, dead);
            mob.SetChangeObjActiveState();
            if (keep != null)
                SetLayer(pc, keep, mob.GameID);
        }
        else
        {
            Diagnostics.AssertFail(Ns.Name + "::OnUpdate: SpawnMonster " + soldier.Mob);
            pc.LeaveWorldReq(Game);
        }
        return true;
    }
}
