using JmxVsro.ServerCommon.Reference;
using JmxVsro.ServerCommon.Shard;
using JmxVsro.ShardManager.Protocol;
using JmxVsro.ShardManager.Users;
using JmxVsro.ShardManager.Worlds;

namespace JmxVsro.ShardManager.Arena;

// The game of the flag world: the level request, the team building and the layers (FlagWorld.cpp).
public sealed partial class FlagWorldManager
{
    /// <summary>The JIDs of a 0x74B7 request.</summary>
    public const int LevelRequestJIDs = 100;
    /// <summary>The members of a flag world team.</summary>
    public const int TeamSize = 16;

    /// <summary>The user of the JID when it has a character selected.</summary>
    private User? FindPlayingUser(uint dwJID)
    {
        User? user = _services.Users.FindUserByJID(dwJID);
        return user != null && user.CharID != 0 ? user : null;
    }

    /// <summary>
    /// CFlagWorldMgr::RequestParticipantLevels (0x66ab50): 0x74B7 with the JIDs of the online
    /// participants (up to 100 a message) to every game server one of them is on; every pending
    /// participant waits for an answer of each of those game servers.
    /// </summary>
    public void RequestParticipantLevels()
    {
        List<uint> jids = [];
        foreach (uint dwJID in Participants.Keys)
        {
            if (FindPlayingUser(dwJID) != null)
                jids.Add(dwJID);
        }

        List<Msg> msgs = [];
        SortedSet<uint> sessions = [];
        Msg? msg = null;
        int nInMsg = 0;
        foreach (uint dwJID in jids)
        {
            User? user = FindPlayingUser(dwJID);
            if (user == null)
                continue;
            msg ??= new Msg(ArenaOpcodes.FlagWorldLevelReq);
            msg.WriteUInt32(dwJID);
            sessions.Add(user.SessionID);
            Pending[dwJID] = 0;
            if (++nInMsg == LevelRequestJIDs)
            {
                msgs.Add(msg);
                msg = null;
                nInMsg = 0;
            }
        }
        if (msg != null)
            msgs.Add(msg);

        // Every pending participant waits for an answer of each game server.
        foreach (uint dwJID in new List<uint>(Pending.Keys))
            Pending[dwJID] = (byte)sessions.Count;

        foreach (Msg send in msgs)
        {
            foreach (uint dwSession in sessions)
                Send(dwSession, send);
        }
    }

    /// <summary>
    /// CFlagWorldMgr::OnParticipantLevels_B4B7 (0x66b090) {DWORD JID, BYTE level}...: each answer
    /// counts down the pending participant; an online participant with a level stays pending, one
    /// with level 0 has left (0x34B1 {0xFF, JID, 20}). Once every game server answered, the pending
    /// participants become the participants (with the value of their registration) and the game
    /// starts.
    /// </summary>
    public void OnParticipantLevels(Msg msg)
    {
        List<uint> left = [];
        bool bAllAnswered = true;
        while (msg.UnreadSize >= 5)
        {
            uint dwJID = msg.ReadUInt32();
            byte byLevel = msg.ReadByte();
            if (!Pending.TryGetValue(dwJID, out byte byCount))
                continue;
            if (byCount != 0)
                Pending[dwJID] = --byCount;
            if (FindPlayingUser(dwJID) != null)
            {
                if (byLevel != 0)
                    continue;
                left.Add(dwJID);
            }
            Pending.Remove(dwJID);
        }

        foreach (byte byCount in Pending.Values)
        {
            if (byCount != 0)
            {
                bAllAnswered = false;
                break;
            }
        }

        if (bAllAnswered)
        {
            // The participants that are still pending keep the value of their registration.
            foreach (uint dwJID in new List<uint>(Pending.Keys))
                Pending[dwJID] = Participants.TryGetValue(dwJID, out byte byValue) ? byValue : (byte)0;
            Participants = new SortedDictionary<uint, byte>(Pending);
            Pending.Clear();
        }

        foreach (uint dwJID in left)
            Broadcast(FlagWorldMessages.Result(dwJID, FlagWorldResults.Left));

        if (bAllAnswered)
            StartGame();
    }

    /// <summary>The layer of the team is open.</summary>
    private bool IsTeamLayerOpen(FlagWorldTeam team)
    {
        GameWorld? world = _services.GameWorlds.FindWorld(team.WorldID);
        return world != null && world.LayerAt(team.LayerID) != null;
    }

    /// <summary>
    /// CFlagWorldMgr::StartGame (0x669c20): the participants with a level bracket are sorted by
    /// level (the higher first) into teams of 16 on INS_EVENT_RANDOMMATCH layers; an odd last
    /// team leaves its first member out. A team plays with at least 4 (grade 0, 1) or 8 members,
    /// the members alternating between the sides in pairs from a random side (0x34B1 {1, ...};
    /// they leave their party). The results (bad level, no team, no layer) go out per JID, then
    /// 0x34B1 {4}.
    /// </summary>
    public void StartGame()
    {
        Log.Printf(LogFlags.Notify, "FlagWorld: game started");
        SortedDictionary<uint, byte> results = [];
        List<ArenaLevelEntry> entries = [];

        foreach ((uint dwJID, byte byLevel) in Participants)
        {
            if (_services.Users.FindUserByJID(dwJID) == null)
                continue;
            if (ArenaLevels.GetLevelBracket(byLevel) != 0 && ArenaLevels.GetLevelBracket(byLevel) <= 6)
                entries.Add(new ArenaLevelEntry(dwJID, byLevel));
            else
                results[dwJID] = FlagWorldResults.BadLevel;
        }
        ArenaLevels.SortByLevelDescending(entries);

        FlagWorldTeam team = new();
        foreach (ArenaLevelEntry entry in entries)
        {
            uint dwJID = entry.ID;
            byte byLevel = (byte)entry.Level;
            if (team.Count == TeamSize)
            {
                Teams.Add(team);
                team = new FlagWorldTeam();
            }

            if (!IsTeamLayerOpen(team) && !OpenTeamLayer(team))
            {
                results[dwJID] = FlagWorldResults.NoLayer;
                continue;
            }

            // Sent again for every member.
            Broadcast(FlagWorldMessages.TeamLayer(team.WorldID, team.LayerID));

            if (FindPlayingUser(dwJID) != null)
            {
                int nGrade = ArenaLevels.GetLevelBracket(byLevel) - 1;
                if (nGrade > team.Grade)
                    team.Grade = (byte)(ArenaLevels.GetLevelBracket(byLevel) - 1);
                team.AddMember(this, dwJID);
            }
        }
        if (team.Members.Count != 0)
        {
            // An odd member count leaves a member out (PopMember takes the last one, the lowest level).
            if ((team.Members.Count & 1) != 0)
            {
                uint dwJID = team.PopMember(this);
                results[dwJID] = FlagWorldResults.NoTeam;
            }
            Teams.Add(team);
        }

        foreach (FlagWorldTeam played in Teams)
        {
            bool bPlay = true;
            int nMinMember = 0;
            switch (played.Grade)
            {
                case 0:
                case 1:
                    nMinMember = 4;
                    break;
                case 2:
                case 3:
                case 4:
                case 5:
                case 6:
                    nMinMember = 8;
                    break;
                default:
                    Diagnostics.AssertFail($"CFlagWorldMgr::StartGame: grade {played.Grade}");
                    break;
            }
            if (played.Members.Count < nMinMember)
                bPlay = false;

            // The members alternate between the sides in pairs, starting on a random side.
            byte bySide = (byte)(Rand() % 2);
            byte byPrevSide = bySide;
            foreach (uint dwJID in played.Members)
            {
                if (!bPlay)
                {
                    results[dwJID] = FlagWorldResults.NoTeam;
                    continue;
                }
                User? user = _services.Users.FindUserByJID(dwJID);
                if (user == null)
                    continue;
                if (user.PartyMember.PartyID != 0)
                    _services.Parties.RemoveMember(user.PartyMember.PartyID, user.JID, 2);

                Msg join = FlagWorldMessages.Join(dwJID, played.WorldID, played.LayerID, bySide, (byte)(played.Grade + 1));
                if (bySide == byPrevSide)
                    bySide = byPrevSide == 0 ? (byte)1 : (byte)0;
                else
                    byPrevSide = bySide;
                Broadcast(join);
            }
        }

        foreach ((uint dwJID, byte byResult) in results)
            Broadcast(FlagWorldMessages.Result(dwJID, byResult));

        BroadcastNoticeByte(FlagWorldNoticeTypes.TeamsDone);
    }

    /// <summary>
    /// CFlagWorldMgr::OpenTeamLayer (0x669590): a layer of INS_EVENT_RANDOMMATCH (one hour, two
    /// minutes empty) for the team, announced with 0x3C15; false when no layer could be opened.
    /// </summary>
    public bool OpenTeamLayer(FlagWorldTeam team)
    {
        RefGameWorld? refWorld = _services.RefData.FindGameWorldByCodeName("INS_EVENT_RANDOMMATCH");
        if (refWorld == null)
        {
            Log.Printf(LogFlags.Fatal, "ref flag world data is not exists!! check the gust and service for the data");
            Diagnostics.AssertFail("CFlagWorldMgr::OpenTeamLayer: no reference");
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
            Log.Printf(LogFlags.Fatal, $"Failed to create new game layer (for FlagWorld)!! error[{byResult}]");
            return false;
        }
        _services.GameWorlds.BroadcastOpened((ushort)world.Ref.ID, layer);
        team.WorldID = (ushort)world.Ref.ID;
        team.LayerID = layer.LayerID;
        return true;
    }

    /// <summary>
    /// CFlagWorldMgr::CloseTeamLayers (0x66a6a0): 0x3C15 "closed" for the open team layers, then
    /// the teams are dropped.
    /// </summary>
    public void CloseTeamLayers()
    {
        foreach (FlagWorldTeam team in Teams)
        {
            if (IsTeamLayerOpen(team))
            {
                _services.GameWorlds.BroadcastClosed(team.WorldID, team.LayerID);
                team.LayerID = 0;
                team.WorldID = 0;
            }
        }
        Teams.Clear();
    }
}
