using OpenVSRO.ServerCommon.Reference;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Schedules;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Temples;

/// <summary>
/// The common part of the Egyptian temple gate jobs (CShardSJ_TempleGateT, ShardTempleGate.h).
/// OnBegin builds the open list from the schedule parameter (WORLD_OPEN_TIME / NOTIFY_BEFORE_OPEN,
/// or 30 / 10 / 5 minute notices without one); OnTick works off the list one entry per tick
/// (notices, then the opening of the temple worlds); OnEnd closes the temples. The job runs on its
/// schedule job (<see cref="IShardScheduleJobHost"/>): the schedule port creates the body with the
/// job and forwards OnBegin / OnTick / OnEnd.
/// </summary>
/// <remarks>
/// 0x34FE fields after the head (state 2 while running, 0 at the end): see
/// <see cref="TempleMessages"/>.
/// </remarks>
public abstract class TempleGateJob(ShardServices services, IShardScheduleJobHost host)
{
    /// <summary>m_bWorkingStateWhenServiceStart of the three gate jobs.</summary>
    public const byte WorkingStateWhenServiceStart = 1;

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services => services;

    /// <summary>The schedule job of the body.</summary>
    public IShardScheduleJobHost Host => host;

    /// <summary>The temple gates of the shard.</summary>
    protected ShardTempleGate Temples => services.Temples;

    /// <summary>+78 m_Open: the notices and the opening.</summary>
    public TempleOpenSchedule Open { get; } = new();

    /// <summary>TICK_GATE: the gate byte of the notices (<see cref="TempleGates"/>).</summary>
    public abstract byte TickGate { get; }

    /// <summary>s_pszNoticeLog: "... is Open Before %d Min...".</summary>
    protected abstract string NoticeLog(byte byMinutes);

    /// <summary>s_pszOpenLog.</summary>
    protected abstract string OpenLog { get; }

    /// <summary>OnBegin (slot 5).</summary>
    public abstract bool OnBegin();

    /// <summary>OnEnd (slot 7): the temples close.</summary>
    public abstract void OnEnd(uint dwNow);

    /// <summary>OpenTemples: the worlds of the temple, then the open notice.</summary>
    public abstract void OpenTemples();

    /// <summary>The flags of the schedule progress logs.</summary>
    protected uint LogFlagsOfSchedule => ShardScheduleLog.Flags(services);

    /// <summary>
    /// CShardSJ_TempleGateT::OnTick (0x6600d0 / 0x660d50 / 0x661ff0): once the time of the front
    /// entry has passed, a notice entry sends {1, gate, minutes left} (state 2) and an opening
    /// entry opens the temples; then the entry goes. Always true.
    /// </summary>
    public bool OnTick(uint dwNow)
    {
        if (Open.Entries.Count == 0)
            return true;
        TempleOpenTime entry = Open.Entries[0];
        if (dwNow > entry.Time)
        {
            if (!entry.Open)
            {
                byte byMinutes = (byte)(unchecked(Open.OpenTime - entry.Time) / 60);
                Msg msg = host.BeginNotify(true);
                TempleMessages.WriteNotice(msg, TickGate, byMinutes);
                host.BroadcastNotify(msg);
                Log.Printf(LogFlagsOfSchedule, NoticeLog(byMinutes));
            }
            if (entry.Open)
            {
                OpenTemples();
                Log.Printf(LogFlagsOfSchedule, OpenLog);
            }
            Open.Entries.RemoveAt(0);
        }
        return true;
    }

    /// <summary>
    /// The head of OnBegin: false while another job of the define runs; the open list of the
    /// parameter (ScheduleParams.BuildOpenTimeList), else notices at the begin and 20 / 25 minutes
    /// after it and the opening 30 minutes after it.
    /// </summary>
    protected bool BuildOpenSchedule()
    {
        if (host.IsDefineRunning())
            return false;
        if (!ScheduleParams.BuildOpenTimeList(host.Param, Open, host.Begin))
            Open.SetDefault(host.Begin);
        return true;
    }

    /// <summary>The 0x34FE close notice: {3, world and layer of each layer, two trailing BYTEs}.</summary>
    protected void SendCloseNotice(GameWorldLayer layer1, GameWorldLayer? layer2, byte byTrail1, byte byTrail2)
    {
        Msg msg = host.BeginNotify(false);
        msg.WriteByte(TempleNoticeTypes.Close);
        TempleMessages.WriteClosedLayer(msg, (ushort)layer1.WorldID, layer1.LayerID);
        if (layer2 != null)
            TempleMessages.WriteClosedLayer(msg, (ushort)layer2.WorldID, layer2.LayerID);
        msg.WriteByte(byTrail1).WriteByte(byTrail2);
        host.BroadcastNotify(msg);
    }

    /// <summary>
    /// GetNextTemplePeriod: the next period of the define after now for the open notice; none is
    /// logged ("Next Schedule is not existed - %s").
    /// </summary>
    protected SchedulePeriod? GetNextTemplePeriod(string define)
    {
        SchedulePeriod? next = Temples.GetNextPeriod(define, Temples.Now());
        if (next == null)
            Log.Printf(LogFlags.Fatal, $"Next Schedule is not existed - {define}");
        return next;
    }
}

/// <summary>
/// SCHEDULE_DEF_EGYPT_TEMPLE_OF_SELKIS_AND_NEITH, flag 1 (CShardSJ_TempleOfSelkisAndNeithGate,
/// vftable 0x796144): INS_TEMPLE_SELK and INS_TEMPLE_NEIT.
/// </summary>
public sealed class SelkisAndNeithGateJob(ShardServices services, IShardScheduleJobHost host) : TempleGateJob(services, host)
{
    /// <summary>The define of the job.</summary>
    public const string DefineName = ShardTempleGate.DefineSelkisAndNeith;

    /// <summary>+88 m_pLayerSelkis.</summary>
    public GameWorldLayer? LayerSelkis;
    /// <summary>+8C m_pLayerNeith.</summary>
    public GameWorldLayer? LayerNeith;

    /// <inheritdoc/>
    public override byte TickGate => TempleGates.SelkisAndNeith;

    /// <inheritdoc/>
    protected override string NoticeLog(byte byMinutes) => $"Scheduleing : Selkis And Neith Of Temple is Open Before {byMinutes} Min...";

    /// <inheritdoc/>
    protected override string OpenLog => "Scheduleing : Selkis And Neith Of Temple is now Open ...";

    /// <summary>SetScheduleInfo (slot 1, 0x65fe00): the schedule port calls it after the info is set; no open layers.</summary>
    public bool SetScheduleInfo()
    {
        LayerSelkis = null;
        LayerNeith = null;
        return true;
    }

    /// <summary>OnBegin (0x65fe30): the open list, no layers, the begin notice and the schedule log.</summary>
    public override bool OnBegin()
    {
        if (!BuildOpenSchedule())
            return false;
        LayerSelkis = null;
        LayerNeith = null;
        Host.BroadcastNotify(Host.BeginNotify(false));
        Host.LogSchedule("Scheduleing : Selkis And Neith Of Temple Schedule is Start !");
        return true;
    }

    /// <summary>OnEnd (0x6602c0): with both layers open, the close notice {3, layers, 2, 3} and the schedule log.</summary>
    public override void OnEnd(uint dwNow)
    {
        if (!Temples.FindTempleWorldPair(TempleWorldText.Selkis, TempleWorldText.Neith, out _, out _))
            return;
        if (LayerSelkis == null || LayerNeith == null)
            return;
        SendCloseNotice(LayerSelkis, LayerNeith, 2, 3);
        Log.Printf(LogFlagsOfSchedule, "Scheduleing : Selkis And Neith Of Temple is now Closed ...");
        LayerSelkis = null;
        LayerNeith = null;
        Host.LogSchedule(null);
    }

    /// <summary>OpenTemples (0x6605a0): both layers, the 0x3C15 openings and the open notice {2, layers, 3} (state 2).</summary>
    public override void OpenTemples()
    {
        if (!Temples.FindTempleWorldPair(TempleWorldText.Selkis, TempleWorldText.Neith, out RefGameWorld? selkis, out RefGameWorld? neith))
            return;
        OpenGameWorlds(neith, selkis);
        if (LayerSelkis == null || LayerNeith == null)
            return;
        Services.GameWorlds.BroadcastOpened((ushort)selkis!.ID, LayerSelkis);
        Services.GameWorlds.BroadcastOpened((ushort)neith!.ID, LayerNeith);
        Msg msg = Host.BeginNotify(true);
        msg.WriteByte(TempleNoticeTypes.Open);
        TempleMessages.WriteOpenedLayer(msg, (uint)selkis.ID, LayerSelkis.LayerID);
        TempleMessages.WriteOpenedLayer(msg, (uint)neith.ID, LayerNeith.LayerID);
        msg.WriteByte(3);
        Host.BroadcastNotify(msg);
    }

    /// <summary>OpenGameWorlds (0x660820): Selkis, then Neith.</summary>
    public void OpenGameWorlds(RefGameWorld? neith, RefGameWorld? selkis) =>
        Temples.OpenTempleWorldPair(neith, selkis, TempleWorldText.Selkis, TempleWorldText.Neith, ref LayerSelkis, ref LayerNeith);
}

/// <summary>
/// SCHEDULE_DEF_EGYPT_TEMPLE_OF_ANUBIS_AND_ISIS, flag 1 (CShardSJ_TempleOfAnubisAndIsisGate,
/// vftable 0x796174): INS_TEMPLE_ANUB and INS_TEMPLE_ISIS, the association winner of the temple
/// and the next opening.
/// </summary>
public sealed class AnubisAndIsisGateJob(ShardServices services, IShardScheduleJobHost host) : TempleGateJob(services, host)
{
    /// <summary>The define of the job.</summary>
    public const string DefineName = ShardTempleGate.DefineAnubisAndIsis;

    /// <summary>+88 m_pLayerAnubis.</summary>
    public GameWorldLayer? LayerAnubis;
    /// <summary>+8C m_pLayerIsis.</summary>
    public GameWorldLayer? LayerIsis;

    /// <inheritdoc/>
    public override byte TickGate => TempleGates.AnubisAndIsis;

    /// <inheritdoc/>
    protected override string NoticeLog(byte byMinutes) => $"Scheduleing : Anubis And Isis Of Temple is Open Before {byMinutes} Min...";

    /// <inheritdoc/>
    protected override string OpenLog => "Scheduleing : Anubis And Isis Of Temple is now Opened ...";

    /// <summary>OnBegin (0x660a90): the open list, the temple open (for 0x7CDC) at its opening time, the begin notice and the schedule log.</summary>
    public override bool OnBegin()
    {
        if (!BuildOpenSchedule())
            return false;
        Temples.AnubisAndIsisOpen = true;
        Temples.AnubisAndIsisOpenTime = Open.OpenTime;
        LayerAnubis = null;
        LayerIsis = null;
        Host.BroadcastNotify(Host.BeginNotify(false));
        Host.LogSchedule("Scheduleing :  Anubis And Isis Of Temple Schedule is Start !");
        return true;
    }

    /// <summary>OnEnd (0x660f40): the temple closed for 0x7CDC; with both layers open, the close notice {3, layers, 0, 0} and the schedule log.</summary>
    public override void OnEnd(uint dwNow)
    {
        Temples.AnubisAndIsisOpen = false;
        if (!Temples.FindTempleWorldPair(TempleWorldText.Anubis, TempleWorldText.Isis, out _, out _))
            return;
        if (LayerAnubis == null || LayerIsis == null)
            return;
        SendCloseNotice(LayerAnubis, LayerIsis, 0, 0);
        LayerAnubis = null;
        LayerIsis = null;
        Host.LogSchedule("Scheduleing : Anubis And Isis Of Temple is now Closed ...");
    }

    /// <summary>
    /// OpenTemples (0x661230): with the next period known, both layers; the winner of the temple
    /// (<see cref="AssociationReputationManager.DecideTempleWinner"/>; a failure discards the
    /// layers), the 0x3C15 openings and the open notice {2, layers, winner, this opening, the next
    /// one} (state 2).
    /// </summary>
    public override void OpenTemples()
    {
        if (!Temples.FindTempleWorldPair(TempleWorldText.Anubis, TempleWorldText.Isis, out RefGameWorld? anubis, out RefGameWorld? isis))
            return;
        if (GetNextTemplePeriod(DefineName) is not { } next)
            return;
        OpenGameWorlds(isis, anubis);
        if (LayerAnubis == null || LayerIsis == null)
            return;
        if (!Services.Reputation.DecideTempleWinner(AssociationTemples.Anubis))
        {
            Temples.DiscardTempleLayer(ref LayerAnubis);
            Temples.DiscardTempleLayer(ref LayerIsis);
            return;
        }
        DateTime open = ShardTempleGate.LocalTime(Open.OpenTime);
        DateTime nextOpen = ShardTempleGate.LocalTime(ShardTempleGate.GetOpenTime(next));
        Services.GameWorlds.BroadcastOpened((ushort)anubis!.ID, LayerAnubis);
        Services.GameWorlds.BroadcastOpened((ushort)isis!.ID, LayerIsis);
        Msg msg = Host.BeginNotify(true);
        byte byWinner = Services.Reputation.GetAnubisWinner();
        msg.WriteByte(TempleNoticeTypes.Open);
        TempleMessages.WriteOpenedLayer(msg, (uint)anubis.ID, LayerAnubis.LayerID);
        TempleMessages.WriteOpenedLayer(msg, (uint)isis.ID, LayerIsis.LayerID);
        msg.WriteByte(byWinner);
        TempleMessages.WriteMonthToMinute(msg, open);
        TempleMessages.WriteMonthToMinute(msg, nextOpen);
        Host.BroadcastNotify(msg);
    }

    /// <summary>OpenGameWorlds (0x661750): Anubis, then Isis.</summary>
    public void OpenGameWorlds(RefGameWorld? isis, RefGameWorld? anubis) =>
        Temples.OpenTempleWorldPair(isis, anubis, TempleWorldText.Anubis, TempleWorldText.Isis, ref LayerAnubis, ref LayerIsis);
}

/// <summary>
/// SCHEDULE_DEF_EGYPT_TEMPLE_HAROERIS_AND_SETH, flag 1 (CShardSJ_TempleOfHaroerisGate, vftable
/// 0x7961a4): INS_TEMPLE_HARO, the association winner of the temple and the next opening.
/// </summary>
public sealed class HaroerisGateJob(ShardServices services, IShardScheduleJobHost host) : TempleGateJob(services, host)
{
    /// <summary>The define of the job.</summary>
    public const string DefineName = ShardTempleGate.DefineHaroerisAndSeth;

    /// <summary>+88 m_pLayer.</summary>
    public GameWorldLayer? Layer;

    /// <inheritdoc/>
    public override byte TickGate => TempleGates.Haroeris;

    /// <inheritdoc/>
    protected override string NoticeLog(byte byMinutes) => $"Scheduleing : Haroeris Of Temple is Open Before {byMinutes} Min...";

    /// <inheritdoc/>
    protected override string OpenLog => "Scheduleing : Haroeris Of Temple is now Open ...";

    /// <summary>OnBegin (0x661d30): the open list, the temple open (for 0x7CDC) at its opening time, the begin notice and the schedule log.</summary>
    public override bool OnBegin()
    {
        if (!BuildOpenSchedule())
            return false;
        Temples.HaroerisAndSethOpen = true;
        Temples.HaroerisAndSethOpenTime = Open.OpenTime;
        Layer = null;
        Host.BroadcastNotify(Host.BeginNotify(false));
        Host.LogSchedule("Scheduleing : Haroeris Of Temple Schedule is Start !");
        return true;
    }

    /// <summary>OnEnd (0x6621e0): the temple closed for 0x7CDC; with the layer open, the close notice {3, layer, 1, 0} and the schedule log.</summary>
    public override void OnEnd(uint dwNow)
    {
        Temples.HaroerisAndSethOpen = false;
        if (Temples.FindTempleWorld(TempleWorldText.Haroeris.CodeName) == null)
        {
            Log.Printf(LogFlags.Fatal, TempleWorldText.Haroeris.Missing);
            Diagnostics.AssertFail("CShardSJ_TempleOfHaroerisGate::OnEnd: no world");
            return;
        }
        if (Layer == null)
            return;
        SendCloseNotice(Layer, null, 1, 0);
        Layer = null;
        Host.LogSchedule("Scheduleing : Haroeris Of Temple is now Closed ...");
    }

    /// <summary>
    /// OpenTemples (0x662430): with the next period known, the layer; the winner of the temple
    /// (a failure discards the layer), the 0x3C15 opening and the open notice {2, layer, winner,
    /// this opening, the next one} (state 2).
    /// </summary>
    public override void OpenTemples()
    {
        RefGameWorld? haroeris = Temples.FindTempleWorld(TempleWorldText.Haroeris.CodeName);
        if (haroeris == null)
        {
            Log.Printf(LogFlags.Fatal, TempleWorldText.Haroeris.Missing);
            Diagnostics.AssertFail("CShardSJ_TempleOfHaroerisGate::OpenTemples: no world");
            return;
        }
        if (GetNextTemplePeriod(DefineName) is not { } next)
            return;
        OpenGameWorld(haroeris);
        if (Layer == null)
            return;
        if (!Services.Reputation.DecideTempleWinner(AssociationTemples.Haroeris))
        {
            Temples.DiscardTempleLayer(ref Layer);
            return;
        }
        DateTime open = ShardTempleGate.LocalTime(Open.OpenTime);
        DateTime nextOpen = ShardTempleGate.LocalTime(ShardTempleGate.GetOpenTime(next));
        Services.GameWorlds.BroadcastOpened((ushort)haroeris.ID, Layer);
        Msg msg = Host.BeginNotify(true);
        byte byWinner = Services.Reputation.GetHaroerisWinner();
        msg.WriteByte(TempleNoticeTypes.Open);
        TempleMessages.WriteOpenedLayer(msg, (uint)haroeris.ID, Layer.LayerID);
        msg.WriteByte(byWinner);
        TempleMessages.WriteMonthToMinute(msg, open);
        TempleMessages.WriteMonthToMinute(msg, nextOpen);
        Host.BroadcastNotify(msg);
    }

    /// <summary>OpenGameWorld (0x662880): the layer; a failed opening is only logged here.</summary>
    public void OpenGameWorld(RefGameWorld? haroeris)
    {
        if (haroeris == null)
        {
            Log.Printf(LogFlags.Fatal, TempleWorldText.Haroeris.Missing);
            Diagnostics.AssertFail("CShardSJ_TempleOfHaroerisGate::OpenGameWorld: no world");
            return;
        }
        Temples.OpenTempleWorld(haroeris, TempleWorldText.Haroeris, false, out Layer);
    }
}
