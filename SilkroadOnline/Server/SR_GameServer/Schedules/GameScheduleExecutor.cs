using JmxVsro.BSLib.NewSchedule;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Schedules;

/// <summary>
/// CGame_ScheduleExecutor (GameScheduleExecutor.cpp, vftable 0xB07340; the static
/// g_GameScheduleExecutor, here the game's <see cref="Game.Schedules"/>): the game server's
/// schedule jobs. The shard manager runs the schedules and sends their begin, update and end as
/// 0x34FE (<see cref="OnMsg34FE"/>); the game ticks the running jobs every frame
/// (<see cref="ScheduleExecutor.TickAllJobs"/>).
/// </summary>
public sealed class GameScheduleExecutor(Game game) : ScheduleExecutor
{
    /// <summary>The shard manager's schedule notice.</summary>
    public const ushort MsgScheduleNotify = 0x34FE;

    /// <summary>+14 m_dw14: EnableScheduleJobLogFatal (InitializeGame).</summary>
    public bool EnableLogFatal { get; set; }

    /// <summary>
    /// The level of the schedule log lines of the jobs (GameSJ_ScheduleLogLevel, inlined in their
    /// slots 5 / 7): fatal (0x2000001) with <see cref="EnableLogFatal"/>, else 0.
    /// </summary>
    public uint LogLevel => EnableLogFatal ? 0x2000001u : 0u;

    /// <summary>
    /// CGame_ScheduleExecutor::Dispatch (vf00, 0x676C90): by the state 0 the end, 1 the begin, 2 the
    /// update of the job, without a message; another state asserts.
    /// </summary>
    public override void Dispatch(ScheduleInfo info)
    {
        switch (info.State)
        {
            case 0:
                EndScheduleJob(info, null);
                break;
            case 1:
                BeginScheduleJob(info, null);
                break;
            case 2:
                UpdateScheduleJob(info, null);
                break;
            default:
                Diagnostics.AssertFail("CGame_ScheduleExecutor::Dispatch: state " + info.State);
                break;
        }
    }

    /// <summary>
    /// sub_676CF0: a running copy of the registered job of the define gets the info and the
    /// message (OnBeginMsg), then starts (AddJob). Logged false without the registered job or the
    /// copy; a schedule ID that runs already or a job that does not start is logged ("Instance
    /// Schedule Job Insert FAiled") and dropped, true.
    /// </summary>
    public bool BeginScheduleJob(ScheduleInfo info, Msg? msg)
    {
        if (FindRegisteredJob(info.Define) is not { } prototype)
        {
            Diagnostics.Log(0x2000001, "ScheduleExecutor : Don't Exist ScheduleJob - " + info.Define);
            return false;
        }
        if (prototype.CreateInstance() is not GameScheduleJob job)
        {
            Diagnostics.Log(0x2000001, "ScheduleExecutor : Instance Schedule Job Allocation Failed - " + info.Define);
            return false;
        }
        // Several IDs can use one prototype: each copy belongs to its own entry.
        prototype.Instance = null;
        job.SetScheduleInfo(info);
        job.OnBeginMsg(msg);
        if (FindJob(info.ScheduleID) != null || !AddJob(job, info))
            Diagnostics.Log(0x2000001, "ScheduleExecutor : Instance Schedule Job Insert FAiled - " + info.Define);
        return true;
    }

    /// <summary>
    /// sub_676DB0: the running job of the schedule ID gets the message (OnEndMsg) and ends
    /// (EndJob). Logged false without the job.
    /// </summary>
    public bool EndScheduleJob(ScheduleInfo info, Msg? msg)
    {
        if (FindJob(info.ScheduleID) is not GameScheduleJob job)
        {
            Diagnostics.Log(0x2000001, $"ScheduleExecutor : Find Failed In Schedule Exe - End(STATE) {info.Define}(DEFINE) {unchecked((int)info.ScheduleID)}(SCHIDX)");
            return false;
        }
        job.OnEndMsg(msg);
        EndJob(info.ScheduleID, info);
        return true;
    }

    /// <summary>sub_676E30: the running job of the schedule ID gets the message (OnUpdateMsg). Logged false without the job.</summary>
    public bool UpdateScheduleJob(ScheduleInfo info, Msg? msg)
    {
        if (FindJob(info.ScheduleID) is not GameScheduleJob job)
        {
            Diagnostics.Log(0x2000001, $"ScheduleExecutor : Find Failed In Schedule Exe - Update(STATE) {info.Define}(DEFINE) {unchecked((int)info.ScheduleID)}(SCHIDX)");
            return false;
        }
        job.OnUpdateMsg(msg);
        return true;
    }

    /// <summary>
    /// sub_676AA0 (0x34FE of the shard manager, GameMsg_34FE_ScheduleNotify): {DWORD group ID,
    /// DWORD schedule ID, DWORD begin, DWORD end, DWORD state, string define}, then the job's
    /// fields: state 0 ends, 1 begins, 2 updates the job with the message; another state asserts.
    /// </summary>
    public bool OnMsg34FE(Msg msg)
    {
        ScheduleInfo info = new()
        {
            GroupID = msg.ReadUInt32(),
            ScheduleID = msg.ReadUInt32(),
            Begin = msg.ReadUInt32(),
            End = msg.ReadUInt32(),
            State = unchecked((int)msg.ReadUInt32()),
        };
        info.Define = msg.ReadString();
        switch (info.State)
        {
            case 0:
                return EndScheduleJob(info, msg);
            case 1:
                return BeginScheduleJob(info, msg);
            case 2:
                return UpdateScheduleJob(info, msg);
            default:
                Diagnostics.AssertFail("CGame_ScheduleExecutor::OnMsg34FE: state " + info.State);
                msg.SkipRemaining();
                return true;
        }
    }

    /// <summary>
    /// The schedule part of CGame::InitializeGame (Game.cpp:3546): the log level, the job list
    /// (logged false when it cannot be made) and, for an empty list, the default jobs.
    /// </summary>
    public bool Initialize(bool bEnableLogFatal)
    {
        EnableLogFatal = bEnableLogFatal;
        if (!CreateJobList())
        {
            Diagnostics.Log(0x2000001, "Failed to initialize game schedule job list");
            return false;
        }
        if (JobList!.Count == 0)
            RegisterDefaultJobs();
        return true;
    }

    /// <summary>
    /// CGame_ScheduleExecutor::RegisterDefaultJobs (sub_676490): the prototypes of the twenty game
    /// jobs in the original's order; a failed registration is logged.
    /// </summary>
    public void RegisterDefaultJobs()
    {
        Register(new SpecialGoodsSellingJob(game), "CGameSJ_SpecialGoodsSelling");
        Register(new SiegeRequestPeriodJob(game), "CGameSJ_SiegeRequestPeriod");
        Register(new SiegePeriodJob(game), "CGameSJ_SiegePeriod");
        Register(new SiegeTaxPeriodJob(game), "CGame_SiegeTaxPeriod");
        Register(new RocJob(game), "CGameSJ_Roc");
        Register(new ChinsTombJob(game), "CGameSJ_ChinsTomb");
        Register(new TempleOfSelkisAndNeithGateJob(game), "CGameSJ_TempleOfSelkisAndNeithGate");
        Register(new TempleOfAnubisAndIsisGateJob(game), "CGameSJ_TempleOfAnubisAndIsisGate");
        Register(new TempleOfHaroerisGateJob(game), "CGameSJ_TempleOfHaroerisGate");
        Register(new FlagWorldParticipationJob(game), "CGameSJ_FlagWorldParticipation");
        Register(new FlagWorldJob(game), "CGameSJ_FlagWorld");
        Register(new BattleArenaParticipationJob(game, BattleArenaScheduleDefines.RandomParticipation), "CGame_BattleArenaRandomParticipation");
        Register(new BattleArenaScheduleJob(game, BattleArenaScheduleDefines.Random), "CGame_BattleArenaRandom");
        Register(new BattleArenaParticipationJob(game, BattleArenaScheduleDefines.PartyParticipation), "CGame_BattleArenaPartyParticipation");
        Register(new BattleArenaScheduleJob(game, BattleArenaScheduleDefines.Party), "CGame_BattleArenaParty");
        Register(new BattleArenaParticipationJob(game, BattleArenaScheduleDefines.GuildParticipation), "CGame_BattleArenaGuildParticipation");
        Register(new BattleArenaScheduleJob(game, BattleArenaScheduleDefines.Guild), "CGame_BattleArenaGuild");
        Register(new BattleArenaParticipationJob(game, BattleArenaScheduleDefines.JobParticipation), "CGame_BattleArenaJobParticipation");
        Register(new BattleArenaScheduleJob(game, BattleArenaScheduleDefines.Job), "CGame_BattleArenaJob");
        Register(new EUBusinessEventJob(game), "CGmaeSJ_EUBusinessEventUpdate");
    }

    private void Register(GameScheduleJob job, string name)
    {
        if (!RegisterJob(job))
            Diagnostics.Log(0x2000001, $"ScheduleExecutor : {name} Default ScheduleJob Register Failed !!!");
    }
}
