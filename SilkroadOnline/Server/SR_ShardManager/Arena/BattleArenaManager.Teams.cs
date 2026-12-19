using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Arena;

// The team building (StartGame) and the arena layers (BattleArena.cpp).
public sealed partial class BattleArenaManager
{
    /// <summary>The players of a random arena team.</summary>
    public const int RandomTeamSize = 16;

    /// <summary>The arena worlds by match type (0 occupy, 1 score, 2 flag) and size (8, 16, 32 players).</summary>
    private static readonly string[,] s_worldCodes =
    {
        { "INS_ARENA_OCCUPY_8", "INS_ARENA_OCCUPY_16", "INS_ARENA_OCCUPY_32" },
        { "INS_ARENA_SCORE_8", "INS_ARENA_SCORE_16", "INS_ARENA_SCORE_32" },
        { "INS_ARENA_FLAG_8", "INS_ARENA_FLAG_16", "INS_ARENA_FLAG_32" },
    };

    /// <summary>
    /// CBattleArenaMgr::GetRefGameWorld (0x66e0e0): the code name INS_ARENA_OCCUPY / SCORE / FLAG
    /// _8 / _16 / _32 of the match type (0..2) and size (1..3); null for other values.
    /// </summary>
    public static string? GetArenaWorldCodeName(byte byMatchType, byte bySize)
    {
        if (byMatchType > 2 || bySize < 1 || bySize > 3)
            return null;
        return s_worldCodes[byMatchType, bySize - 1];
    }

    /// <summary>CBattleArenaMgr::GetRefGameWorld (0x66e0e0): the reference row of <see cref="GetArenaWorldCodeName"/>.</summary>
    public RefGameWorld? GetRefGameWorld(byte byMatchType, byte bySize)
    {
        string? code = GetArenaWorldCodeName(byMatchType, bySize);
        return code != null ? _services.RefData.FindGameWorldByCodeName(code) : null;
    }

    /// <summary>
    /// CBattleArenaMgr::OpenArenaLayer (0x66e2f0): a layer of the arena world (one hour, two
    /// minutes empty) for the team, announced with 0x3C15; false when no layer could be opened.
    /// </summary>
    public bool OpenArenaLayer(BattleArenaTeam team, byte byMatchType, byte bySize)
    {
        RefGameWorld? refWorld = GetRefGameWorld(byMatchType, bySize);
        if (refWorld == null)
        {
            Log.Printf(LogFlags.Fatal, $"BattleArena: RefGameWorld is NULL {byMatchType} {bySize}");
            Diagnostics.AssertFail("CBattleArenaMgr::OpenArenaLayer: no reference");
            return false;
        }

        GameWorldCreateParam param = new()
        {
            Dw0 = 0,
            B4 = 7,
            Dw8 = 0,
            B12 = 1,
            B13 = 0,
            Duration = 3600000,
            EmptyRemainTime = 120000,
            B24 = 0,
        };
        ushort wWorldID = (ushort)refWorld.ID;
        byte byResult = 1;
        GameWorld? world = _services.GameWorlds.FindWorld(wWorldID);
        if (world == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to find GameWorld!!");
            return false;
        }
        GameWorldLayer? layer = _services.GameWorlds.OpenLayer(ref byResult, wWorldID, param);
        if (layer == null)
        {
            Log.Printf(LogFlags.Fatal, $"Failed to create new game layer (for BattleArena)!! error[{byResult}]");
            return false;
        }
        _services.GameWorlds.BroadcastOpened((ushort)world.Ref.ID, layer);
        team.WorldID = (ushort)world.Ref.ID;
        team.LayerID = layer.LayerID;
        return true;
    }

    /// <summary>The layer of the team is open.</summary>
    private bool IsTeamLayerOpen(BattleArenaTeam team)
    {
        GameWorld? world = _services.GameWorlds.FindWorld(team.WorldID);
        return world != null && world.LayerAt(team.LayerID) != null;
    }

    /// <summary>
    /// CBattleArenaMgr::CloseArenaLayers (0x66e490): 0x3C15 "closed" for the open team layers of
    /// the kind, then its teams are dropped.
    /// </summary>
    public void CloseArenaLayers(byte byKind)
    {
        for (int i = 0; i < MatchCount; ++i)
        {
            List<BattleArenaTeam> teams = Teams[byKind, i];
            foreach (BattleArenaTeam team in teams)
            {
                if (IsTeamLayerOpen(team))
                {
                    _services.GameWorlds.BroadcastClosed(team.WorldID, team.LayerID);
                    team.LayerID = 0;
                    team.WorldID = 0;
                }
            }
            teams.Clear();
        }
    }

    /// <summary>CBattleArenaMgr_CloseArenaOnce (0x6750e0): <see cref="CloseArenaLayers"/> unless the kind is closed.</summary>
    public void CloseArenaOnce(byte byKind)
    {
        if (Closed[byKind] != 0)
            return;
        CloseArenaLayers(byKind);
        Closed[byKind] = 1;
    }

    // -------------------------------------------------------------------------------------------
    // Helpers of the team building

    /// <summary>CollectLevelEntries: online players with a level bracket go into the list, the others are kicked (5).</summary>
    private void CollectLevelEntries(SortedDictionary<uint, byte> registrations, List<ArenaLevelEntry> entries, SortedDictionary<uint, byte> kicks)
    {
        foreach ((uint dwJID, byte byLevel) in registrations)
        {
            if (_services.Users.FindUserByJID(dwJID) == null)
                continue;
            if (ArenaLevels.GetLevelBracket(byLevel) != 0)
                entries.Add(new ArenaLevelEntry(dwJID, byLevel));
            else
                kicks[dwJID] = BattleArenaResults.KickLevel;
        }
    }

    /// <summary>RemoveFromParty: the user leaves its party (reason 2).</summary>
    private void RemoveFromParty(User user)
    {
        if (user.PartyMember.PartyID != 0)
            _services.Parties.RemoveMember(user.PartyMember.PartyID, user.JID, 2);
    }

    private void SendLayerOpened(BattleArenaTeam team, byte byKind, byte byMatch) =>
        Broadcast(BattleArenaMessages.LayerOpened(team.WorldID, team.LayerID, byKind, byMatch));

    private void SendMemberEntered(uint dwJID, BattleArenaTeam team, byte bySide) =>
        Broadcast(BattleArenaMessages.MemberEntered(dwJID, team.WorldID, team.LayerID, bySide));

    private void SendTeamReady(BattleArenaTeam team) =>
        Broadcast(BattleArenaMessages.TeamReady(team.WorldID, team.LayerID, team.Bracket));

    /// <summary>AddMemberIfOnline: online members with a selected character join the team on the given side.</summary>
    private void AddMemberIfOnline(BattleArenaTeam team, uint dwJID, byte byLevel, byte bySide, bool bLeaveParty)
    {
        User? user = FindPlayingUser(dwJID);
        if (user == null)
            return;
        team.LevelSum += byLevel;
        team.AddMember(this, dwJID);
        if (bLeaveParty)
            RemoveFromParty(user);
        SendMemberEntered(dwJID, team, bySide);
    }

    private void SendKicks(SortedDictionary<uint, byte> kicks)
    {
        foreach ((uint dwJID, byte byReason) in kicks)
            SendKickUser(dwJID, byReason);
    }

    // -------------------------------------------------------------------------------------------
    // StartGame*

    /// <summary>
    /// CBattleArenaMgr::StartGameRandom (0x6723b0): teams of up to 16 players by level; a team
    /// starts with at least 4 (level brackets 1 and 2) or 8 players, and the members are put on
    /// the sides A B B A A B B ... from a random start.
    /// </summary>
    public void StartGameRandom(byte byMatch)
    {
        SortedDictionary<uint, byte> kicks = [];
        List<ArenaLevelEntry> entries = [];
        CollectLevelEntries(Random[byMatch], entries, kicks);
        ArenaLevels.SortByLevelDescending(entries);

        List<BattleArenaTeam> teams = Teams[KindRandom, byMatch];
        BattleArenaTeam team = new();
        byte byFirstMemberLevel = 0;
        foreach (ArenaLevelEntry entry in entries)
        {
            uint dwJID = entry.ID;
            byte byLevel = (byte)entry.Level;
            if (team.Count == RandomTeamSize)
            {
                team.Bracket = team.AverageBracket();
                teams.Add(team);
                team = new BattleArenaTeam();
            }
            if (!IsTeamLayerOpen(team))
            {
                if (!OpenArenaLayer(team, byMatch, 1))
                {
                    kicks[dwJID] = BattleArenaResults.KickNoLayer;
                    continue;
                }
                team.Level = byLevel;
                SendLayerOpened(team, KindRandom, byMatch);
            }
            if (FindPlayingUser(dwJID) != null)
            {
                if (team.Members.Count == 0)
                    byFirstMemberLevel = byLevel;
                team.LevelSum += byLevel;
                team.AddMember(this, dwJID);
            }
        }
        if (team.Members.Count != 0)
        {
            if ((team.Members.Count & 1) != 0)
            {
                uint dwJID = team.PopMember(this);
                team.LevelSum -= byFirstMemberLevel;
                kicks[dwJID] = BattleArenaResults.KickNoPartner;
            }
            if (team.Members.Count != 0)
                team.Bracket = team.AverageBracket();
            teams.Add(team);
        }

        foreach (BattleArenaTeam played in teams)
        {
            bool bStart = true;
            byte bySide = (byte)(Rand() % 2);
            byte byPrevSide = bySide;
            int nMin = played.Bracket <= 2 ? 4 : 8;
            if (played.Members.Count >= nMin)
                SendTeamReady(played);
            else
                bStart = false;

            foreach (uint dwJID in played.Members)
            {
                if (!bStart)
                {
                    kicks[dwJID] = BattleArenaResults.KickNoPartner;
                    continue;
                }
                User? user = _services.Users.FindUserByJID(dwJID);
                if (user == null)
                    continue;
                RemoveFromParty(user);
                SendMemberEntered(dwJID, played, bySide);
                if (bySide == byPrevSide)
                    bySide = bySide == 0 ? (byte)1 : (byte)0;
                else
                    byPrevSide = bySide;
            }
        }
        SendKicks(kicks);
    }

    /// <summary>CBattleArenaMgr::StartGameParty (0x672d40).</summary>
    public void StartGameParty(byte byMatch) => StartGameGroup(KindParty, byMatch);

    /// <summary>CBattleArenaMgr::StartGameGuild (0x673730).</summary>
    public void StartGameGuild(byte byMatch) => StartGameGroup(KindGuild, byMatch);

    /// <summary>
    /// StartGameParty / Guild: two parties / guilds of neighbouring level make one team, one per
    /// side. Guild matches use the 16 player layer for more than 16 members and take members out
    /// of their parties. The members of kicked groups are kicked; the party version also drops
    /// the members of the kicked parties.
    /// </summary>
    private void StartGameGroup(byte byKind, byte byMatch)
    {
        bool bGuild = byKind == KindGuild;
        SortedDictionary<uint, byte> groupLevel = bGuild ? GuildLevel[byMatch] : PartyLevel[byMatch];
        List<ArenaLevelEntry> groups = bGuild ? GuildList[byMatch] : PartyList[byMatch];
        SortedDictionary<uint, SortedDictionary<uint, byte>> groupMember = bGuild ? GuildMember[byMatch] : PartyMember[byMatch];

        SortedDictionary<uint, byte> kicks = [];
        groups.Clear();
        foreach ((uint dwGroupID, byte byLevel) in groupLevel)
            groups.Add(new ArenaLevelEntry(dwGroupID, byLevel));
        ArenaLevels.SortByLevelDescending(groups);

        BattleArenaTeam team = new();
        int a = 0;
        while (a < groups.Count)
        {
            int b = a + 1;
            if (b == groups.Count)
            {
                kicks[groups[a].ID] = BattleArenaResults.KickNoPartner;
                break;
            }
            uint dwGroupA = groups[a].ID;
            uint dwGroupB = groups[b].ID;
            byte byLevelA = (byte)groups[a].Level;
            a = b + 1;

            if (!groupMember.TryGetValue(dwGroupA, out SortedDictionary<uint, byte>? membersA) ||
                !groupMember.TryGetValue(dwGroupB, out SortedDictionary<uint, byte>? membersB))
                continue;

            byte byArenaSize = 1;
            if (bGuild && membersA.Count + membersB.Count > 16)
                byArenaSize = 2;
            if (!OpenArenaLayer(team, byMatch, byArenaSize))
            {
                kicks[dwGroupA] = BattleArenaResults.KickNoLayer;
                kicks[dwGroupB] = BattleArenaResults.KickNoLayer;
                continue;
            }
            team.Level = byLevelA;
            SendLayerOpened(team, byKind, byMatch);

            byte bySide = (byte)(Rand() % 2);
            foreach ((uint dwJID, byte byLevel) in membersA)
                AddMemberIfOnline(team, dwJID, byLevel, bySide, bGuild);
            foreach ((uint dwJID, byte byLevel) in membersB)
                AddMemberIfOnline(team, dwJID, byLevel, bySide == 0 ? (byte)1 : (byte)0, bGuild);

            if (team.Members.Count != 0)
                team.Bracket = team.AverageBracket();
            Teams[byKind, byMatch].Add(team);
            SendTeamReady(team);
            team = new BattleArenaTeam();
        }

        foreach ((uint dwGroupID, byte byReason) in kicks)
        {
            if (!groupMember.TryGetValue(dwGroupID, out SortedDictionary<uint, byte>? members))
                continue;
            foreach (uint dwJID in members.Keys)
                SendKickUser(dwJID, byReason);
            if (!bGuild)
                groupMember.Remove(dwGroupID);
        }
    }

    /// <summary>
    /// CBattleArenaMgr::StartGameJob (0x674120): the two job lists (jobs 1 and 3 against jobs 0
    /// and 2) are paired by level into teams of 32, 16, 8, 4 and 2 pairs while both lists have
    /// enough players left. Pairs of 2 are not made when the best player left of the first list
    /// is above level 50. The rest is kicked.
    /// </summary>
    public void StartGameJob(byte byMatch)
    {
        List<ArenaLevelEntry> listB = [];
        List<ArenaLevelEntry> listA = [];
        SortedDictionary<uint, byte> kicks = [];
        CollectLevelEntries(JobB[byMatch], listB, kicks);
        CollectLevelEntries(JobA[byMatch], listA, kicks);
        ArenaLevels.SortByLevelDescending(listB);
        ArenaLevels.SortByLevelDescending(listA);

        int nRemainB = listB.Count;
        int nRemainA = listA.Count;
        int ib = 0;
        int ia = 0;
        List<BattleArenaTeam> teams = Teams[KindJob, byMatch];
        for (int nSize = 32; nSize >= 2; nSize >>= 1)
        {
            if (nSize == 2 && nRemainB != 0 && (byte)listB[ib].Level > 50)
                break;
            while (nRemainB >= nSize && nRemainA >= nSize)
            {
                byte byKick = 0;
                byte bySide = (byte)(Rand() % 2);
                BattleArenaTeam team = new();
                byte byArenaSize = nSize >= 32 ? (byte)3 : (nSize < 16 ? (byte)1 : (byte)2);
                if (OpenArenaLayer(team, byMatch, byArenaSize))
                    SendLayerOpened(team, KindJob, byMatch);
                else
                    byKick = BattleArenaResults.KickNoLayer;

                for (int i = 0; i < nSize; ++i, ++ib, ++ia)
                {
                    uint dwJIDB = listB[ib].ID;
                    uint dwJIDA = listA[ia].ID;
                    byte byLevelB = (byte)listB[ib].Level;
                    byte byLevelA = (byte)listA[ia].Level;
                    if (byKick != 0)
                    {
                        kicks[dwJIDB] = byKick;
                        kicks[dwJIDA] = byKick;
                        continue;
                    }
                    if (i == 0)
                        team.Level = byLevelB > byLevelA ? byLevelB : byLevelA;
                    User? userB = FindPlayingUser(dwJIDB);
                    User? userA = FindPlayingUser(dwJIDA);
                    if (userB != null)
                    {
                        team.LevelSum += byLevelB;
                        team.AddMember(this, dwJIDB);
                        RemoveFromParty(userB);
                        SendMemberEntered(dwJIDB, team, bySide);
                    }
                    if (userA != null)
                    {
                        team.LevelSum += byLevelA;
                        team.AddMember(this, dwJIDA);
                        RemoveFromParty(userA);
                        SendMemberEntered(dwJIDA, team, bySide == 0 ? (byte)1 : (byte)0);
                    }
                }

                // A team without members (layer not opened, everybody offline) keeps bracket 0; the
                // original divides by zero.
                if (team.Members.Count != 0)
                    team.Bracket = team.AverageBracket();
                teams.Add(team);
                SendTeamReady(team);
                nRemainB -= nSize;
                nRemainA -= nSize;
            }
        }

        for (; nRemainB != 0; --nRemainB, ++ib)
            kicks[listB[ib].ID] = BattleArenaResults.KickNoPartner;
        for (; nRemainA != 0; --nRemainA, ++ia)
            kicks[listA[ia].ID] = BattleArenaResults.KickNoPartner;
        SendKicks(kicks);
    }
}
