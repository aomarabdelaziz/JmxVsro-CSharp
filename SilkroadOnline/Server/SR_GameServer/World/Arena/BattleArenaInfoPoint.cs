using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;
using JmxVsro.NavMesh;

namespace JmxVsro.GameServer.World.Arena;

/// <summary>
/// CBattleArenaInfoPoint (BattleArenaInfoPoint.cpp; vftable 0xB058F0, 0xC0 bytes): the point
/// arena. A killed player gives 6 points, a killed monster the points of its NPC data; the team
/// scores and the top five go to every member (0x34D2 kind 0x41), at most every 3 seconds. A
/// killed monster respawns after its delay.
/// </summary>
public sealed class BattleArenaInfoPoint(BattleArenaManager manager) : BattleArenaInfo(manager)
{
    private const uint PlayerKillPoints = 6;        // BATTLE_ARENA_PLAYER_KILL_POINTS
    private const uint ScoreInterval = 3000;        // BATTLE_ARENA_SCORE_INTERVAL

    private readonly uint[] _scores = new uint[2];                          // +60 m_adwScore
    private readonly SortedDictionary<uint, uint> _points = [];             // +68 m_mapPoints
    private readonly Dictionary<GameObject, BattleArenaNpcData> _monsters = []; // +74 m_mapMonster
    private readonly List<(BattleArenaNpcData Data, uint Tick)> _respawns = []; // +80 m_listRespawn
    private readonly (uint Points, uint JID)[] _top = new (uint, uint)[5];  // +8C m_aTop
    private byte _topCount;                                                 // +B4 m_byTopCount
    private uint _lastScoreTick;                                            // +B8 m_dwLastScoreTick
    private bool _scorePending;                                             // +BC m_bScorePending

    /// <summary>+60 the score of a team (0 / 1).</summary>
    public uint Score(int nTeam) => _scores[nTeam];
    /// <summary>+68 the points of a JID (0 without any).</summary>
    public uint PointsOf(uint dwJID) => _points.GetValueOrDefault(dwJID);
    /// <summary>+8C / +B4 the top five, points first.</summary>
    public IReadOnlyList<(uint Points, uint JID)> Top => _top[.._topCount];
    /// <summary>+BC a score board waits.</summary>
    public bool IsScorePending => _scorePending;
    /// <summary>The monster is one the arena spawned (its OnDead_Monster handler).</summary>
    public bool HasMonster(GameObject obj) => _monsters.ContainsKey(obj);

    /// <summary>CBattleArenaInfoPoint::vf02 (0x663B60): a pending score board goes out now.</summary>
    public override void FlushScore(Game game)
    {
        if (!_scorePending)
            return;
        SendScoreBoard(game);
        _lastScoreTick = Now;
        _scorePending = false;
    }

    /// <summary>CBattleArenaInfoPoint::vf03 (0x663B90): team 0 with more points 0, team 1 with more 1, a draw 2 (the low byte).</summary>
    public override byte GetWinner()
    {
        if (_scores[0] > _scores[1])
            return 0;
        return _scores[0] < _scores[1] ? (byte)1 : (byte)2;
    }

    /// <summary>CBattleArenaInfoPoint::vf07 (0x663DC0): a player killed by a player: 6 points, then the ticket roll.</summary>
    public override void OnPlayerKilled(Game game, CharacterObject victim, CharacterObject killer)
    {
        if (killer is not PlayerCharacter pcKiller)
            return;
        AddPoints(game, pcKiller, PlayerKillPoints);
        if (TicketDropRate != 0)
            DropTicket(game, victim, killer);
    }

    /// <summary>
    /// CBattleArenaInfoPoint::vf08 (0x663CA0): a monster of the arena killed by a player waits for
    /// its respawn (now + 1000 * its delay), leaves the monsters, its points go to the killer, then
    /// the ticket roll. An unknown monster is asserted.
    /// </summary>
    public override void OnMonsterKilled(Game game, CharacterObject monster, CharacterObject killer)
    {
        if (killer is not PlayerCharacter pcKiller)
            return;
        if (!_monsters.TryGetValue(monster, out BattleArenaNpcData? data))
        {
            Diagnostics.AssertFail("CBattleArenaInfoPoint::OnMonsterKilled: unknown monster");
            return;
        }
        uint dwPoints = data.Points;
        _respawns.Add((data, unchecked(Now + 1000 * data.RespawnSeconds)));
        _monsters.Remove(monster);
        if (dwPoints != 0)
            AddPoints(game, pcKiller, dwPoints);
        if (TicketDropRate != 0)
            DropTicket(game, monster, killer);
    }

    /// <summary>
    /// sub_663910: the score board 0x34D2 {0xFF, 0x41, the two scores, the top count, per entry the
    /// team, the name (empty for a player who is not online) and the points} to every member online.
    /// </summary>
    public void SendScoreBoard(Game game)
    {
        PlayerCharacter?[] top = new PlayerCharacter?[_topCount];
        for (int i = 0; i < _topCount; ++i)
            top[i] = game.FindPlayerByJID(_top[i].JID);
        foreach (uint dwJID in Members)
        {
            if (game.FindPlayerByJID(dwJID) is not { } pc || pc.AllocClientMsg(MsgNotify) is not { } msg)
                continue;
            msg.WriteByte(0xFF);
            msg.WriteByte(0x41);
            msg.WriteUInt32(_scores[0]);
            msg.WriteUInt32(_scores[1]);
            msg.WriteByte(_topCount);
            for (int i = 0; i < _topCount; ++i)
            {
                msg.WriteByte(GetTeam(_top[i].JID));
                msg.WriteString(top[i] is { } entry ? GetMemberName(entry) : string.Empty);
                msg.WriteUInt32(_top[i].Points);
            }
            pc.SendClientMsg(msg);
        }
    }

    /// <summary>
    /// sub_663E00: the points go to the killer (0x34D2 {0xFF, 0x40, points} to him) and his team, his
    /// total into the top five; the score board goes out unless one went out in the last 3 seconds
    /// (then it is marked pending). Nothing without points or a team.
    /// </summary>
    public void AddPoints(Game game, PlayerCharacter killer, uint dwPoints)
    {
        if (dwPoints == 0)
            return;
        uint dwJID = killer.JID;
        byte byTeam = GetTeam(dwJID);
        if (byTeam == 0xFF)
            return;
        if (killer.AllocClientMsg(MsgNotify) is { } msg)
        {
            msg.WriteByte(0xFF);
            msg.WriteByte(0x40);
            msg.WriteUInt32(dwPoints);
            killer.SendClientMsg(msg);
        }
        // The team indexes the two scores (a team above 1 writes past them in the original).
        if (byTeam < 2)
            _scores[byTeam] = unchecked(_scores[byTeam] + dwPoints);
        else
            Diagnostics.AssertFail("CBattleArenaInfoPoint::AddPoints: team " + byTeam);
        if (_points.TryGetValue(dwJID, out uint dwOld))
            dwPoints = unchecked(dwPoints + dwOld);
        _points[dwJID] = dwPoints;
        if (_topCount != 0)
        {
            UpdateTopFive(dwJID, dwPoints);
        }
        else
        {
            _topCount = 1;
            _top[0] = (dwPoints, dwJID);
        }
        uint dwTick = Now;
        if (unchecked(dwTick - _lastScoreTick) <= ScoreInterval)
        {
            _scorePending = true;
        }
        else
        {
            SendScoreBoard(game);
            _lastScoreTick = dwTick;
        }
    }

    /// <summary>
    /// sub_663F90: a known player's entry takes the new total and the walk starts above it; an
    /// unknown one is appended while there is room and the walk starts at the last entry. Every
    /// entry with fewer points moves down one place (not past the fifth). The index the walk
    /// stopped at (-1 .. 3).
    /// </summary>
    public int UpdateTopFive(uint dwJID, uint dwPoints)
    {
        int i = 0;
        if (_topCount != 0)
        {
            while (_top[i].JID != dwJID)
            {
                ++i;
                if (i >= _topCount)
                    break;
            }
            if (i < _topCount)
                _top[i--].Points = dwPoints;
        }
        byte byCount = _topCount;
        if (i == byCount)
        {
            if (byCount < 5)
            {
                _top[byCount].Points = dwPoints;
                _top[_topCount++].JID = dwJID;
            }
            --i;
        }
        for (; i >= 0; --i)
        {
            if (_top[i].Points >= dwPoints)
                break;
            if (i < 4)
                _top[i + 1] = _top[i];
            _top[i] = (dwPoints, dwJID);
        }
        return i;
    }

    /// <summary>
    /// sub_6636D0: <paramref name="nCount"/> monsters of the NPC data spawn at its place
    /// (<see cref="BattleArenaManager.SpawnArenaMonster"/> with its radius and kind flags); each
    /// gets the OnDead_Monster handler (here: it joins the monsters). Always 1.
    /// </summary>
    public int SpawnMonsters(Game game, int nCount, BattleArenaNpcData data)
    {
        NavPlace place = new((RegionId)data.RegionID, new System.Numerics.Vector3(data.X, data.Y, data.Z));
        if (nCount == 0)
            return 1;
        do
        {
            if (BattleArenaManager.SpawnArenaMonster(game, data.CodeName, place, WorldID, LayerID, data.Radius, data.KindFlags) is { } monster)
                _monsters.TryAdd(monster, data);
        }
        while (--nCount != 0);
        return 1;
    }

    /// <summary>
    /// CBattleArenaInfoPoint::vf01 (0x663530): the scores, the top count and the score board state
    /// reset; for a world of the battle arena the reward rates (BATTLE_ARENA_REWARD_WIN / _LOSE /
    /// _DRAW) and the ticket drop rate come from the world's parameters ("Invalid RefGameWorld in
    /// Battle Arena %d!!" asserted without the world), then every NPC data record of the world's
    /// code name ("No NPC Data in Battle Arena %s!!" asserted without any) of the arena's level
    /// spawns its count of monsters.
    /// </summary>
    public override void Initialize(Game game)
    {
        _topCount = 0;
        _scores[0] = 0;
        _scores[1] = 0;
        _lastScoreTick = 0;
        _scorePending = false;
        if (!Manager.HasGameWorld(WorldID))
            return;
        if (!LoadParameters(game, out string worldCodeName))
            return;
        if (Manager.FindNpcData(game, worldCodeName) is not { } npcs)
        {
            Diagnostics.Log(LogFlags.Fatal, $"No NPC Data in Battle Arena {worldCodeName}!!");
            Diagnostics.AssertFail("CBattleArenaInfoPoint::Initialize: no NPC data");
            return;
        }
        foreach (BattleArenaNpcData data in npcs)
        {
            if (data.Team == Level)
                SpawnMonsters(game, (int)data.Count, data);
        }
    }

    /// <summary>
    /// The reward rates and the ticket drop rate of the arena's world (the common part of the point
    /// and flag arenas' vf01). False (logged and asserted) without the world: the original reads on
    /// through the null reference; the port stops the set-up there.
    /// </summary>
    internal bool LoadParameters(Game game, out string worldCodeName) => LoadArenaParameters(this, game, out worldCodeName);

    internal static bool LoadArenaParameters(BattleArenaInfo arena, Game game, out string worldCodeName)
    {
        worldCodeName = string.Empty;
        if (arena.GetGameWorldRef() is not { } refWorld)
        {
            Diagnostics.Log(LogFlags.Fatal, $"Invalid RefGameWorld in Battle Arena {arena.WorldID}!!");
            Diagnostics.AssertFail("CBattleArenaInfo::Initialize: no world");
            return false;
        }
        string group = refWorld.ConfigGroupCodeName128;
        arena.SetRateFromParam(game, "BATTLE_ARENA_REWARD_WIN", group, 0);
        arena.SetRateFromParam(game, "BATTLE_ARENA_REWARD_LOSE", group, 1);
        arena.SetRateFromParam(game, "BATTLE_ARENA_REWARD_DRAW", group, 2);
        // A missing parameter leaves 0 (the point arena's local starts at 0; the flag arena's is
        // not initialised in the original).
        int nDropRate = game.RefData.GetGameWorldParamInt("BATTLE_ARENA_TICKET_DROP_RATE", group) ?? 0;
        arena.SetTicketDropRate(unchecked((byte)nDropRate));
        worldCodeName = refWorld.WorldCodeName128;
        return true;
    }

    /// <summary>
    /// CBattleArenaInfoPoint::vf04 (0x663BB0): for a world of the battle arena the base update, a
    /// pending score board once 3 s passed since the last one, then every due respawn (one monster
    /// each) leaves the list.
    /// </summary>
    public override void Update(Game game)
    {
        if (!Manager.HasGameWorld(WorldID))
            return;
        base.Update(game);
        uint dwNow = Now;
        if (_scorePending && unchecked(dwNow - _lastScoreTick) > ScoreInterval)
        {
            SendScoreBoard(game);
            _lastScoreTick = dwNow;
            _scorePending = false;
        }
        for (int i = 0; i < _respawns.Count;)
        {
            if (dwNow < _respawns[i].Tick)
            {
                ++i;
                continue;
            }
            SpawnMonsters(game, 1, _respawns[i].Data);
            _respawns.RemoveAt(i);
        }
    }
}
