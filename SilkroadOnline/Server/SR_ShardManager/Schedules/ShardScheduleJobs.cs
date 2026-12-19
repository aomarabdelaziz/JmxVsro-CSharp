using OpenVSRO.BSLib.NewSchedule;
using OpenVSRO.BSLib.Util;
using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Jobs;
using OpenVSRO.ShardManager.Siege;
using OpenVSRO.ShardManager.TrainingCamps;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Schedules;

/// <summary>The _RefScheduleDefine code names of the shard's own jobs (ShardScheduleJob.cpp constructors).</summary>
public static class ShardScheduleDefines
{
    public const string MentorHonorUpdate = "SCHEDULE_DEF_MENTOR_HONOR_UPDATE";
    public const string SiegeRequestPeriod = "SCHEDULE_DEF_SIEGE_REQUEST_PERIOD";
    public const string SiegePeriod = "SCHEDULE_DEF_SIEGE_PERIOD";
    public const string SiegeFortressDbUpdate = "SCHEDULE_DEF_SIEGE_FORTRESS_DB_UPDATE";
    public const string SiegeTaxPeriod = "SCHEDULE_DEF_SIEGE_TAX_PERIOD";
    public const string MeetRoc = "SCHEDULE_DEF_MEET_ROC";
    public const string ChinsTomb = "SCHEDULE_DEF_CHINS_TOMB";
    public const string EventEUBusiness = "SCHEDULE_DEF_EVENT_EUBUSINESS";
    public const string EventUniqueMonsterSpawn = "SCHEDULE_DEF_EVENT_UNIQUE_MONSTER_SPAWN";
    /// <summary>Goes straight to the game servers (CShard_ScheduleManager::OnScheduleEvent); no job.</summary>
    public const string SpecialGoodsSell = "SCHEDULE_DEF_SPECIAL_GOODS_SELL";
}

/// <summary>Helpers of the shard jobs (ShardScheduleJob.cpp statics).</summary>
internal static class ShardScheduleJobUtil
{
    /// <summary>WriteLayerID: the layer ID as a WORD.</summary>
    public static void WriteLayerID(Msg msg, GameWorldLayer layer) => msg.WriteUInt16(layer.LayerID);

    /// <summary>SetScheduledLayerParam: a layer that closes after the duration and stays the remain time while empty.</summary>
    public static GameWorldCreateParam ScheduledLayerParam(uint dwDuration, uint dwEmptyRemainTime) => new()
    {
        Dw0 = 0,
        B4 = 7,
        Dw8 = 0,
        B12 = 1,
        B13 = 0,
        Duration = dwDuration,
        EmptyRemainTime = dwEmptyRemainTime,
        B24 = 0,
    };

    /// <summary>GetSiegeSchedule: the siege state of the main process (asserts the main process).</summary>
    public static ShardInfo SiegeSchedule(ShardServices services)
    {
        if (!services.HasMain)
            Diagnostics.AssertFail("GetSiegeSchedule: no main process");
        return services.Main.ShardInfo;
    }

    /// <summary>GetNextPeriod: the first period of the define after now; null without one.</summary>
    public static ScheduleEntry? GetNextPeriod(ShardServices services, string define, DateTime32 now)
    {
        List<ScheduleEntry> periods = [];
        services.Schedules.GetNextPeriods(periods, define, 1, now);
        return periods.Count == 0 ? null : periods[0];
    }

    /// <summary>CDateTime(t).GetAsSystemTime: the local time parts (milliseconds 0).</summary>
    public static SystemTime ToSystemTime(int t) => SiegeFortressManager.LocalTime(t);
}

// ---------------------------------------------------------------------------------------------
// Jobs on IShard_ScheduleJob

/// <summary>SCHEDULE_DEF_MENTOR_HONOR_UPDATE, flag 0 (CShardSJ_MentorHonor, vftable 0x795ff4).</summary>
public sealed class MentorHonorScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.MentorHonorUpdate, 0)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_MentorHonor";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new MentorHonorScheduleJob(Services);

    /// <summary>OnBegin (0x65e720): the honor ranking of the training camps (synchronously, like the original).</summary>
    public override bool OnBegin()
    {
        TrainingCamp.DBUpdateHonorRank(Services.TrainingCamps);
        LogSchedule("Scheduleing : Mentor Honor Record Update is Start & End ..... !");
        return true;
    }

    /// <summary>OnEnd (0x65e870): the schedule log.</summary>
    public override void OnEnd(DateTime32 now) => LogSchedule(null);
}

/// <summary>SCHEDULE_DEF_SIEGE_REQUEST_PERIOD, flag 0 (CShardSJ_SiegeRequestPeriod, vftable 0x796024).</summary>
public sealed class SiegeRequestPeriodScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.SiegeRequestPeriod, 0)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_SiegeRequestPeriod";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new SiegeRequestPeriodScheduleJob(Services);

    /// <summary>OnBegin (0x65ea80): the period into the siege times of the main process, the notice.</summary>
    public override bool OnBegin()
    {
        ShardInfo siege = ShardScheduleJobUtil.SiegeSchedule(Services);
        siege.RequestPeriod = 1;
        siege.PeriodBegin = ShardScheduleJobUtil.ToSystemTime((int)Info.Begin);
        siege.PeriodEnd = ShardScheduleJobUtil.ToSystemTime((int)Info.End);
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : SiegeFortress Request is Start.. !");
        return true;
    }

    /// <summary>OnEnd (0x65ec10): the next request period after now to the game servers ({SYSTEMTIME begin, end}).</summary>
    public override void OnEnd(DateTime32 now)
    {
        ShardScheduleJobUtil.SiegeSchedule(Services).RequestPeriod = 0;
        if (ShardScheduleJobUtil.GetNextPeriod(Services, ShardScheduleDefines.SiegeRequestPeriod, now) is not { } next)
            return;
        SystemTime begin = ShardScheduleJobUtil.ToSystemTime(next.Begin);
        SystemTime end = ShardScheduleJobUtil.ToSystemTime(next.End);
        Msg msg = BeginNotify(false);
        begin.Write(msg);
        end.Write(msg);
        BroadcastNotify(msg);
        LogSchedule("Scheduleing : SiegeFortress Request is End.. !");
    }
}

/// <summary>
/// SCHEDULE_DEF_SIEGE_PERIOD, flag 1 (CShardSJ_SiegePeriod, vftable 0x796054). OnBegin sets the
/// stage times; OnTick announces each stage once, OnEnd the next siege.
/// </summary>
public sealed class SiegePeriodScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.SiegePeriod, 1)
{
    /// <summary>The notice byte and the log line of the stages 1..5 (s_aSiegeStage).</summary>
    private static readonly (byte Notice, string Log)[] s_stages =
    [
        (2, "Scheduleing : SiegeFortress is Start..... !"),
        (3, "Scheduleing : SiegeFortress is End Before 30 Min..... !"),
        (4, "Scheduleing : SiegeFortress is End Before 20 Min..... !"),
        (5, "Scheduleing : SiegeFortress is End Before 10 Min..... !"),
        (9, "Scheduleing : SiegeFortress is End Before 1 Min..... !"),
    ];

    /// <summary>+78 m_byStage: 0 .. 5, the last announced stage.</summary>
    public byte Stage { get; private set; }
    /// <summary>+7C m_dwBegin.</summary>
    public uint BeginTime { get; private set; }
    /// <summary>+80 m_dwStart: begin + 30 min.</summary>
    public uint StartTime { get; private set; }
    /// <summary>+84 m_dwEnd30Min.</summary>
    public uint End30Min { get; private set; }
    /// <summary>+88 m_dwEnd20Min.</summary>
    public uint End20Min { get; private set; }
    /// <summary>+8C m_dwEnd10Min.</summary>
    public uint End10Min { get; private set; }
    /// <summary>+90 m_dwEnd1Min.</summary>
    public uint End1Min { get; private set; }

    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_SiegePeriod";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new SiegePeriodScheduleJob(Services);

    /// <summary>OnBegin (0x65eeb0): the siege runs, the stage times, the notice.</summary>
    public override bool OnBegin()
    {
        ShardScheduleJobUtil.SiegeSchedule(Services).SiegeRunning = 1;
        uint dwBegin = Info.Begin;
        uint dwEnd = Info.End;
        BeginTime = dwBegin;
        StartTime = unchecked(dwBegin + 1800);
        End30Min = unchecked(dwEnd - 1800);
        End10Min = unchecked(dwEnd - 600);
        End1Min = unchecked(dwEnd - 60);
        Stage = 0;
        End20Min = unchecked(dwEnd - 1200);
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : SiegeFortress is Start Before 30 Min..... !");
        return true;
    }

    /// <summary>The time of stage n (0 .. 4).</summary>
    private uint StageTime(int n) => n switch
    {
        0 => StartTime,
        1 => End30Min,
        2 => End20Min,
        3 => End10Min,
        _ => End1Min,
    };

    /// <summary>
    /// OnTick (0x65f060): stage n fires once its time has passed and stage n - 1 has fired
    /// (several in one tick): {BYTE notice} with state 2 and the log line.
    /// </summary>
    public override bool OnTick(DateTime32 now)
    {
        for (int i = 0; i < s_stages.Length; ++i)
        {
            if ((uint)now.Time > StageTime(i) && Stage == i)
            {
                Msg msg = BeginNotify(true);
                msg.WriteByte(s_stages[i].Notice);
                BroadcastNotify(msg);
                Stage = (byte)(i + 1);
                Log.Printf(ShardScheduleLog.Flags(Services), s_stages[i].Log);
            }
        }
        return true;
    }

    /// <summary>
    /// OnEnd (0x65f380): the siege stops; the next siege period after now (begin + 30 minutes,
    /// end) into the siege times of the main process and to the game servers.
    /// </summary>
    public override void OnEnd(DateTime32 now)
    {
        ShardInfo siege = ShardScheduleJobUtil.SiegeSchedule(Services);
        siege.SiegeRunning = 0;
        if (ShardScheduleJobUtil.GetNextPeriod(Services, ShardScheduleDefines.SiegePeriod, now) is not { } next)
            return;
        SystemTime begin = ShardScheduleJobUtil.ToSystemTime(unchecked(next.Begin + 1800));
        SystemTime end = ShardScheduleJobUtil.ToSystemTime(next.End);
        siege.PrevSiegeBegin = siege.SiegeBegin;
        siege.SiegeBegin = begin;
        siege.SiegeEnd = end;
        Msg msg = BeginNotify(false);
        begin.Write(msg);
        end.Write(msg);
        BroadcastNotify(msg);
        LogSchedule("Scheduleing : SiegeFortress is End..... !");
    }
}

/// <summary>SCHEDULE_DEF_SIEGE_FORTRESS_DB_UPDATE, flag 1 (CShardSJ_SiegeFortressStatusUpdate, vftable 0x796084).</summary>
public sealed class SiegeFortressStatusUpdateScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.SiegeFortressDbUpdate, 1)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_SiegeFortressStatusUpdate";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new SiegeFortressStatusUpdateScheduleJob(Services);

    /// <summary>OnBegin (0x65f680): _SiegeFortressStatusUpdateForWeb (synchronously, like the original).</summary>
    public override bool OnBegin()
    {
        ShardDbQueries.SiegeFortressStatusUpdateForWeb(Services.Db);
        LogSchedule("Scheduleing : SiegeFortress State Update is Start & End ..... !");
        return true;
    }
}

/// <summary>SCHEDULE_DEF_SIEGE_TAX_PERIOD, flag 0 (CShardSJ_SiegeTaxPeriod, vftable 0x7960b4).</summary>
public sealed class SiegeTaxPeriodScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.SiegeTaxPeriod, 0)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_SiegeTaxPeriod";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new SiegeTaxPeriodScheduleJob(Services);

    /// <summary>OnBegin (0x65f7c0): the tax period with its times, the notice.</summary>
    public override bool OnBegin()
    {
        ShardInfo siege = ShardScheduleJobUtil.SiegeSchedule(Services);
        siege.TaxPeriod = 1;
        siege.PeriodBegin = ShardScheduleJobUtil.ToSystemTime((int)Info.Begin);
        siege.PeriodEnd = ShardScheduleJobUtil.ToSystemTime((int)Info.End);
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : SiegeFortress Tax Period is Start..... !");
        return true;
    }

    /// <summary>OnEnd (0x65f960): the tax period ends, the notice.</summary>
    public override void OnEnd(DateTime32 now)
    {
        ShardScheduleJobUtil.SiegeSchedule(Services).TaxPeriod = 0;
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : SiegeFortress Tax Period is End..... !");
    }
}

/// <summary>SCHEDULE_DEF_MEET_ROC, flag 0 (CShardSJ_Roc, vftable 0x7960e4): the Roc (INS_ROC_TOP).</summary>
public sealed class RocScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.MeetRoc, 0)
{
    /// <summary>+78 m_pLayer.</summary>
    public GameWorldLayer? Layer { get; private set; }

    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_Roc";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new RocScheduleJob(Services);

    /// <summary>OnBegin (0x65e290): with every game server ready, the layer opens; the notice {WORD layer}.</summary>
    public override bool OnBegin()
    {
        if (IsDefineRunning())
            return false;
        if (!ShardMainProcess.AreAllGameServersReady())
            return false;
        Layer = null;
        OpenGameWorld();
        if (Layer == null)
            return false;
        Info.State = 1;
        Msg msg = BeginNotify(false);
        ShardScheduleJobUtil.WriteLayerID(msg, Layer);
        BroadcastNotify(msg);
        LogSchedule("Scheduleing : Roc instance is now opened");
        return true;
    }

    /// <summary>OnEnd (0x65e400): the close notice {WORD layer}.</summary>
    public override void OnEnd(DateTime32 now)
    {
        if (!ShardMainProcess.AreAllGameServersReady() || Layer == null)
            return;
        Info.State = 0;
        Msg msg = BeginNotify(false);
        ShardScheduleJobUtil.WriteLayerID(msg, Layer);
        BroadcastNotify(msg);
        LogSchedule("Scheduleing : Roc instance is now closed");
    }

    /// <summary>OpenGameWorld (0x65e560): a layer of INS_ROC_TOP with the world's duration and empty remain time.</summary>
    public void OpenGameWorld()
    {
        RefGameWorld? refWorld = Services.RefData.FindGameWorldByCodeName("INS_ROC_TOP");
        if (refWorld == null)
        {
            Log.Printf(LogFlags.Fatal, "RocLoad data is not exists!! check the gust and service for the data");
            Diagnostics.AssertFail("CShardSJ_Roc::OpenGameWorld: INS_ROC_TOP");
            return;
        }
        ushort wWorldID = (ushort)refWorld.ID;
        byte byResult = 1;
        GameWorldCreateParam param = ShardScheduleJobUtil.ScheduledLayerParam((uint)refWorld.WorldDurationTime,
                                                                              (uint)refWorld.WorldEmptyRemainTime);
        GameWorld? world = Services.GameWorlds.FindWorld(wWorldID);
        if (world == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to find GameWorld!!");
            return;
        }
        Layer = Services.GameWorlds.OpenLayer(ref byResult, wWorldID, param);
        if (Layer == null)
        {
            Log.Printf(LogFlags.Fatal, $"Open Roc GameWorld Failed!! error[{byResult}]");
            return;
        }
        Services.GameWorlds.BroadcastOpened((ushort)world.Ref.ID, Layer);
    }
}

/// <summary>
/// SCHEDULE_DEF_CHINS_TOMB, flag 0 (CShardSJ_ChinsTomb, vftable 0x796114): Chin's tomb floors 5
/// and 6 (INS_QINSHI_FLOOR_5 / _6).
/// </summary>
public sealed class ChinsTombScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.ChinsTomb, 0)
{
    /// <summary>+78 m_pFloor5.</summary>
    public GameWorldLayer? Floor5 { get; private set; }
    /// <summary>+7C m_pFloor6.</summary>
    public GameWorldLayer? Floor6 { get; private set; }

    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_ChinsTomb";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new ChinsTombScheduleJob(Services);

    /// <summary>OnBegin (0x65d770): with every game server ready, both floors open; the notice {WORD layer 5, WORD layer 6}.</summary>
    public override bool OnBegin()
    {
        if (IsDefineRunning())
            return false;
        if (!ShardMainProcess.AreAllGameServersReady())
            return false;
        Floor5 = null;
        Floor6 = null;
        OpenGameWorlds();
        if (Floor5 == null || Floor6 == null)
            return false;
        Msg msg = BeginNotify(false);
        ShardScheduleJobUtil.WriteLayerID(msg, Floor5);
        ShardScheduleJobUtil.WriteLayerID(msg, Floor6);
        BroadcastNotify(msg);
        LogSchedule("Scheduleing : Chin's tomb instance is now opened");
        return true;
    }

    /// <summary>OnEnd (0x65d900): the close notice {WORD layer 5, WORD layer 6}; the floors are forgotten.</summary>
    public override void OnEnd(DateTime32 now)
    {
        if (!ShardMainProcess.AreAllGameServersReady() || Floor5 == null || Floor6 == null)
            return;
        Msg msg = BeginNotify(false);
        ShardScheduleJobUtil.WriteLayerID(msg, Floor5);
        ShardScheduleJobUtil.WriteLayerID(msg, Floor6);
        BroadcastNotify(msg);
        Floor5 = null;
        Floor6 = null;
        LogSchedule("Scheduleing : Chin's tomb instance is now closed");
    }

    /// <summary>OpenGameWorlds (0x65da80): floor 5, then floor 6 (a failed floor 6 closes floor 5).</summary>
    public void OpenGameWorlds()
    {
        RefGameWorld? ref5 = Services.RefData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_5");
        RefGameWorld? ref6 = Services.RefData.FindGameWorldByCodeName("INS_QINSHI_FLOOR_6");
        if (ref5 == null || ref6 == null)
        {
            Log.Printf(LogFlags.Fatal, "Chin's tomb data is not exists!! check the gust and service for the data");
            Diagnostics.AssertFail("CShardSJ_ChinsTomb::OpenGameWorlds: INS_QINSHI_FLOOR_5 / 6");
            return;
        }
        ushort wWorldID5 = (ushort)ref5.ID;
        byte byResult = 1;
        GameWorldCreateParam param5 = ShardScheduleJobUtil.ScheduledLayerParam(18000000, 21600000);
        GameWorld? world5 = Services.GameWorlds.FindWorld(wWorldID5);
        if (world5 == null)
        {
            Log.Printf(LogFlags.Fatal, "Failed to find GameWorld!!");
            return;
        }
        Floor5 = Services.GameWorlds.OpenLayer(ref byResult, wWorldID5, param5);
        if (Floor5 == null)
        {
            Log.Printf(LogFlags.Fatal, $"Open Chin's tomb GameWorld (Floor 5) Failed!! error[{byResult}]");
            return;
        }
        ushort wWorldID6 = (ushort)ref6.ID;
        byResult = 1;
        GameWorldCreateParam param6 = ShardScheduleJobUtil.ScheduledLayerParam(18000000, 21600000);
        GameWorld? world6 = Services.GameWorlds.FindWorld(wWorldID6);
        Floor6 = null;
        if (world6 == null)
            Log.Printf(LogFlags.Fatal, "Failed to find GameWorld!!");
        else
            Floor6 = Services.GameWorlds.OpenLayer(ref byResult, wWorldID6, param6);
        if (Floor6 == null)
        {
            if (world5.Ref.Type != 0)
                world5.CloseLayer(Floor5.LayerID);
            Floor5 = null;
            Log.Printf(LogFlags.Fatal, $"Open Chin's tomb GameWorld (Floor 6) Failed!! error[{byResult}]");
            return;
        }
        Services.GameWorlds.BroadcastOpened((ushort)world5.Ref.ID, Floor5);
        Services.GameWorlds.BroadcastOpened((ushort)world6!.Ref.ID, Floor6);
    }
}

/// <summary>SCHEDULE_DEF_EVENT_EUBUSINESS, flag 0 (CShardSJ_EUBusinessEventUpdate, vftable 0x796234).</summary>
public sealed class EUBusinessEventUpdateScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.EventEUBusiness, 0)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_EUBusinessEventUpdate";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new EUBusinessEventUpdateScheduleJob(Services);

    /// <summary>OnBegin (0x65ddb0): the notice.</summary>
    public override bool OnBegin()
    {
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : CHANGE_EXP_RATIO_EVENT_START");
        return true;
    }

    /// <summary>OnEnd (0x65def0): the notice.</summary>
    public override void OnEnd(DateTime32 now)
    {
        BroadcastNotify(BeginNotify(false));
        LogSchedule("Scheduleing : CHANGE_EXP_RATIO_EVENT_STOP");
    }
}

/// <summary>SCHEDULE_DEF_EVENT_UNIQUE_MONSTER_SPAWN, flag 0 (CShardSJ_UniqueSpawn, vftable 0x796264).</summary>
public sealed class UniqueSpawnScheduleJob(ShardServices services)
    : ShardScheduleJob(services, ShardScheduleDefines.EventUniqueMonsterSpawn, 0)
{
    /// <inheritdoc/>
    public override string ClassName => "CShardSJ_UniqueSpawn";

    /// <inheritdoc/>
    protected override ShardScheduleJob NewInstance() => new UniqueSpawnScheduleJob(Services);

    /// <summary>OnBegin (0x65e030): the level 3 uniques spawn (UniqueSpawn_BroadcastL3Uniques_34BB(0)).</summary>
    public override bool OnBegin()
    {
        if (!Services.HasMain)
            Diagnostics.AssertFail("CShardSJ_UniqueSpawn::OnBegin: no main process");
        else
            Services.Main.BroadcastL3Uniques(0);
        LogSchedule("Scheduleing : Unique spawn has been started");
        return true;
    }

    /// <summary>OnEnd (0x65e180): the schedule log.</summary>
    public override void OnEnd(DateTime32 now) => LogSchedule(null);
}
