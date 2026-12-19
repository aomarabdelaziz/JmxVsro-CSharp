using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ServerCommon.Shard;
using OpenVSRO.ShardManager.Schedules;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Temples;

/// <summary>The texts of one temple world (TEMPLE_WORLD_TEXT, ShardTempleGate.cpp).</summary>
/// <param name="CodeName">The _RefGame_World code name.</param>
/// <param name="Missing">No reference row.</param>
/// <param name="NotFound">No game world.</param>
/// <param name="OpenFailedPrefix">OpenLayer failed: the text before the result.</param>
public sealed record TempleWorldText(string CodeName, string Missing, string NotFound, string OpenFailedPrefix)
{
    /// <summary>"Open ... GameWorld Failed!! error [ %d ] ".</summary>
    public string OpenFailed(byte byResult) => $"{OpenFailedPrefix}{byResult} ] ";

    /// <summary>INS_TEMPLE_SELK.</summary>
    public static readonly TempleWorldText Selkis = Of("INS_TEMPLE_SELK", "Selkis");
    /// <summary>INS_TEMPLE_NEIT.</summary>
    public static readonly TempleWorldText Neith = Of("INS_TEMPLE_NEIT", "Neith");
    /// <summary>INS_TEMPLE_ANUB.</summary>
    public static readonly TempleWorldText Anubis = Of("INS_TEMPLE_ANUB", "Anubis");
    /// <summary>INS_TEMPLE_ISIS.</summary>
    public static readonly TempleWorldText Isis = Of("INS_TEMPLE_ISIS", "Isis");
    /// <summary>INS_TEMPLE_HARO.</summary>
    public static readonly TempleWorldText Haroeris = Of("INS_TEMPLE_HARO", "Haroeris");

    private static TempleWorldText Of(string codeName, string name) => new(
        codeName,
        $"{name} Of Temple data is not exists!! check the gust and service for the data",
        $"Failed to find {name} Of Temple GameWorld!!",
        $"Open {name} Of Temple GameWorld Failed!! error [ ");
}

/// <summary>
/// The Egyptian temples of the shard (ShardTempleGate.cpp): which temples are open and since when
/// (g_bAnubisAndIsisTempleOpen 0x8588a0 / g_AnubisAndIsisTempleOpenTime 0x8a7ad4,
/// g_bHaroerisAndSethTempleOpen 0x8588a4 / g_HaroerisAndSethTempleOpenTime 0x8a7afc), the open
/// times for 0x7CDC and the world helpers of the temple gate jobs (<see cref="TempleGateJob"/>).
/// </summary>
public sealed class ShardTempleGate(ShardServices services)
{
    /// <summary>The define of the Anubis and Isis gate.</summary>
    public const string DefineAnubisAndIsis = "SCHEDULE_DEF_EGYPT_TEMPLE_OF_ANUBIS_AND_ISIS";
    /// <summary>The define of the Haroeris and Seth gate.</summary>
    public const string DefineHaroerisAndSeth = "SCHEDULE_DEF_EGYPT_TEMPLE_HAROERIS_AND_SETH";
    /// <summary>The define of the Selkis and Neith gate.</summary>
    public const string DefineSelkisAndNeith = "SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH";

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>g_bAnubisAndIsisTempleOpen: the Anubis and Isis gate job runs.</summary>
    public bool AnubisAndIsisOpen { get; set; }
    /// <summary>g_AnubisAndIsisTempleOpenTime: its opening (time32).</summary>
    public uint AnubisAndIsisOpenTime { get; set; }
    /// <summary>g_bHaroerisAndSethTempleOpen: the Haroeris gate job runs.</summary>
    public bool HaroerisAndSethOpen { get; set; }
    /// <summary>g_HaroerisAndSethTempleOpenTime: its opening (time32).</summary>
    public uint HaroerisAndSethOpenTime { get; set; }

    /// <summary>_time32(NULL). Not in the original: a test may replace it.</summary>
    internal Func<uint> Now { get; set; } = static () => (uint)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>The previous period of a define (GetPrevPeriods with one period). Not in the original: a test may replace it.</summary>
    internal Func<string, uint, SchedulePeriod?>? PrevPeriod { get; set; }

    /// <summary>The next period of a define (GetNextPeriods with one period). Not in the original: a test may replace it.</summary>
    internal Func<string, uint, SchedulePeriod?>? NextPeriod { get; set; }

    /// <summary>CDateTime of a time32: the local time.</summary>
    public static DateTime LocalTime(uint t) => DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime;

    /// <summary>g_ShardScheduleManager.GetPrevPeriods(list, define, 1, now): the period, null without one.</summary>
    public SchedulePeriod? GetPrevPeriod(string define, uint dwNow)
    {
        if (PrevPeriod != null)
            return PrevPeriod(define, dwNow);
        return services.Schedules.GetPrevPeriod(define, dwNow, out SchedulePeriod period) ? period : null;
    }

    /// <summary>g_ShardScheduleManager.GetNextPeriods(list, define, 1, now): the period, null without one.</summary>
    public SchedulePeriod? GetNextPeriod(string define, uint dwNow)
    {
        if (NextPeriod != null)
            return NextPeriod(define, dwNow);
        return services.Schedules.GetNextPeriod(define, dwNow, out SchedulePeriod period) ? period : null;
    }

    /// <summary>GetWorldOpenMinutes of a period: WORLD_OPEN_TIME of its parameter, 30 without it.</summary>
    public static int GetWorldOpenMinutes(SchedulePeriod period) => ScheduleParams.GetWorldOpenMinutes(period.Param ?? string.Empty);

    /// <summary>The opening of a period: its begin + <see cref="GetWorldOpenMinutes"/> minutes.</summary>
    public static uint GetOpenTime(SchedulePeriod period) => unchecked(period.Begin + (uint)(60 * GetWorldOpenMinutes(period)));

    // -------------------------------------------------------------------------------------------
    // Opening times for CMainProcess::OnMsg_7CDC

    /// <summary>
    /// QueryTempleOpenTime (ShardTempleGate.cpp) without the schedule lookups: the opening of the
    /// previous period and of the next one (<see cref="GetOpenTime"/>); while the temple is open its
    /// opening time takes the place of the next one (before it) or of the previous one (after it).
    /// False without both periods.
    /// </summary>
    public static bool QueryOpenTime(bool bOpen, uint dwOpenTime, uint dwNow, SchedulePeriod? prev, SchedulePeriod? next,
                                     out uint dwPrev, out uint dwNext)
    {
        dwPrev = dwNext = 0;
        if (prev is not { } prevPeriod)
            return false;
        uint dwPrevOpen = GetOpenTime(prevPeriod);
        if (bOpen)
            dwPrev = dwOpenTime;
        if (next is not { } nextPeriod)
            return false;
        uint dwNextOpen = GetOpenTime(nextPeriod);
        dwPrev = dwPrevOpen;
        dwNext = dwNextOpen;
        if (bOpen)
        {
            if (dwNow < dwOpenTime)
            {
                dwPrev = dwPrevOpen;
                dwNext = dwOpenTime;
            }
            else
            {
                dwPrev = dwOpenTime;
                dwNext = dwNextOpen;
            }
        }
        return true;
    }

    /// <summary>QueryTempleOpenTime: the periods of the define around now, then <see cref="QueryOpenTime"/>.</summary>
    private bool QueryTempleOpenTime(string define, bool bOpen, uint dwOpenTime, out DateTime prev, out DateTime next)
    {
        uint dwNow = Now();
        SchedulePeriod? prevPeriod = GetPrevPeriod(define, dwNow);
        // The original reads the next periods only when there is a previous one.
        SchedulePeriod? nextPeriod = prevPeriod != null ? GetNextPeriod(define, dwNow) : null;
        bool bResult = QueryOpenTime(bOpen, dwOpenTime, dwNow, prevPeriod, nextPeriod, out uint dwPrev, out uint dwNext);
        prev = bResult ? LocalTime(dwPrev) : default;
        next = bResult ? LocalTime(dwNext) : default;
        return bResult;
    }

    /// <summary>
    /// TempleOfAnubisAndIsis_QueryNextOpenTime (0x6619d0, 0x7CDC): the opening before now
    /// (<paramref name="open"/>) and the next one (<paramref name="close"/>); false without both
    /// periods.
    /// </summary>
    public bool QueryAnubisAndIsisNextOpenTime(out DateTime open, out DateTime close) =>
        QueryTempleOpenTime(DefineAnubisAndIsis, AnubisAndIsisOpen, AnubisAndIsisOpenTime, out open, out close);

    /// <summary>TempleOfHaroerisAndSeth_QueryNextOpenTime (0x6629f0, 0x7CDC): as <see cref="QueryAnubisAndIsisNextOpenTime"/>.</summary>
    public bool QueryHaroerisAndSethNextOpenTime(out DateTime open, out DateTime close) =>
        QueryTempleOpenTime(DefineHaroerisAndSeth, HaroerisAndSethOpen, HaroerisAndSethOpenTime, out open, out close);

    // -------------------------------------------------------------------------------------------
    // The world helpers of the gate jobs

    /// <summary>FindTempleWorld: the reference row of the code name.</summary>
    public RefGameWorld? FindTempleWorld(string codeName) => services.RefData.FindGameWorldByCodeName(codeName);

    /// <summary>FindTempleWorldPair: the two reference rows of a temple pair; a missing one is logged and asserted (false).</summary>
    public bool FindTempleWorldPair(TempleWorldText text1, TempleWorldText text2, out RefGameWorld? ref1, out RefGameWorld? ref2)
    {
        ref1 = FindTempleWorld(text1.CodeName);
        ref2 = FindTempleWorld(text2.CodeName);
        if (ref1 == null)
        {
            Log.Printf(LogFlags.Fatal, text1.Missing);
            Diagnostics.AssertFail("FindTempleWorldPair: " + text1.CodeName);
            return false;
        }
        if (ref2 == null)
        {
            Log.Printf(LogFlags.Fatal, text2.Missing);
            Diagnostics.AssertFail("FindTempleWorldPair: " + text2.CodeName);
            return false;
        }
        return true;
    }

    /// <summary>
    /// DiscardTempleLayer: a layer opened for a temple is closed again when its world is an instance
    /// world (a permanent world may have returned a layer the schedule does not own); the layer is
    /// dropped.
    /// </summary>
    public void DiscardTempleLayer(ref GameWorldLayer? layer)
    {
        if (layer == null)
            return;
        GameWorld? world = services.GameWorlds.FindWorld((ushort)layer.WorldID);
        if (world != null && world.Ref.Type != 0 && world.LayerAt(layer.LayerID) == layer)
            world.CloseLayer(layer.LayerID);
        layer = null;
    }

    /// <summary>
    /// OpenTempleWorld: a layer of the temple world (parameters 0, 7, 0, 1, 0, the world's duration
    /// and empty remain time, 0). A missing game world is logged and asserted; a failed opening is
    /// logged (and asserted with <paramref name="bAssertOpenFail"/>).
    /// </summary>
    public bool OpenTempleWorld(RefGameWorld refWorld, TempleWorldText text, bool bAssertOpenFail, out GameWorldLayer? layer)
    {
        layer = null;
        GameWorldCreateParam param = new()
        {
            Dw0 = 0,
            B4 = 7,
            Dw8 = 0,
            B12 = 1,
            B13 = 0,
            Duration = (uint)refWorld.WorldDurationTime,
            EmptyRemainTime = (uint)refWorld.WorldEmptyRemainTime,
            B24 = 0,
        };
        ushort wWorldID = (ushort)refWorld.ID;
        byte byResult = 1;
        if (services.GameWorlds.FindWorld(wWorldID) == null)
        {
            Log.Printf(LogFlags.Fatal, text.NotFound);
            Diagnostics.AssertFail("OpenTempleWorld: " + text.CodeName);
            return false;
        }
        layer = services.GameWorlds.OpenLayer(ref byResult, wWorldID, param);
        if (layer == null)
        {
            Log.Printf(LogFlags.Fatal, text.OpenFailed(byResult));
            if (bAssertOpenFail)
                Diagnostics.AssertFail("OpenTempleWorld: open " + text.CodeName);
            return false;
        }
        return true;
    }

    /// <summary>
    /// OpenTempleWorldPair (OpenGameWorlds of the pairs): the first world, then the second when the
    /// first opened (a failed second discards the first). A missing reference row is logged and
    /// asserted.
    /// </summary>
    public void OpenTempleWorldPair(RefGameWorld? ref2, RefGameWorld? ref1, TempleWorldText text1, TempleWorldText text2,
                                    ref GameWorldLayer? layer1, ref GameWorldLayer? layer2)
    {
        if (ref1 == null)
        {
            Log.Printf(LogFlags.Fatal, text1.Missing);
            Diagnostics.AssertFail("OpenTempleWorldPair: " + text1.CodeName);
            return;
        }
        if (ref2 == null)
        {
            Log.Printf(LogFlags.Fatal, text2.Missing);
            Diagnostics.AssertFail("OpenTempleWorldPair: " + text2.CodeName);
            return;
        }
        if (!OpenTempleWorld(ref1, text1, true, out layer1))
            return;
        if (!OpenTempleWorld(ref2, text2, true, out layer2))
            DiscardTempleLayer(ref layer1);
    }
}
