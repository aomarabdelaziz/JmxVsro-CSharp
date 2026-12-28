using JmxVsro.GameServer.Objects.Npc;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The death of a character (GObjPC_2.cpp: the death branch of CGObjChar::TakeDamageDefault slot
// 317, CGObjChar::DieDefault slot 306; GObj.cpp: the life state time, CGObj::Update slot 211 and
// CGObj::OnDecayed slot 218).
public abstract partial class CharacterObject
{
    private static int s_nPartyEventNoted, s_nDeathEventNoted;

    /// <summary>
    /// +m_fLifeStateTime: the seconds the character has been dead. Life state 0 resets it; it only
    /// runs in life state 2 (a revive does not reset it, as the original).
    /// </summary>
    public float LifeStateTime { get; private set; }

    /// <summary>
    /// CGObjChar::SetLifeState (slot 124): the life state byte (1 alive, 2 dead, 3 leaving); the
    /// kinds add the state message, the command source and the stop of a move.
    /// </summary>
    public abstract void SetLifeState(byte byState);

    /// <summary>CGObj::SetLifeState's time: state 0 resets it (state 2 adds the time of the call, 0 for every caller).</summary>
    protected void SetLifeStateTime(byte byState)
    {
        if (byState == 0)
            LifeStateTime = 0f;
    }

    /// <summary>
    /// CGObj::Update (slot 211, 0x484D10): in life state 2 the time runs; at the decay time of the
    /// reference object the character decays (<see cref="OnDecayed"/>).
    /// </summary>
    protected void UpdateDecay(Game? game, float fElapsed)
    {
        if (LifeState != 2)
            return;
        LifeStateTime += fElapsed;
        if (Ref is { } refObj && refObj.DecayTime <= LifeStateTime)
            OnDecayed(game);
    }

    /// <summary>CGObj::OnDecayed (slot 218, 0x484CF0): the character leaves (life state 3).</summary>
    protected virtual void OnDecayed(Game? game) => SetLifeState(3);

    /// <summary>
    /// The death branch of CGObjChar::TakeDamageDefault (0x52A240): the kill events (kind 0), the
    /// party event 4 of a monster killed by a player (and the world users' event 54 of a unique in a
    /// world one cannot return to), the party event 53 of a player killed by a player, the death
    /// (<see cref="DieDefault"/>), the kill events (kind 2); a monster killed by a player raises the
    /// world trigger 0x10401 (the world, the killer's JID, the game ID, the class) and party event 6.
    /// </summary>
    /// <remarks>
    /// A kill event handler that answers 3 (<see cref="Events.GameEvents.Handled"/>) ends the
    /// branch there (before the death for kind 0): the character's handlers first, then the battle
    /// arena / flag world (<see cref="World.IWorldEventHooks.OnKilled"/>). Not ported yet: the party
    /// events of the quests (CGObjChar::RaisePartyEvent 4 / 53 / 6, Phase 8).
    /// </remarks>
    protected void Die(Game game, CharacterObject? attacker)
    {
        if ((!IsEventBlocked(Events.GameEvents.KindBefore, Events.GameEvents.Killed)
             && FireKillEvent(Events.GameEvents.KindBefore, attacker) == Events.GameEvents.Handled)
            || (World is JmxVsro.GameServer.World.IWorldEventHooks hooks && hooks.OnKilled(game, this, attacker, 0) == 3))
        {
            return;
        }
        if (this is MonsterObject mob && attacker is PlayerObject)
        {
            NoteOnce(ref s_nPartyEventNoted, "the party events of the quests (CGObjChar::RaisePartyEvent 4 / 53 / 6)");
            if (mob.Class == MonsterClass.Unique && !game.Worlds.CanReturnTo(WorldID))
                RaiseEventToWorldUsers(54, 0, this);
        }
        if (this is PlayerObject && attacker is PlayerObject)
            NoteOnce(ref s_nPartyEventNoted, "the party events of the quests (CGObjChar::RaisePartyEvent 4 / 53 / 6)");
        DieDefault(game);
        if ((!IsEventBlocked(Events.GameEvents.KindAfter, Events.GameEvents.Killed)
             && FireKillEvent(Events.GameEvents.KindAfter, attacker) == Events.GameEvents.Handled)
            || (World is JmxVsro.GameServer.World.IWorldEventHooks hooks2 && hooks2.OnKilled(game, this, attacker, 2) == 3))
        {
            return;
        }
        if (this is MonsterObject monster && attacker is PlayerObject killer)
        {
            // The world event 0x10401: the world / layer, the killer's JID, the game ID, the class.
            uint dwWorldLayer = Triggers.GameTriggerEventTypes.MakeWorldLayer(WorldID, LayerID);
            Events.GameEventArg arg = new();
            arg.WriteUInt32(dwWorldLayer).WriteUInt32(killer.JID).WriteUInt32(GameID).WriteByte(monster.Class);
            game.Worlds.FireTriggerEvent(dwWorldLayer, Triggers.GameTriggerEventTypes.MonsterKill, arg);
        }
    }

    /// <summary>FireKillEvent (GObjPC_2.cpp): event 2 of the kind on the character's handlers with {this, attacker}.</summary>
    private int FireKillEvent(int nKind, CharacterObject? attacker)
    {
        Events.GameEventArg arg = new();
        arg.WriteObject(this).WriteObject(attacker);
        return FireEvent(nKind, Events.GameEvents.Killed, arg);
    }

    /// <summary>
    /// CGObjChar::DieDefault (slot 306, 0x529DE0): a character not yet dead dies (life state 2,
    /// CGObj::Despawn), its death is handled (<see cref="OnDeath"/>), a non-player's command source
    /// gets event 0 and its actions stop.
    /// </summary>
    /// <remarks>
    /// The second parameter of event 0 is the result of the death: the member count of the last
    /// party that shared the experience (<see cref="OnDeath"/>). A monster with a partner breaks the
    /// pair (<see cref="MonsterObject.BreakMobLink"/>) with its last attacker. Not ported yet: the
    /// event 25 of a player (the quests, Phase 8).
    /// </remarks>
    public virtual void DieDefault(Game game)
    {
        if (LifeState != 2)
        {
            SetLifeState(2);
            uint dwResult = 0;
            OnDeath(game, ref dwResult);
            if (this is not PlayerCharacter)
                OnCommandEvent(0, 0, (ushort)dwResult);
            game.SkillEngine.StopActions(this);
        }
        if (this is PlayerCharacter)
            NoteOnce(ref s_nDeathEventNoted, "the death event 25 of a player (RaiseEvent2): waits for the quest events");
        if (this is MonsterObject { HasLinkedMob: true } monster)
            monster.BreakMobLink(game, game.FindObject(LastAttackerID) as CharacterObject);
    }

    /// <summary>CGObjChar::OnDeath (slot 311): what the death of the kind brings. Nothing by default.</summary>
    protected virtual void OnDeath(Game game, ref uint dwResult)
    {
    }

    // The "Not ported yet" log of a part, once per process.
    private protected static void NoteOnce(ref int nNoted, string text)
    {
        if (Interlocked.Exchange(ref nNoted, 1) == 0)
            Diagnostics.Log(LogFlags.Notify, "Not ported yet: " + text);
    }
}
