using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.BSLib.Util;
using OpenVSRO.ShardManager.Arena;
using OpenVSRO.ShardManager.Temples;

namespace OpenVSRO.ShardManager.Schedules;

/// <summary>
/// A schedule job whose slots 5 to 7 live in a body of another area (the temple gates, the battle
/// arena and the flag world; wave 3c): the body is created with the job as its
/// <see cref="IShardScheduleJobHost"/> and OnBegin / OnTick / OnEnd are forwarded to it.
/// </summary>
public abstract class ShardBodyScheduleJob<TBody>(ShardServices services, string define, byte byWorkingStateWhenServiceStart)
    : ShardScheduleJob(services, define, byWorkingStateWhenServiceStart) where TBody : class
{
    private TBody? _body;

    /// <summary>The body of the job (made on first use).</summary>
    public TBody Body => _body ??= CreateBody();

    /// <summary>A new body with this job as its host.</summary>
    protected abstract TBody CreateBody();
}

// ---------------------------------------------------------------------------------------------
// Temple gates (ShardTempleGate.cpp)

/// <summary>SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH, flag 1 (CShardSJ_TempleOfSelkisAndNeithGate).</summary>
public sealed class SelkisAndNeithGateScheduleJob(ShardServices services)
    : ShardBodyScheduleJob<SelkisAndNeithGateJob>(services, SelkisAndNeithGateJob.DefineName, TempleGateJob.WorkingStateWhenServiceStart)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_TempleOfSelkisAndNeithGate";
    /// <inheritdoc/>
    protected override SelkisAndNeithGateJob CreateBody() => new(Services, this);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new SelkisAndNeithGateScheduleJob(Services);

    /// <summary>SetScheduleInfo (slot 1, 0x65fe00): the info, then no open layers.</summary>
    public override bool SetScheduleInfo(ScheduleInfo info)
    {
        base.SetScheduleInfo(info);
        return Body.SetScheduleInfo();
    }

    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>SCHEDULE_DEF_EGYPT_TEMPLE_OF_ANUBIS_AND_ISIS, flag 1 (CShardSJ_TempleOfAnubisAndIsisGate).</summary>
public sealed class AnubisAndIsisGateScheduleJob(ShardServices services)
    : ShardBodyScheduleJob<AnubisAndIsisGateJob>(services, AnubisAndIsisGateJob.DefineName, TempleGateJob.WorkingStateWhenServiceStart)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_TempleOfAnubisAndIsisGate";
    /// <inheritdoc/>
    protected override AnubisAndIsisGateJob CreateBody() => new(Services, this);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new AnubisAndIsisGateScheduleJob(Services);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>SCHEDULE_DEF_EGYPT_TEMPLE_OF_HAROERIS (and Seth), flag 1 (CShardSJ_TempleOfHaroerisGate).</summary>
public sealed class HaroerisGateScheduleJob(ShardServices services)
    : ShardBodyScheduleJob<HaroerisGateJob>(services, HaroerisGateJob.DefineName, TempleGateJob.WorkingStateWhenServiceStart)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_TempleOfHaroerisGate";
    /// <inheritdoc/>
    protected override HaroerisGateJob CreateBody() => new(Services, this);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new HaroerisGateScheduleJob(Services);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

// ---------------------------------------------------------------------------------------------
// Flag world (FlagWorld.cpp)

/// <summary>SCHEDULE_DEF_FLAG_WORLD_PARTICIPATION, flag 0 (CShard_FlagWorldParticipation, vftable 0x7961d4).</summary>
public sealed class FlagWorldParticipationScheduleJob(ShardServices services)
    : ShardBodyScheduleJob<FlagWorldParticipationJob>(services, FlagWorldParticipationJob.DefineName,
                                                     FlagWorldParticipationJob.WorkingStateWhenServiceStart)
{
    /// <inheritdoc/>
    public override string ClassName => "CShard_FlagWorldParticipation";
    /// <inheritdoc/>
    protected override FlagWorldParticipationJob CreateBody() => new(Services, this);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new FlagWorldParticipationScheduleJob(Services);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>SCHEDULE_DEF_FLAG_WORLD, flag 1 (CSahrd_FlagWorld, vftable 0x796204; spelled so in the original).</summary>
public sealed class FlagWorldGameScheduleJob(ShardServices services)
    : ShardBodyScheduleJob<FlagWorldGameJob>(services, FlagWorldGameJob.DefineName, FlagWorldGameJob.WorkingStateWhenServiceStart)
{
    /// <inheritdoc/>
    public override string ClassName => "CSahrd_FlagWorld";
    /// <inheritdoc/>
    protected override FlagWorldGameJob CreateBody() => new(Services, this);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new FlagWorldGameScheduleJob(Services);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

// ---------------------------------------------------------------------------------------------
// Battle arena (BattleArena.cpp)

/// <summary>
/// The participation phase of a battle arena kind (CShard_BattleArenaScheduleParticipation and
/// its Random / Party / Guild / Job leaves), flag 0.
/// </summary>
public sealed class BattleArenaParticipationScheduleJob(ShardServices services, byte byKind)
    : ShardBodyScheduleJob<BattleArenaParticipationJob>(services, BattleArenaDefines.ParticipationOf(byKind),
                                                       BattleArenaParticipationJob.WorkingStateWhenServiceStart)
{
    /// <summary>+88 m_byKind: 0 random, 1 party, 2 guild, 3 job.</summary>
    public byte Kind => byKind;
    /// <inheritdoc/>
    public override string ClassName => $"CShard_BattleArena{BattleArenaScheduleJobNames.KindName(byKind)}Participation";
    /// <inheritdoc/>
    protected override BattleArenaParticipationJob CreateBody() => new(Services, this, byKind);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new BattleArenaParticipationScheduleJob(Services, byKind);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>The game of a battle arena kind (CShard_BattleArenaSchedule and its leaves), flag 1.</summary>
public sealed class BattleArenaGameScheduleJob(ShardServices services, byte byKind)
    : ShardBodyScheduleJob<BattleArenaGameJob>(services, BattleArenaDefines.GameOf(byKind), BattleArenaGameJob.WorkingStateWhenServiceStart)
{
    /// <summary>+88 m_byKind.</summary>
    public byte Kind => byKind;
    /// <inheritdoc/>
    public override string ClassName => $"CShard_BattleArena{BattleArenaScheduleJobNames.KindName(byKind)}";
    /// <inheritdoc/>
    protected override BattleArenaGameJob CreateBody() => new(Services, this, byKind);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new BattleArenaGameScheduleJob(Services, byKind);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override bool OnTick(DateTime32 now) => Body.OnTick((uint)now.Time);
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>
/// A battle arena match type is open while its period runs (CShard_BattleArenaMatchSchedule,
/// the MatchPoint (1) / MatchFlag (2) leaves), flag 0, no OnTick.
/// </summary>
public sealed class BattleArenaMatchScheduleJob(ShardServices services, byte byMatchType)
    : ShardBodyScheduleJob<BattleArenaMatchJob>(services,
                                               byMatchType == BattleArenaMatchJob.MatchFlag ? BattleArenaDefines.MatchFlag : BattleArenaDefines.MatchPoint,
                                               BattleArenaMatchJob.WorkingStateWhenServiceStart)
{
    /// <summary>+78 m_byMatchType.</summary>
    public byte MatchType => byMatchType;
    /// <inheritdoc/>
    public override string ClassName =>
        byMatchType == BattleArenaMatchJob.MatchFlag ? "CShard_BattleArenaMatchFlag" : "CShard_BattleArenaMatchPoint";
    /// <inheritdoc/>
    protected override BattleArenaMatchJob CreateBody() => new(Services, this, byMatchType);
    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new BattleArenaMatchScheduleJob(Services, byMatchType);
    /// <inheritdoc/>
    public override bool OnBegin() => Body.OnBegin();
    /// <inheritdoc/>
    public override void OnEnd(DateTime32 now) => Body.OnEnd((uint)now.Time);
}

/// <summary>The class names of the battle arena leaves.</summary>
internal static class BattleArenaScheduleJobNames
{
    /// <summary>Random / Party / Guild / Job of the kind.</summary>
    public static string KindName(byte byKind) => byKind switch
    {
        0 => "Random",
        1 => "Party",
        2 => "Guild",
        _ => "Job",
    };
}
