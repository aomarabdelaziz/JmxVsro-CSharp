using JmxVsro.GameServer.Objects;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Social.Guilds;

// CGuildManager (Guild.cpp:2778, 2899 .. 2962): the master election check of the game DB
// (AQ_GuildQuery) and its answer.
public sealed partial class GuildManager
{
    /// <summary>GUILD_ELECTION_RESULT_FAILED: the return value of a failed election check.</summary>
    public const int ElectionResultFailed = -1000;

    /// <summary>
    /// GameDBJob_Post (job, 0) of an AQ_GuildQuery: the first overlap task of the main process;
    /// tests set it and run the job by hand. False when it is not posted.
    /// </summary>
    public Func<GuildQueryJob, bool>? QueryPoster { get; set; }

    private bool PostQuery(GuildQueryJob job)
    {
        if (QueryPoster != null)
            return QueryPoster(job);
        GameServices services = _game.Services;
        if (!services.HasMain)
            return false;
        GameMainProcess main = services.Main;
        return main.PostJobToTask(job, main.OverlapTasks[0]);
    }

    private GuildQueryJob NewQueryJob() =>
        GuildQueryJob.Create(this, _game.Services.HasMain ? _game.Services.Main.MainTask : null, _game.Services.Queries, _game.CountQuery);

    /// <summary>CGuildManager::OnQueryDone (sub_5C7F10): the election check's answer or failure.</summary>
    public void OnQueryDone(GuildQueryJob job, bool bSucceeded)
    {
        if (bSucceeded)
            OnElectionCheckDone(job);
        else
            OnElectionCheckFailed(job);
    }

    /// <summary>
    /// CGuildManager::OnElectionCheckDone (sub_5C7F40): the player of the JID (none asserts); the
    /// result -1000 asserts, logs and answers 0xB105 error 2; 0 answers error 0x4C33; 1 starts the
    /// job 21 of the guild (a failed one logs and answers error 2); another result asserts.
    /// </summary>
    public void OnElectionCheckDone(GuildQueryJob job)
    {
        if (job.Kind != GuildQueryJob.KindElectionCheck)
        {
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckDone: kind " + job.Kind);
            return;
        }
        if (_game.FindPlayerByJID(job.JID) is not { } pc)
        {
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckDone: player");
            return;
        }
        int nResult = job.Result;
        if (nResult == ElectionResultFailed)
        {
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckDone: failed");
            Diagnostics.Log(LogFlags.FatalToFile, $"AsyncQuery GUILD FAILED!! QUERY TYPE[{job.Kind}], RESULT[{job.Result}]");
            pc.SendError(GuildOpcodes.ElectionAck, GuildError.Failed);
            return;
        }
        if (nResult == 0)
        {
            pc.SendError(GuildOpcodes.ElectionAck, GuildError.Election);
            return;
        }
        if (nResult != 1)
        {
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckDone: result " + nResult);
            return;
        }
        if (SendGuildJobReq(pc.GuildID, null, pc, 21, 0) != 0)
            return;
        Diagnostics.Log(LogFlags.FatalToFile, $"SendOlappedGuildJobReqToSM FAILED!! JOBID[{21}], REQUEST GUILD[{pc.GuildID}]");
        pc.SendError(GuildOpcodes.ElectionAck, GuildError.Failed);
    }

    /// <summary>CGuildManager::OnElectionCheckFailed (sub_5C8000): the player of the JID (none asserts) gets 0xB105 error 2.</summary>
    public void OnElectionCheckFailed(GuildQueryJob job)
    {
        if (job.Kind != GuildQueryJob.KindElectionCheck)
        {
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckFailed: kind " + job.Kind);
            return;
        }
        if (_game.FindPlayerByJID(job.JID) is not { } pc)
            Diagnostics.AssertFail("CGuildManager::OnElectionCheckFailed: player");
        else
            pc.SendError(GuildOpcodes.ElectionAck, GuildError.Failed);
    }
}
