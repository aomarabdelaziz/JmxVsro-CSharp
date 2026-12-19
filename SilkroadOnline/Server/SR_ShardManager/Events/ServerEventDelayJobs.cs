namespace OpenVSRO.ShardManager.Events;

/// <summary>The types of the delayed jobs (CServerEventDelayJob::TYPE_*), logged when a job fails.</summary>
public static class ServerEventDelayJobTypes
{
    public const byte None = 0;
    public const byte CompletionAndReward = 1;
    public const byte RollbackReward = 2;
    public const byte CheckEndServerEvent = 3;
    public const byte WaitRegisterServerEvent = 4;
}

/// <summary>
/// A delayed job of the server event manager (CServerEventDelayJob, ServerEvent.cpp; base vftable
/// 0x796e50): the type, the event and the delay in seconds from its start (CDateTime seconds).
/// The C++ jobs come from per-class pools and are reset by Release; here a job is a plain object
/// that is dropped once it ran (a job never runs twice, so the double-release line of the pools
/// cannot appear and is not kept).
/// </summary>
public abstract class ServerEventDelayJob
{
    /// <summary>+04 TYPE_*.</summary>
    public byte Type { get; private set; }
    /// <summary>+08 the server event.</summary>
    public uint ServerEventID { get; private set; } = uint.MaxValue;
    /// <summary>+0C the delay in seconds (CTimeSpan; may be negative: due at once).</summary>
    public long Delay { get; private set; }
    /// <summary>+10 the start (CDateTime seconds).</summary>
    public long Start { get; private set; }

    /// <summary>The time the job is due: start + delay (the SM-137 order of the heap).</summary>
    public long Deadline => Start + Delay;

    /// <summary>0x679990: the type, the event and the delay in seconds, started at <paramref name="now"/>.</summary>
    protected void Init(byte byType, long lDelay, uint dwServerEventID, long now)
    {
        Type = byType;
        ServerEventID = dwServerEventID;
        Delay = lDelay;
        Start = now;
    }

    /// <summary>0x679a10: the delay since the start has passed.</summary>
    public bool IsDue(long now) => !(now < Start + Delay);

    /// <summary>The work of the job (CServerEventMgr::ProcessingDelayJob_*).</summary>
    public abstract bool Execute(ServerEventManager manager);
}

/// <summary>The reward of a completed event (CServerEventDelayJob_CompletionAndReward; Execute 0x679b80).</summary>
public sealed class ServerEventCompletionAndRewardJob : ServerEventDelayJob
{
    /// <summary>+38 RefServerEvent b50 (1 everybody, 2 the user).</summary>
    public byte RewardTarget { get; private set; } = 0xFF;
    /// <summary>+3C the user of the completion.</summary>
    public uint UserJID { get; private set; } = uint.MaxValue;

    /// <summary>ServerEventDelayJob_InitCompletionAndReward (0x679b40).</summary>
    public ServerEventCompletionAndRewardJob(long lDelay, uint dwServerEventID, byte byRewardTarget, uint dwUserJID, long now)
    {
        Init(ServerEventDelayJobTypes.CompletionAndReward, lDelay, dwServerEventID, now);
        RewardTarget = byRewardTarget;
        UserJID = dwUserJID;
    }

    /// <inheritdoc/>
    public override bool Execute(ServerEventManager manager) =>
        manager.ProcessCompletionAndReward(ServerEventID, RewardTarget, UserJID);
}

/// <summary>The end of a granted reward (CServerEventDelayJob_RollbackReward; Execute 0x679d00).</summary>
public sealed class ServerEventRollbackRewardJob : ServerEventDelayJob
{
    /// <summary>+38 the reward.</summary>
    public uint RewardID { get; private set; } = uint.MaxValue;

    /// <summary>ServerEventDelayJob_InitRollbackReward (0x679cc0).</summary>
    public ServerEventRollbackRewardJob(long lDelay, uint dwServerEventID, uint dwRewardID, long now)
    {
        Init(ServerEventDelayJobTypes.RollbackReward, lDelay, dwServerEventID, now);
        RewardID = dwRewardID;
    }

    /// <inheritdoc/>
    public override bool Execute(ServerEventManager manager) => manager.ProcessRollbackReward(ServerEventID, RewardID);
}

/// <summary>The end of a running event (CServerEventDelayJob_CheckEndServerEvent; Execute 0x679e50).</summary>
public sealed class ServerEventCheckEndJob : ServerEventDelayJob
{
    /// <summary>ServerEventDelayJob_InitCheckEnd (0x679e30).</summary>
    public ServerEventCheckEndJob(long lDelay, uint dwServerEventID, long now) =>
        Init(ServerEventDelayJobTypes.CheckEndServerEvent, lDelay, dwServerEventID, now);

    /// <inheritdoc/>
    public override bool Execute(ServerEventManager manager) => manager.ProcessCheckEndServerEvent(ServerEventID);
}

/// <summary>The begin of an event that has not started yet (CServerEventDelayJob_WaitRegisterServerEvent; Execute 0x679fd0).</summary>
public sealed class ServerEventWaitRegisterJob : ServerEventDelayJob
{
    /// <summary>+38 the event, bound to its record, that is registered when the job is due.</summary>
    public ServerEvent Event { get; }

    /// <summary>0x679f80.</summary>
    public ServerEventWaitRegisterJob(ServerEvent serverEvent, uint dwServerEventID, long lDelay, long now)
    {
        Init(ServerEventDelayJobTypes.WaitRegisterServerEvent, lDelay, dwServerEventID, now);
        Event = serverEvent;
    }

    /// <inheritdoc/>
    public override bool Execute(ServerEventManager manager) => manager.ProcessWaitRegisterServerEvent(Event);
}
