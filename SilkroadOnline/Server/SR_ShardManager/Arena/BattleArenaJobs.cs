using OpenVSRO.ShardManager.Schedules;

namespace OpenVSRO.ShardManager.Arena;

/// <summary>The _RefScheduleDefine code names of the battle arena jobs (ShardScheduleJob.cpp).</summary>
public static class BattleArenaDefines
{
    public const string RandomParticipation = "SCHEDULE_DEF_BATTLE_ARENA_RANDOM_PARTICIPATION";
    public const string Random = "SCHEDULE_DEF_BATTLE_ARENA_RANDOM";
    public const string PartyParticipation = "SCHEDULE_DEF_BATTLE_ARENA_PARTY_PARTICIPATION";
    public const string Party = "SCHEDULE_DEF_BATTLE_ARENA_PARTY";
    public const string GuildParticipation = "SCHEDULE_DEF_BATTLE_ARENA_GUILD_PARTICIPATION";
    public const string Guild = "SCHEDULE_DEF_BATTLE_ARENA_GUILD";
    public const string JobParticipation = "SCHEDULE_DEF_BATTLE_ARENA_JOB_PARTICIPATION";
    public const string Job = "SCHEDULE_DEF_BATTLE_ARENA_JOB";
    public const string MatchPoint = "SCHEDULE_DEF_BATTLE_ARENA_MATCH_POINT";
    public const string MatchFlag = "SCHEDULE_DEF_BATTLE_ARENA_MATCH_FLAG";

    /// <summary>The participation define of the kind (0 random, 1 party, 2 guild, 3 job).</summary>
    public static string ParticipationOf(byte byKind) => byKind switch
    {
        0 => RandomParticipation,
        1 => PartyParticipation,
        2 => GuildParticipation,
        _ => JobParticipation,
    };

    /// <summary>The game define of the kind.</summary>
    public static string GameOf(byte byKind) => byKind switch
    {
        0 => Random,
        1 => Party,
        2 => Guild,
        _ => Job,
    };
}

/// <summary>
/// The participation phase of a battle arena kind (CShard_BattleArenaScheduleParticipation,
/// vftable 0x796d04; the Random / Party / Guild / Job Participation leaves set the kind; slots 5
/// to 7 in BattleArena.cpp). A "let's participate" notice goes out every 10 minutes.
/// </summary>
public sealed class BattleArenaParticipationJob(ShardServices services, IShardScheduleJobHost host, byte byKind)
{
    /// <summary>m_bWorkingStateWhenServiceStart of the constructor (0x677de0).</summary>
    public const byte WorkingStateWhenServiceStart = 0;
    /// <summary>The ms between two "let's participate" notices.</summary>
    public const uint NoticeInterval = 600000;

    /// <summary>+78 m_dwRunning.</summary>
    public uint Running { get; private set; }
    /// <summary>+80 m_dwNoticeTick.</summary>
    public uint NoticeTick { get; private set; }
    /// <summary>+88 m_byKind: 0 random, 1 party, 2 guild, 3 job.</summary>
    public byte Kind => byKind;

    /// <summary>GetTickCount. Not in the original: a test hook.</summary>
    internal Func<uint> TickCount { get; set; } = static () => (uint)Environment.TickCount64;

    private BattleArenaManager Arena => services.BattleArenas;

    /// <summary>CShard_BattleArenaScheduleParticipation::OnBegin (0x677e50): the participation begins with the notice.</summary>
    public bool OnBegin()
    {
        if (host.IsDefineRunning())
            return false;
        Running = 1;
        NoticeTick = TickCount();
        Msg notice = host.BeginNotify(false);
        Arena.WriteParticipationStarted(notice, byKind);
        host.BroadcastNotify(notice);
        host.LogSchedule($"Scheduleing : BattleArena({byKind}) Request is Start ......!");
        return true;
    }

    /// <summary>CShard_BattleArenaScheduleParticipation::OnTick (0x678000): every 10 minutes the "let's participate" notice (state 2).</summary>
    public bool OnTick(uint dwNow)
    {
        if (Running == 0)
            return true;
        uint dwTick = TickCount();
        if (dwTick - NoticeTick > NoticeInterval)
        {
            Msg notice = host.BeginNotify(true);
            BattleArenaManager.WriteLetsParticipate(notice, byKind);
            host.BroadcastNotify(notice);
            NoticeTick = dwTick;
        }
        return true;
    }

    /// <summary>CShard_BattleArenaScheduleParticipation::OnEnd (0x6780e0): the participation ends with the notice.</summary>
    public void OnEnd(uint dwNow)
    {
        Running = 0;
        Msg notice = host.BeginNotify(false);
        Arena.WriteParticipationEnded(notice, byKind);
        host.BroadcastNotify(notice);
        host.LogSchedule($"Scheduleing : BattleArena({byKind}) Request is End ......!");
    }
}

/// <summary>
/// The game of a battle arena kind (CShard_BattleArenaSchedule, vftable 0x796d34; the Random /
/// Party / Guild / Job leaves set the kind; slots 5 to 7 in BattleArena.cpp). Begins 5 minutes
/// before the game; at the game start the registered players are checked, near the end the game
/// servers stop the resurrection and the play.
/// </summary>
public sealed class BattleArenaGameJob(ShardServices services, IShardScheduleJobHost host, byte byKind)
{
    /// <summary>m_bWorkingStateWhenServiceStart of the constructor (0x678250).</summary>
    public const byte WorkingStateWhenServiceStart = 1;

    /// <summary>+78 m_dwRunning: 1 from the game start.</summary>
    public uint Running { get; private set; }
    /// <summary>+7C m_bEndPlaySent.</summary>
    public bool EndPlaySent { get; private set; }
    /// <summary>+80 m_dwCheckTick.</summary>
    public uint CheckTick { get; private set; }
    /// <summary>+84 m_dwCheckInterval: ms; 60000, 1000 in the last minute.</summary>
    public uint CheckInterval { get; private set; }
    /// <summary>+88 m_byKind.</summary>
    public byte Kind => byKind;
    /// <summary>+8C m_bStopResurrectSent.</summary>
    public bool StopResurrectSent { get; private set; }
    /// <summary>+90 m_byStage: 0 begun, 1 one minute notice sent, 2 game started.</summary>
    public byte Stage { get; private set; }
    /// <summary>+94 m_dwBegin.</summary>
    public uint BeginTime { get; private set; }
    /// <summary>+98 m_dwOneMinuteLeft: begin + 240 s.</summary>
    public uint OneMinuteLeft { get; private set; }
    /// <summary>+9C m_dwGameStart: begin + 300 s.</summary>
    public uint GameStart { get; private set; }

    /// <summary>GetTickCount. Not in the original: a test hook.</summary>
    internal Func<uint> TickCount { get; set; } = static () => (uint)Environment.TickCount64;

    private BattleArenaManager Arena => services.BattleArenas;

    /// <summary>CShard_BattleArenaSchedule::OnBegin (0x6782c0): the stage times and the 5 minute notice.</summary>
    public bool OnBegin()
    {
        if (host.IsDefineRunning())
            return false;
        uint dwBegin = host.Begin;
        BeginTime = dwBegin;
        OneMinuteLeft = dwBegin + 240;
        GameStart = dwBegin + 300;
        Stage = 0;
        Msg notice = host.BeginNotify(false);
        BattleArenaManager.Write5MinRemain(notice, byKind);
        host.BroadcastNotify(notice);
        host.LogSchedule($"Scheduleing : BattleArena({byKind}) is Start Before 5 Min......!");
        return true;
    }

    /// <summary>
    /// CShard_BattleArenaSchedule::OnTick (0x678480): the 1 minute notice, at the game start the
    /// play time and the check of the players; then, once the check interval has passed, the stop
    /// of the resurrection (under 25 s left) and the end of the play (under 15 s). The notices go
    /// out as state 2.
    /// </summary>
    public bool OnTick(uint dwNow)
    {
        if (dwNow > OneMinuteLeft && Stage == 0)
        {
            Msg notice = host.BeginNotify(true);
            BattleArenaManager.Write1MinRemain(notice, byKind);
            host.BroadcastNotify(notice);
            Stage = 1;
            Log.Printf(ShardScheduleLog.Flags(services), $"Scheduleing : BattleArena({byKind}) is Start Before 1 Min......!");
        }
        if (dwNow > GameStart && Stage == 1)
        {
            Running = 1;
            EndPlaySent = false;
            CheckInterval = 60000;
            CheckTick = TickCount();
            // The play time: ms from the game start to the end of the period.
            Arena.SetParticipationTime(1000 * (host.End - GameStart));
            Arena.CheckAndGo(byKind);
            Stage = 2;
            Log.Printf(ShardScheduleLog.Flags(services), $"Scheduleing : BattleArena({byKind}) is Start ......!");
        }
        // The check tick is not renewed: once the interval has passed, every tick checks.
        if (Running == 1 && Stage == 2 && !EndPlaySent && TickCount() - CheckTick > CheckInterval)
        {
            uint dwRemain = GetRemainSeconds(dwNow);
            if (dwRemain < 60)
                CheckInterval = 1000;
            if (!StopResurrectSent && dwRemain < 25)
            {
                Msg notice = host.BeginNotify(true);
                BattleArenaManager.WriteStopResurrect(notice, byKind);
                host.BroadcastNotify(notice);
                StopResurrectSent = true;
            }
            if (dwRemain < 15)
            {
                Msg notice = host.BeginNotify(true);
                BattleArenaManager.WriteEndPlay(notice, byKind);
                host.BroadcastNotify(notice);
                EndPlaySent = true;
            }
        }
        return true;
    }

    /// <summary>CShard_BattleArenaSchedule::OnEnd (0x678720): the game ends with the notice.</summary>
    public void OnEnd(uint dwNow)
    {
        Running = 0;
        Msg notice = host.BeginNotify(false);
        Arena.OnScheduledGameEnd(notice, byKind);
        host.BroadcastNotify(notice);
        host.LogSchedule($"Scheduleing : BattleArena({byKind}) is End ......!");
    }

    /// <summary>CShard_BattleArenaSchedule::GetRemainSeconds (0x678890): end of the period - now (unsigned).</summary>
    public uint GetRemainSeconds(uint dwNow) => unchecked(host.End - dwNow);
}

/// <summary>
/// A battle arena match type is open while its period runs (CShard_BattleArenaMatchSchedule,
/// vftable 0x796414; the MatchPoint (1) / MatchFlag (2) leaves set the type; slots 5 and 7 in
/// BattleArena.cpp).
/// </summary>
public sealed class BattleArenaMatchJob(ShardServices services, IShardScheduleJobHost host, byte byMatchType)
{
    /// <summary>m_bWorkingStateWhenServiceStart of the constructor (0x665e80).</summary>
    public const byte WorkingStateWhenServiceStart = 0;
    /// <summary>The match type of SCHEDULE_DEF_BATTLE_ARENA_MATCH_POINT.</summary>
    public const byte MatchPoint = 1;
    /// <summary>The match type of SCHEDULE_DEF_BATTLE_ARENA_MATCH_FLAG.</summary>
    public const byte MatchFlag = 2;

    /// <summary>+78 m_byMatchType: 1 score / point, 2 flag.</summary>
    public byte MatchType => byMatchType;

    /// <summary>CShard_BattleArenaMatchSchedule::OnBegin (0x6788c0): the match type is switched on.</summary>
    public bool OnBegin()
    {
        if (host.IsDefineRunning())
            return false;
        services.BattleArenas.SetMatchActive(byMatchType, 1);
        host.LogSchedule(null);
        return true;
    }

    /// <summary>CShard_BattleArenaMatchSchedule::OnEnd (0x678a20): the match type is switched off.</summary>
    public void OnEnd(uint dwNow)
    {
        services.BattleArenas.SetMatchActive(byMatchType, 0);
        host.LogSchedule(null);
    }
}
