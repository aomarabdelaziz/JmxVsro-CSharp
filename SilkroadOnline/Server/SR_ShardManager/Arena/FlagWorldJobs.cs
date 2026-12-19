using OpenVSRO.ShardManager.Schedules;

namespace OpenVSRO.ShardManager.Arena;

/// <summary>
/// SCHEDULE_DEF_FLAG_WORLD_PARTICIPATION (CShard_FlagWorldParticipation, vftable 0x7961d4; slots 5
/// and 7 in FlagWorld.cpp): the participation phase of the flag world. The schedule job of wave 3d
/// forwards OnBegin / OnEnd to this body.
/// </summary>
public sealed class FlagWorldParticipationJob(ShardServices services, IShardScheduleJobHost host)
{
    /// <summary>The _RefScheduleDefine code name.</summary>
    public const string DefineName = "SCHEDULE_DEF_FLAG_WORLD_PARTICIPATION";
    /// <summary>m_bWorkingStateWhenServiceStart of the constructor (0x6651e0).</summary>
    public const byte WorkingStateWhenServiceStart = 0;

    /// <summary>The flag world (g_pFlagWorldMgr).</summary>
    private FlagWorldManager FlagWorld => services.FlagWorlds;

    /// <summary>CShard_FlagWorldParticipation::OnBegin (0x66d230): the participation begins with the notice.</summary>
    public bool OnBegin()
    {
        if (host.IsDefineRunning())
            return false;
        Msg notice = host.BeginNotify(false);
        FlagWorld.BeginParticipation(notice);
        host.BroadcastNotify(notice);
        host.LogSchedule("Scheduleing : FlagWorld Request is Start ........!");
        return true;
    }

    /// <summary>CShard_FlagWorldParticipation::OnEnd (0x66d3c0): the participation ends with the notice.</summary>
    public void OnEnd(uint dwNow)
    {
        Msg notice = host.BeginNotify(false);
        FlagWorld.EndParticipation(notice);
        host.BroadcastNotify(notice);
        host.LogSchedule("Scheduleing : FlagWorld Request is End ........!");
    }
}

/// <summary>
/// SCHEDULE_DEF_FLAG_WORLD (CSahrd_FlagWorld, the original's spelling; vftable 0x796204; slots 5
/// to 7 in FlagWorld.cpp): the flag world game. Begins 5 minutes before the game: 1 minute before
/// it the game servers hear of it, at the game start the participant levels are requested.
/// </summary>
public sealed class FlagWorldGameJob(ShardServices services, IShardScheduleJobHost host)
{
    /// <summary>The _RefScheduleDefine code name.</summary>
    public const string DefineName = "SCHEDULE_DEF_FLAG_WORLD";
    /// <summary>m_bWorkingStateWhenServiceStart of the constructor (0x6652e0).</summary>
    public const byte WorkingStateWhenServiceStart = 1;

    /// <summary>+78 m_byStage: 0 begun, 1 one minute notice sent, 2 game started.</summary>
    public byte Stage { get; private set; }
    /// <summary>+7C m_dwBegin.</summary>
    public uint BeginTime { get; private set; }
    /// <summary>+80 m_dwOneMinuteLeft: begin + 240 s.</summary>
    public uint OneMinuteLeft { get; private set; }
    /// <summary>+84 m_dwGameStart: begin + 300 s.</summary>
    public uint GameStart { get; private set; }

    private FlagWorldManager FlagWorld => services.FlagWorlds;

    /// <summary>CSahrd_FlagWorld::OnBegin (0x66d520): the stage times and the 5 minute notice.</summary>
    public bool OnBegin()
    {
        if (host.IsDefineRunning())
            return false;
        uint dwBegin = host.Begin;
        BeginTime = dwBegin;
        OneMinuteLeft = dwBegin + 240;
        GameStart = dwBegin + 300;
        Msg notice = host.BeginNotify(false);
        FlagWorld.Notify5MinBeforeGame(notice);
        host.BroadcastNotify(notice);
        Stage = 0;
        host.LogSchedule("Scheduleing : FlagWorld is Start Before 5 Min ......!");
        return true;
    }

    /// <summary>
    /// CSahrd_FlagWorld::OnTick (0x66d6c0): after the one minute mark the 1 minute notice (state
    /// 2), after the game start the level request.
    /// </summary>
    public bool OnTick(uint dwNow)
    {
        if (dwNow > OneMinuteLeft && Stage == 0)
        {
            Msg notice = host.BeginNotify(true);
            FlagWorld.Notify1MinBeforeGame(notice);
            host.BroadcastNotify(notice);
            Stage = 1;
            Log.Printf(ShardScheduleLog.Flags(services), "Scheduleing : FlagWorld is Start Before 1 Min ......!");
        }
        if (dwNow > GameStart && Stage == 1)
        {
            FlagWorld.RequestParticipantLevels();
            Stage = 2;
            Log.Printf(ShardScheduleLog.Flags(services), "Scheduleing : FlagWorld is Start ......!");
        }
        return true;
    }

    /// <summary>CSahrd_FlagWorld::OnEnd (0x66d810): the game ends with the notice.</summary>
    public void OnEnd(uint dwNow)
    {
        Msg notice = host.BeginNotify(false);
        FlagWorld.EndGame(notice);
        host.BroadcastNotify(notice);
        host.LogSchedule("Scheduleing : FlagWorld is End ......!");
    }
}
