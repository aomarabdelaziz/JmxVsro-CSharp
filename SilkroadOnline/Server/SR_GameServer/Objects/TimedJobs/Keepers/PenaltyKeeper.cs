using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Objects.TimedJobs;

/// <summary>
/// CTJ_PenaltyKeeper (TJ_PenaltyKeeper.cpp; vftable 0xB0504C, category 2): the timed penalties of
/// a player by the record's JobID. 0: the PK penalty (the TotalPK goes down by one every 172800
/// seconds of the penalty time; Data1 keeps the packed start time). 1 .. 5 and 7 .. 10: timed
/// states that end at the record's TimeToKeep (an absolute time; 3 .. 5 are reported to the player
/// as 0x320C). JobID 6 and others assert.
/// </summary>
/// <remarks>
/// The JobIDs in use: 1 the guild leave, 2 the trade job leave, 3 the guild item penalty, 4 the
/// mercenary summon, 7 .. 10 the training camp waits. The original keeps the keeper in a pool
/// (g_TJPenaltyKeeperPool); the port makes one per job.
/// </remarks>
public sealed class PenaltyKeeper(TimedJobClock clock) : TimedJob
{
    /// <summary>PENALTY_PK_PERIOD: the seconds of one TotalPK point (two days).</summary>
    public const int PKPeriod = 172800;
    /// <summary>The JobID of the PK penalty.</summary>
    public const int JobPK = 0;
    /// <summary>The report of the timed states 3 .. 5 (0x320C {2, JobID, seconds left}).</summary>
    public const ushort MsgPenaltyState = 0x320C;

    /// <summary>+14 m_bActive: 1 after the constructor; 0 stops the job.</summary>
    public bool Active { get; private set; } = true;

    // The JobIDs the keeper knows (1 .. 5, 7 .. 10 besides the PK penalty).
    private static bool IsTimedState(int nJobID) => nJobID is >= 1 and <= 5 or >= 7 and <= 10;

    /// <summary>
    /// CTJ_PenaltyKeeper::vf01 (0x652300): JobID 0 stores the packed local time in Data1 first; then
    /// CTimedJob's slot 1 (another unknown JobID asserts before it).
    /// </summary>
    public override string BuildSaveQuery()
    {
        int nJobID = Record!.JobID;
        if (nJobID == JobPK)
            Record.Data1 = unchecked((int)PackedDateTime.Pack(clock.LocalNow));
        else if (!IsTimedState(nJobID))
            Diagnostics.AssertFail("CTJ_PenaltyKeeper::BuildSaveQuery: JobID " + nJobID);
        return base.BuildSaveQuery();
    }

    /// <summary>
    /// CTJ_PenaltyKeeper::vf03 (0x651B20): CTimedJob's slot 3 (with 0), then by JobID: 0 needs a
    /// player owner (asserted, false) and stops the job (logged "kek! PenaltyKeeper created but you
    /// have penalty points still... -_-;") while the player still has PK penalty points; a new job
    /// (<paramref name="nArg4"/> 1) of another JobID gets the TimeToKeep now + 3 days (1), 7 days
    /// (2), the record's TimeToKeep seconds (3 .. 5), 7 days (7), 1 day (8, 9) or 3 days (10). An
    /// unknown JobID asserts (false).
    /// </summary>
    public override bool Initialize(TimedJobManager manager, CharacterObject owner, TimedJobRecord record, int nArg4)
    {
        if (!base.Initialize(manager, owner, record, 0))
            return false;
        int nSpan;
        switch (record.JobID)
        {
            case JobPK:
                if (owner is not PlayerCharacter pc)
                {
                    Diagnostics.AssertFail("CTJ_PenaltyKeeper::Initialize: not a player");
                    return false;
                }
                if (pc.Record.PKPenaltyPoint <= 0)
                    return true;
                Diagnostics.Log(LogFlags.FatalToFile, $"kek! PenaltyKeeper created but you have penalty points still... -_-; [ID: {pc.Name}]");
                Active = false;
                return true;
            case 1:
                nSpan = 3 * 86400;
                break;
            case 2:
                nSpan = 7 * 86400;
                break;
            case 3:
            case 4:
            case 5:
                nSpan = record.TimeToKeep;
                break;
            case 7:
                nSpan = 604800;
                break;
            case 8:
            case 9:
                nSpan = 86400;
                break;
            case 10:
                nSpan = 259200;
                break;
            default:
                Diagnostics.AssertFail("CTJ_PenaltyKeeper::Initialize: JobID " + record.JobID);
                return false;
        }
        if (unchecked((byte)nArg4) != 1)
            return true;
        record.TimeToKeep = unchecked(clock.Now + nSpan);
        return true;
    }

    /// <summary>
    /// CTJ_PenaltyKeeper::vf08 (0x652080): nothing (0) once stopped. JobID 0 counts the TimeToKeep
    /// (unsigned) down; at its end one TotalPK point goes (saved) and a new period starts while
    /// points are left, else the job ends. The other JobIDs check the end time every 10 seconds.
    /// </summary>
    public override bool Update(Game game, float fElapsed)
    {
        if (!Active)
            return false;
        TimedJobRecord record = Record!;
        int nJobID = record.JobID;
        if (nJobID == JobPK)
        {
            double dTime = unchecked((uint)record.TimeToKeep);
            if (fElapsed >= dTime)
            {
                int nLeft = OffsetTotalPK(game, -1);
                if (nLeft > 0)
                {
                    record.TimeToKeep = PKPeriod;
                    return true;
                }
                record.TimeToKeep = 0;
                return false;
            }
            record.TimeToKeep = unchecked((int)(long)(dTime - fElapsed));
            return true;
        }
        if (!IsTimedState(nJobID))
        {
            Diagnostics.AssertFail("CTJ_PenaltyKeeper::Update: JobID " + nJobID);
            return false;
        }
        Elapsed += fElapsed;
        if (Elapsed < 10.0f)
            return Active;
        if (unchecked(record.TimeToKeep - clock.Now) > 0)
        {
            Elapsed = (float)(Elapsed - 10.0);
            return Active;
        }
        Active = false;
        return false;
    }

    /// <summary>
    /// CTJ_PenaltyKeeper::vf12 (0x651D30). JobID 0: a record without Data1 gets the packed local
    /// time; the seconds since that time (0 or less: nothing) against the TimeToKeep plus one period
    /// per TotalPK point beyond the first: past it the PK points are cleared (saved) and the job
    /// stops, else the points of the elapsed periods go (the absolute value of TotalPK - periods
    /// left - 1, saved) and the rest of the current period is the TimeToKeep. JobIDs 3 .. 5 send
    /// 0x320C {2, JobID, the seconds to the end}. False (asserted) for an unknown JobID.
    /// </summary>
    /// <remarks>
    /// A packed start time that is no date (the original builds its CDateTime anyway) counts as
    /// now: nothing passed.
    /// </remarks>
    public override bool Start(Game game)
    {
        Active = true;
        TimedJobRecord record = Record!;
        int nJobID = record.JobID;
        switch (nJobID)
        {
            case JobPK:
            {
                if (record.Data1 == 0)
                    record.Data1 = unchecked((int)PackedDateTime.Pack(clock.LocalNow));
                DateTime now = clock.LocalNow;
                DateTime start = UnpackLocal(unchecked((uint)record.Data1)) ?? now;
                int nElapsed = (int)Math.Floor((now - start).TotalSeconds);
                if (nElapsed <= 0)
                    return true;
                int nTotalPK = GetTotalPK();
                int nLimit = unchecked(record.TimeToKeep + PKPeriod * nTotalPK - PKPeriod);
                if (nElapsed >= nLimit)
                {
                    ClearPK(game);
                    record.TimeToKeep = 0;
                    Active = false;
                    return true;
                }
                int nRemain = nLimit - nElapsed;
                int nPoints = Math.Abs(nTotalPK - nRemain / PKPeriod - 1);
                if (nPoints > 0)
                    OffsetTotalPK(game, -nPoints);
                record.TimeToKeep = nRemain % PKPeriod;
                return true;
            }
            case 1:
            case 2:
            case 7:
            case 8:
            case 9:
            case 10:
                return true;
            case 3:
            case 4:
            case 5:
                break;
            default:
                Diagnostics.AssertFail("CTJ_PenaltyKeeper::Start: JobID " + nJobID);
                return false;
        }
        uint dwRemain = unchecked((uint)(record.TimeToKeep - clock.Now));
        if (Manager!.AllocMsg(MsgPenaltyState) is { } msg)
        {
            msg.WriteByte(2).WriteByte(unchecked((byte)nJobID)).WriteUInt32(dwRemain);
            Manager.SendMsg(msg);
        }
        return true;
    }

    /// <summary>CTJ_PenaltyKeeper::vf13 (0x652220): with a manager, JobID 0 registers the job for the PK state changes; an unknown JobID asserts.</summary>
    protected override void OnInitialized()
    {
        if (Manager == null)
            return;
        int nJobID = Record!.JobID;
        if (nJobID == JobPK)
            Manager.RegisterPKStateJob(this);
        else if (!IsTimedState(nJobID))
            Diagnostics.AssertFail("CTJ_PenaltyKeeper::OnInitialized: JobID " + nJobID);
    }

    /// <summary>
    /// CTJ_PenaltyKeeper::vf14 (0x652270): JobID 0, kind 7 with the state 2 (the low byte): the job
    /// stops while the player has PK penalty points, else "kek! PenaltyKeeper State Error".
    /// </summary>
    public override void OnOwnerStateChanged(int nKind, int nValue)
    {
        int nJobID = Record!.JobID;
        if (nJobID != JobPK)
        {
            if (!IsTimedState(nJobID))
                Diagnostics.AssertFail("CTJ_PenaltyKeeper::OnOwnerStateChanged: JobID " + nJobID);
            return;
        }
        if (nKind != TimedJobManager.KindPKState || unchecked((byte)nValue) != 2)
            return;
        if (GetPKPenaltyPoint() != 0)
            Active = false;
        else
            Diagnostics.Log(LogFlags.FatalToFile, $"kek! PenaltyKeeper State Error [ID: {(Owner as PlayerCharacter)?.Name}]");
    }

    /// <summary>CTJ_PenaltyKeeper::vf15 (0x652390): the TotalPK of the owner's record; 0 (asserted) for no player.</summary>
    private int GetTotalPK()
    {
        if (Owner is PlayerCharacter pc)
            return pc.Record.TotalPK;
        Diagnostics.AssertFail("CTJ_PenaltyKeeper::GetTotalPK: not a player");
        return 0;
    }

    /// <summary>CTJ_PenaltyKeeper::vf16: CGObjPC::ClearPK (saved); asserted for no player.</summary>
    private void ClearPK(Game game)
    {
        if (Owner is PlayerCharacter pc)
            pc.ClearPK(game, true);
        else
            Diagnostics.AssertFail("CTJ_PenaltyKeeper::ClearPK: not a player");
    }

    /// <summary>CTJ_PenaltyKeeper::vf17: CGObjPC::OffsetTotalPK (saved), the new count; 0 (asserted) for no player.</summary>
    private int OffsetTotalPK(Game game, int nAmount)
    {
        if (Owner is PlayerCharacter pc)
            return pc.OffsetTotalPK(game, nAmount, true);
        Diagnostics.AssertFail("CTJ_PenaltyKeeper::OffsetTotalPK: not a player");
        return 0;
    }

    /// <summary>CTJ_PenaltyKeeper::vf18 (0x652430): the PKPenaltyPoint of the owner's record; 0 (asserted) for no player.</summary>
    private int GetPKPenaltyPoint()
    {
        if (Owner is PlayerCharacter pc)
            return pc.Record.PKPenaltyPoint;
        Diagnostics.AssertFail("CTJ_PenaltyKeeper::GetPKPenaltyPoint: not a player");
        return 0;
    }

    /// <summary>
    /// PenaltyKeeper_PackedToDateTime: the packed local time (PackedDateTime.h) as a local time:
    /// year (&amp;0x3F) + 2000, month, day, hour, minute, second; null for a value that is no date.
    /// </summary>
    public static DateTime? UnpackLocal(uint dwPacked)
    {
        try
        {
            return new DateTime((int)(dwPacked & 0x3F) + 2000, (int)((dwPacked >> 6) & 0xF), (int)((dwPacked >> 10) & 0x1F),
                                (int)((dwPacked >> 15) & 0x1F), (int)((dwPacked >> 20) & 0x3F), (int)(dwPacked >> 26), DateTimeKind.Local);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
