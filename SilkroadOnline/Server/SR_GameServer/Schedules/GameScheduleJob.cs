using JmxVsro.BSLib.NewSchedule;
using JmxVsro.BSLib.Util;
using JmxVsro.GameServer.Util;

namespace JmxVsro.GameServer.Schedules;

/// <summary>
/// IGame_ScheduleJob (vftable 0xB07310, GameSJ_TempleOfSelkisAndNeithGate.h): the base of the game
/// server's schedule jobs. A registered job is the prototype of its define; the executor runs a
/// copy per schedule ID. Slots 8 .. 10 take the shard manager's begin, update and end messages
/// (none when the job is dispatched locally); the base reads nothing.
/// </summary>
/// <remarks>
/// The jobs take the <see cref="Game"/> in their constructor: the slots of the schedule library
/// have no game argument (as the game event handlers, see Events\EventHandlers.cs).
/// </remarks>
public abstract class GameScheduleJob : ScheduleJob
{
    /// <summary>The game whose systems the job drives.</summary>
    protected Game Game { get; }

    /// <summary>The job of <paramref name="define"/> (SetDefineName).</summary>
    protected GameScheduleJob(Game game, string define)
    {
        Game = game;
        SetDefineName(define);
    }

    /// <summary>Slot 2: a new job of the same class (kept in <see cref="ScheduleJob.Instance"/>).</summary>
    public sealed override ScheduleJob CreateInstance() => Instance = CreateCopy();

    /// <summary>The new job of slot 2.</summary>
    protected abstract GameScheduleJob CreateCopy();

    /// <summary>Slot 3 (0x675400): the running copy is dropped.</summary>
    public sealed override void DeleteInstance() => Instance = null;

    /// <summary>Slot 4 (0x5ECFD0): true.</summary>
    public override bool CanBegin() => true;

    /// <summary>Slot 6 (0x677A00): true.</summary>
    public override bool OnTick(DateTime32 now) => true;

    /// <summary>Slot 8: the begin message (null when there is none). The base reads nothing.</summary>
    public virtual void OnBeginMsg(Msg? msg)
    {
    }

    /// <summary>Slot 9: the update message (null when there is none). The base reads nothing.</summary>
    public virtual void OnUpdateMsg(Msg? msg)
    {
    }

    /// <summary>Slot 10: the end message (null when there is none). The base reads nothing.</summary>
    public virtual void OnEndMsg(Msg? msg)
    {
    }

    /// <summary>The level of the schedule log lines (<see cref="GameScheduleExecutor.LogLevel"/>).</summary>
    protected uint LogLevel => Game.Schedules.LogLevel;

    /// <summary>
    /// The start / end line of a job ("Scheduleing : %s is Start !" / "End !") at the schedule log
    /// level, then the schedule log row.
    /// </summary>
    protected void LogState(string line)
    {
        Diagnostics.Log(LogLevel, line);
        LogSchedule();
    }

    /// <summary>
    /// GameSJ_LogSchedule (the _LogSchedule of slots 5 / 7): "SR_GameServer", the server body ID
    /// (-1 without the body), the define, the schedule ID and "Start" for a begin, else "End".
    /// </summary>
    protected void LogSchedule()
    {
        uint dwServerID = ServerArch.SelfBody is { } self ? self.Id : uint.MaxValue;
        Game.Services.Log.LogSchedule("SR_GameServer", dwServerID, Info.Define, Info.ScheduleID, Info.State == 1 ? "Start" : "End");
    }

    /// <summary>"ScheduleJob : Msg is NULL - %s(State) %s(Define)" at <paramref name="dwLevel"/>.</summary>
    protected void LogNoMsg(uint dwLevel, string state) =>
        Diagnostics.Log(dwLevel, $"ScheduleJob : Msg is NULL - {state}(State) {Info.Define}(Define)");

    /// <summary>0x300C {WORD kind} to every player of the game worlds (BroadcastWorldNotify).</summary>
    protected void BroadcastWorldNotify(ushort wKind) =>
        Game.Worlds.Broadcast(Game.Map.Multicast, new Msg(MsgWorldNotify).WriteUInt16(wKind));

    /// <summary>The world notice of the game (MSG_TEMPLE_WORLD_NOTIFY).</summary>
    public const ushort MsgWorldNotify = 0x300C;
}
