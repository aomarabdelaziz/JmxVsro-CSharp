using JmxVsro.GameServer.Social.Parties;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Objects;

// The party of a player (GObjPC.cpp: SetParty, GetPartyID, IsPartyMaster, GetPartyMemberCount,
// NotifyRelations; GObjPC_MsgHandler.cpp: LeaveParty and the party checks).
public sealed partial class PlayerCharacter
{
    /// <summary>+m_pParty: the party of the player, null for none.</summary>
    public Party? Party { get; private set; }

    /// <summary>CGObjPC::GetPartyID (sub_4EA280): the ID of the player's party, 0 for none.</summary>
    public uint PartyID => Party?.ID ?? 0;

    /// <summary>The party state byte (state byte 7, <see cref="PlayerParty.StateNone"/> ..).</summary>
    public byte PartyState
    {
        get => _state[PlayerStateByte.State07];
        internal set => _state[PlayerStateByte.State07] = value;
    }

    /// <summary>CGObjPC::GetGuildName (vf94, 0x4EA640): the name of the player's guild, empty without one.</summary>
    /// <remarks>Not ported yet: the guilds (the Phase 5 guild part); every player is outside a guild.</remarks>
    public string GuildName => string.Empty;

    /// <summary>CGObjPC::SetParty (sub_4EA260): the party; the party state byte 2 with one, else 0.</summary>
    public void SetParty(Party? party)
    {
        Party = party;
        PartyState = party != null ? PlayerParty.StateInParty : PlayerParty.StateNone;
    }

    /// <summary>CGObjPC::IsPartyMaster (sub_4EA5C0): the player is the master of a party.</summary>
    public bool IsPartyMaster => Party != null && JID == Party.MasterJID;

    /// <summary>CGObjPC::GetPartyMemberCount (sub_4EA230): the members of the party (asserted; 0 without one).</summary>
    public int GetPartyMemberCount()
    {
        if (Party == null)
        {
            Diagnostics.AssertFail("CGObjPC::GetPartyMemberCount: no party");
            return 0;
        }
        return Party.MemberCount;
    }

    /// <summary>
    /// CGObjPC::LeaveParty: a player in a party leaves it (CPartyManager::RemoveMember with the
    /// mode: 1 a logout to the lobby, 2 a request, 3 a server move, 4 a kick) and has no party.
    /// </summary>
    public void LeaveParty(Game game, byte byMode)
    {
        if (Party == null)
            return;
        game.Parties.RemoveMember(JID, Party, byMode);
        SetParty(null);
    }

    /// <summary>
    /// CGObjPC::NotifyRelations (slot 323, 0x4EBD50): the relations, then the party's member info
    /// (<see cref="Party.SendMemberInfoToShard"/>) and, for a move (1), the training camp.
    /// </summary>
    /// <remarks>Not ported yet: the training camp's notice (CTrainingCamp::OnMemberMoved); a player has no camp.</remarks>
    protected override void NotifyRelations(uint dwFlags)
    {
        base.NotifyRelations(dwFlags);
        Party?.SendMemberInfoToShard(this, (byte)dwFlags);
        if (dwFlags == 1)
            PlayerParty.NoteCamp();
    }

    /// <summary>
    /// CGCharSkillBlock::IsIncompatibleWith (sub_59E130) of this player's skill block for
    /// <paramref name="other"/>: true without a hide buff.
    /// </summary>
    /// <remarks>
    /// The detection of a hide buff (the 'dttp' action of this player, the 'dtt' action of the
    /// other) comes with the buffs that set those actions: until then a hide buff never lets
    /// another through, as in <see cref="CharacterObject.CheckAttackableDefault"/>.
    /// </remarks>
    public bool LetsThrough(CharacterObject? other) => other != null && SkillBlock.HideBuff == null;

    /// <summary>
    /// CGObjPC::IsInNoPartyWorld: the world of the player is one the party manager refuses
    /// parties in (CGameWorldMgr::Sub5F6C90: a battle arena world).
    /// </summary>
    public bool IsInNoPartyWorld(Game game) => game.IsNoScrollWorld(WorldID);

    /// <summary>
    /// CGObjPC::CheckPartyMaster: the player may create a party: the party quest block 0x2C19; a
    /// pending query, not alive, or a trade state other than 4 with a stall byte 0x2C09; below
    /// level 5 0x2C0A; else 1 (a party asserts).
    /// </summary>
    public ushort CheckPartyMaster()
    {
        if (IsQuestBlocked(PlayerParty.QuestBlock))
            return PartyError.Blocked;
        if (_state[PlayerStateByte.AsyncQuery] == 1 || LifeState != 1)
            return PartyError.State;
        byte byTrade = _state[PlayerStateByte.State07];
        if (byTrade != 0 && byTrade != 4 && _state[PlayerStateByte.Stall] != 0)
            return PartyError.State;
        if (Level < PlayerParty.MinLevel)
            return PartyError.Level;
        if (Party != null)
            Diagnostics.AssertFail("CGObjPC::CheckPartyMaster: in a party");
        return 1;
    }

    /// <summary>
    /// CGObjPC::CheckPartyInvitee: <paramref name="target"/> may be invited: a pending query
    /// 0x2C06; neither alive nor dead 3; in this party 0x2C12, another 0x2C18; a matching entry
    /// 0x2C25; a trade or stall state its error; in a no-party world the arena teams must match
    /// (0x2C28). Else 1.
    /// </summary>
    /// <remarks>Not ported yet: the battle arenas (Phase 7): the team check passes.</remarks>
    public ushort CheckPartyInvitee(Game game, PlayerCharacter target)
    {
        if (target._state[PlayerStateByte.AsyncQuery] == 1)
            return PartyError.Busy;
        if (target.LifeState != 1 && target.LifeState != 2)
            return PartyError.Invalid;
        if (target.Party != null)
            return target.PartyID != PartyID ? PartyError.OtherParty : PartyError.InParty;
        if (target.PartyMatchingID != 0)
            return PartyError.Stall;
        if (target._state[PlayerStateByte.State07] != 0 || target._state[PlayerStateByte.Stall] != 0)
            return PlayerParty.TradeStateError(target._state[PlayerStateByte.State07]);
        if (target.IsInNoPartyWorld(game))
            PlayerParty.NoteArenaTeam();
        return 1;
    }

    /// <summary>
    /// CGObjPC::CheckPartyMatchingForm: the player may register a matching entry: a pending query
    /// or not alive 0x2C09; state 0x13 0x2C26; a job without a nick name 5; a party state other
    /// than 2 0x2C24; in a party not the master 0x2C1D, without one below level 5 0x2C0A; a
    /// no-party world 0x2C29. Else 1.
    /// </summary>
    public ushort CheckPartyMatchingForm(Game game)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1 || LifeState != 1)
            return PartyError.State;
        if (_state[PlayerStateByte.State13] != 0)
            return PartyError.State13;
        if (JobState != 4 && NickName.Length == 0)
            return 5;
        byte byTrade = _state[PlayerStateByte.State07];
        if (byTrade != 0 && byTrade != 2)
            return PartyError.Job;
        if (Party != null)
        {
            if (JID != Party.MasterJID)
                return PartyError.NotMaster;
        }
        else if (Level < PlayerParty.MinLevel)
        {
            return PartyError.Level;
        }
        return IsInNoPartyWorld(game) ? PartyError.World : (ushort)1;
    }

    /// <summary>CGObjPC::CheckPartyMatchingMaster: a pending query or not alive 0x2C09; a party's non-master 0x2C1D; no matching entry 0x2C1C; else 1.</summary>
    public ushort CheckPartyMatchingMaster()
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1 || LifeState != 1)
            return PartyError.State;
        if (Party != null && JID != Party.MasterJID)
            return PartyError.NotMaster;
        return PartyMatchingID != 0 ? (ushort)1 : PartyError.NoMatching;
    }

    /// <summary>CGObjPC::CheckPartyMatchingEntry: a pending query or not alive 0x2C09; no matching entry 0x2C1C; else 1.</summary>
    public ushort CheckPartyMatchingEntry()
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1 || LifeState != 1)
            return PartyError.State;
        return PartyMatchingID != 0 ? (ushort)1 : PartyError.NoMatching;
    }

    /// <summary>
    /// CGObjPC::CheckPartyMatchingJoin: a pending query 0x2C06; neither alive nor dead 3; in a
    /// party 0x2C12; a trade or stall state its error; a no-party world 0x2C29; else 1.
    /// </summary>
    public ushort CheckPartyMatchingJoin(Game game)
    {
        if (_state[PlayerStateByte.AsyncQuery] == 1)
            return PartyError.Busy;
        if (LifeState != 1 && LifeState != 2)
            return PartyError.Invalid;
        if (Party != null)
            return PartyError.InParty;
        if (_state[PlayerStateByte.State07] == 0 && _state[PlayerStateByte.Stall] == 0)
            return IsInNoPartyWorld(game) ? PartyError.World : (ushort)1;
        return PlayerParty.TradeStateError(_state[PlayerStateByte.State07]);
    }
}
