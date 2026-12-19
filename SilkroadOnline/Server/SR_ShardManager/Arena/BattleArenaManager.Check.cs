using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using ShardParty = OpenVSRO.ShardManager.Parties.Party;

namespace OpenVSRO.ShardManager.Arena;

// The check of the registered players (0x74D1 {kind, match, JIDs...} to each game server) and
// its answers (0xB4D1) (BattleArena.cpp).
public sealed partial class BattleArenaManager
{
    /// <summary>The payload above which a 0x74D1 is sent at once.</summary>
    public const int CheckPayloadLimit = 0x190;
    /// <summary>The payload limit of the party 0x74D1 messages.</summary>
    public const int CheckPayloadLimitParty = 0x192;

    /// <summary>
    /// CArenaCheckBatch: the check requests of one kind and match type, one message per game
    /// server session. A message is sent as soon as its payload grows over the limit; the rest go
    /// out at the end, in session order.
    /// </summary>
    private sealed class CheckBatch(BattleArenaManager manager, byte byKind, byte byMatch, int nLimit)
    {
        private readonly SortedDictionary<uint, Msg> _msgs = [];

        public void Add(uint dwSessionID, uint dwJID)
        {
            if (!_msgs.TryGetValue(dwSessionID, out Msg? msg))
            {
                _msgs.Add(dwSessionID, BattleArenaMessages.Check(byKind, byMatch, dwJID));
                return;
            }
            msg.WriteUInt32(dwJID);
            if (msg.PayloadSize > nLimit)
            {
                manager.Send(dwSessionID, msg);
                _msgs.Remove(dwSessionID);
            }
        }

        public void Flush()
        {
            foreach ((uint dwSessionID, Msg msg) in _msgs)
                manager.Send(dwSessionID, msg);
            _msgs.Clear();
        }
    }

    /// <summary>The user of the JID when it has a character selected.</summary>
    private User? FindPlayingUser(uint dwJID)
    {
        User? user = _services.Users.FindUserByJID(dwJID);
        return user != null && user.CharID != 0 ? user : null;
    }

    /// <summary>
    /// CBattleArenaMgr::CheckAndGo (0x66fbc0): asks the game servers (0x74D1) whether the
    /// registered players of the kind can play; <see cref="CheckCount"/> counts the open answers.
    /// </summary>
    public void CheckAndGo(byte byKind)
    {
        Log.Printf(LogFlags.Notify, $"BattleArena: CheckAndGo {byKind}");
        switch (byKind)
        {
            case KindRandom:
                CheckAndGoRandom();
                break;
            case KindParty:
                CheckAndGoParty();
                break;
            case KindGuild:
                CheckAndGoGuild();
                break;
            case KindJob:
                CheckAndGoJob();
                break;
        }
    }

    /// <summary>
    /// CheckSoloRegistrations: registrations of players that are offline (or have no character
    /// selected) are dropped, the others are checked.
    /// </summary>
    private void CheckSoloRegistrations(CheckBatch batch, SortedDictionary<uint, byte> registrations, byte byKind, byte byMatch)
    {
        foreach (uint dwJID in new List<uint>(registrations.Keys))
        {
            User? user = FindPlayingUser(dwJID);
            if (user == null)
            {
                registrations.Remove(dwJID);
                continue;
            }
            batch.Add(user.SessionID, dwJID);
            ++CheckCount[byKind, byMatch];
        }
    }

    /// <summary>CBattleArenaMgr::CheckAndGoRandom (0x66fc30).</summary>
    public void CheckAndGoRandom()
    {
        for (byte byMatch = 0; byMatch < MatchCount; ++byMatch)
        {
            CheckBatch batch = new(this, KindRandom, byMatch, CheckPayloadLimit);
            CheckCount[KindRandom, byMatch] = 0;
            CheckSoloRegistrations(batch, Random[byMatch], KindRandom, byMatch);
            batch.Flush();
        }
    }

    /// <summary>CBattleArenaMgr::CheckAndGoJob (0x670bd0): the list of jobs 1 / 3 first.</summary>
    public void CheckAndGoJob()
    {
        for (byte byMatch = 0; byMatch < MatchCount; ++byMatch)
        {
            CheckBatch batch = new(this, KindJob, byMatch, CheckPayloadLimit);
            CheckCount[KindJob, byMatch] = 0;
            CheckSoloRegistrations(batch, JobB[byMatch], KindJob, byMatch);
            CheckSoloRegistrations(batch, JobA[byMatch], KindJob, byMatch);
            batch.Flush();
        }
    }

    /// <summary>
    /// CBattleArenaMgr::CheckAndGoParty (0x670040): the registering player must still be in the
    /// registered party; every member of the party is checked and gets a level entry of 0
    /// (<see cref="ConfirmPlayUserParty"/> fills it in).
    /// </summary>
    public void CheckAndGoParty()
    {
        for (byte byMatch = 0; byMatch < MatchCount; ++byMatch)
        {
            // The party messages are flushed above 0x192 bytes, the others above 0x190.
            CheckBatch batch = new(this, KindParty, byMatch, CheckPayloadLimitParty);
            CheckCount[KindParty, byMatch] = 0;
            SortedDictionary<uint, uint> registrations = Party[byMatch];
            foreach ((uint dwJID, uint dwRegPartyID) in new List<KeyValuePair<uint, uint>>(registrations))
            {
                User? user = _services.Users.FindUserByJID(dwJID);
                ShardParty? party = null;
                if (user != null && dwRegPartyID == user.PartyMember.PartyID)
                    party = _services.Parties.FindParty(user.PartyMember.PartyID);
                if (party == null)
                {
                    registrations.Remove(dwJID);
                    continue;
                }

                uint dwPartyID = party.ID;
                SortedDictionary<uint, byte> levels = [];
                int nMembers = party.MemberCount;
                for (int i = 0; i < nMembers; ++i)
                {
                    User member = party.Members[i];
                    uint dwMemberJID = member.JID;
                    batch.Add(member.SessionID, dwMemberJID);
                    PartyOfUser[byMatch].TryAdd(dwMemberJID, dwPartyID);
                    levels.TryAdd(dwMemberJID, (byte)0);
                    ++CheckCount[KindParty, byMatch];
                }
                PartyMember[byMatch].TryAdd(dwPartyID, levels);
            }
            batch.Flush();
        }
    }

    /// <summary>
    /// CBattleArenaMgr::CheckAndGoGuild (0x670600): the members listed at the registration (char
    /// IDs) are checked when they are online; offline ones are dropped from the list, and the list
    /// itself is dropped afterwards.
    /// </summary>
    public void CheckAndGoGuild()
    {
        for (byte byMatch = 0; byMatch < MatchCount; ++byMatch)
        {
            CheckBatch batch = new(this, KindGuild, byMatch, CheckPayloadLimit);
            CheckCount[KindGuild, byMatch] = 0;
            foreach (uint dwGuildID in Guild[byMatch].Values)
            {
                if (!GuildMemberList[byMatch].TryGetValue(dwGuildID, out List<uint>? chars))
                    continue;

                SortedDictionary<uint, byte> levels = [];
                for (int i = 0; i < chars.Count;)
                {
                    User? user = _services.Users.FindUserByCharID(chars[i]);
                    if (user == null)
                    {
                        chars.RemoveAt(i);
                        continue;
                    }
                    uint dwJID = user.JID;
                    levels.TryAdd(dwJID, (byte)0);
                    batch.Add(user.SessionID, dwJID);
                    GuildOfUser[byMatch].TryAdd(dwJID, dwGuildID);
                    ++CheckCount[KindGuild, byMatch];
                    ++i;
                }
                GuildMember[byMatch].TryAdd(dwGuildID, levels);
                GuildMemberList[byMatch].Remove(dwGuildID);
            }
            batch.Flush();
        }
    }

    // -------------------------------------------------------------------------------------------
    // The answers of the check (0xB4D1)

    /// <summary>
    /// CBattleArenaMgr::OnCheckAndGoAck (0x670ff0) {BYTE kind, BYTE match, {JID, result, level}...}:
    /// the answer of a game server to the check; the game starts when no answer is outstanding.
    /// </summary>
    public void OnCheckAndGoAck(Msg msg)
    {
        byte byKind = msg.ReadByte();
        byte byMatch = msg.ReadByte();
        // The original takes any kind and match type and reads the count (StartGame writes) past
        // the tables.
        if (byKind >= KindCount || byMatch >= MatchCount)
            return;
        switch (byKind)
        {
            case KindRandom:
                ConfirmPlayUserRandom(msg, KindRandom, byMatch);
                break;
            case KindParty:
                ConfirmPlayUserParty(msg, KindParty, byMatch);
                break;
            case KindGuild:
                ConfirmPlayUserGuild(msg, KindGuild, byMatch);
                break;
            case KindJob:
                ConfirmPlayUserJob(msg, KindJob, byMatch);
                break;
        }
        if (CheckCount[byKind, byMatch] == 0)
            StartGame(byKind, byMatch);
    }

    /// <summary>CBattleArenaMgr::ConfirmPlayUserRandom (0x6710b0).</summary>
    public void ConfirmPlayUserRandom(Msg msg, byte byKind, byte byMatch) =>
        ConfirmSoloUsers(msg, byKind, byMatch, [Random[byMatch]], "ConfirmPlayUserRandom");

    /// <summary>CBattleArenaMgr::ConfirmPlayUserJob (0x671fa0): the list of jobs 1 / 3 first.</summary>
    public void ConfirmPlayUserJob(Msg msg, byte byKind, byte byMatch) =>
        ConfirmSoloUsers(msg, byKind, byMatch, [JobB[byMatch], JobA[byMatch]], "OnCheckAndGo_Ack");

    /// <summary>CBattleArenaMgr::ConfirmPlayUserParty (0x671340).</summary>
    public void ConfirmPlayUserParty(Msg msg, byte byKind, byte byMatch) =>
        ConfirmGroupUsers(msg, byKind, byMatch, PartyOfUser[byMatch], PartyLevel[byMatch], PartyMember[byMatch],
                          "Unknown Party Member({0}) in CBattleArenaMgr::ConfirmPlayUserParty() {1} {2}");

    /// <summary>CBattleArenaMgr::ConfirmPlayUserGuild (0x671970).</summary>
    public void ConfirmPlayUserGuild(Msg msg, byte byKind, byte byMatch) =>
        ConfirmGroupUsers(msg, byKind, byMatch, GuildOfUser[byMatch], GuildLevel[byMatch], GuildMember[byMatch],
                          "Unknown Guild Member({0}) in CBattleArenaMgr::ConfirmPlayUserGuild() {1} {2}");

    /// <summary>
    /// ConfirmSoloUsers: result 0 stores the level for the team building; any other result drops
    /// the registration and kicks the player with it. Unknown players are only logged.
    /// </summary>
    private void ConfirmSoloUsers(Msg msg, byte byKind, byte byMatch, SortedDictionary<uint, byte>[] maps, string function)
    {
        while (msg.UnreadSize >= 6)
        {
            uint dwJID = msg.ReadUInt32();
            byte byResult = msg.ReadByte();
            byte byLevel = msg.ReadByte();

            SortedDictionary<uint, byte>? map = null;
            foreach (SortedDictionary<uint, byte> candidate in maps)
            {
                if (candidate.ContainsKey(dwJID))
                {
                    map = candidate;
                    break;
                }
            }
            if (map == null)
            {
                Log.Printf(LogFlags.Warning, $"Unknown JID({(int)dwJID}) in CBattleArenaMgr::{function}() {byKind} {byMatch}");
                continue;
            }

            unchecked { --CheckCount[byKind, byMatch]; }
            if (FindPlayingUser(dwJID) == null)
            {
                map.Remove(dwJID);
            }
            else if (byResult != 0)
            {
                map.Remove(dwJID);
                SendKickUser(dwJID, byResult);
            }
            else
            {
                map[dwJID] = byLevel;
            }
        }
    }

    /// <summary>
    /// ConfirmGroupUsers: the level of the member and the highest level of its party / guild are
    /// stored. Players with a result, unknown and offline players (the last two with 3) are kicked
    /// at the end and leave the member map of their group; the level of a player with a result is
    /// stored all the same.
    /// </summary>
    private void ConfirmGroupUsers(Msg msg, byte byKind, byte byMatch, SortedDictionary<uint, uint> groupOfUser,
                                   SortedDictionary<uint, byte> groupLevel, SortedDictionary<uint, SortedDictionary<uint, byte>> groupMember,
                                   string unknownFormat)
    {
        SortedDictionary<uint, byte> kicks = [];
        while (msg.UnreadSize >= 6)
        {
            uint dwJID = msg.ReadUInt32();
            byte byResult = msg.ReadByte();
            byte byLevel = msg.ReadByte();

            if (!groupOfUser.TryGetValue(dwJID, out uint dwGroupID))
            {
                Log.Printf(LogFlags.Warning, string.Format(unknownFormat, (int)dwJID, byKind, byMatch));
                kicks.TryAdd(dwJID, BattleArenaResults.KickOffline);
                continue;
            }

            unchecked { --CheckCount[byKind, byMatch]; }
            if (FindPlayingUser(dwJID) == null)
            {
                kicks.TryAdd(dwJID, BattleArenaResults.KickOffline);
                continue;
            }
            if (byResult != 0)
                kicks.TryAdd(dwJID, byResult);

            if (!groupLevel.TryGetValue(dwGroupID, out byte byGroupLevel))
                groupLevel.Add(dwGroupID, byLevel);
            else if (byGroupLevel < byLevel)
                groupLevel[dwGroupID] = byLevel;

            if (groupMember.TryGetValue(dwGroupID, out SortedDictionary<uint, byte>? members) && members.ContainsKey(dwJID))
                members[dwJID] = byLevel;
        }

        foreach ((uint dwJID, byte byReason) in kicks)
        {
            SendKickUser(dwJID, byReason);
            if (!groupOfUser.TryGetValue(dwJID, out uint dwGroupID))
                continue;
            if (groupMember.TryGetValue(dwGroupID, out SortedDictionary<uint, byte>? members))
                members.Remove(dwJID);
        }
    }

    /// <summary>
    /// CBattleArenaMgr::StartGame (0x6722c0): the teams of the kind, 0x34D2 {4, kind, match}; the
    /// layers of the kind count as open.
    /// </summary>
    public void StartGame(byte byKind, byte byMatch)
    {
        Log.Printf(LogFlags.Notify, $"BattleArena: game started {byKind}, {byMatch}");
        switch (byKind)
        {
            case KindRandom:
                StartGameRandom(byMatch);
                break;
            case KindParty:
                StartGameParty(byMatch);
                break;
            case KindGuild:
                StartGameGuild(byMatch);
                break;
            case KindJob:
                StartGameJob(byMatch);
                break;
        }
        Broadcast(BattleArenaMessages.GameStarted(byKind, byMatch));
        Closed[byKind] = 0;
    }
}
