using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ShardManager.Admin;

namespace JmxVsro.ShardManager.Temples;

/// <summary>The temples of the association reputation (AssocRep_TempleIndexFromCode).</summary>
public static class AssociationTemples
{
    /// <summary>"TEMPLE_ANUBIS" (Anubis and Isis).</summary>
    public const int Anubis = 0;
    /// <summary>"TEMPLE_HAROERIS" (Haroeris and Seth).</summary>
    public const int Haroeris = 1;

    /// <summary>The code of the Anubis temple.</summary>
    public const string AnubisCode = "TEMPLE_ANUBIS";
    /// <summary>The code of the Haroeris temple.</summary>
    public const string HaroerisCode = "TEMPLE_HAROERIS";
}

/// <summary>The winner of a temple (ASSOC_WINNER_*).</summary>
public static class AssociationWinners
{
    public const byte None = 0;
    public const byte TraderHunter = 1;
    public const byte Robber = 2;
    public const byte Draw = 3;
}

/// <summary>
/// The reputation of the two associations (TraderHunter and Robber) in the Egyptian temples
/// (CAssociationReputationMgr, AssociationReputation.cpp; 0x30 bytes). The game servers add points
/// (0x74DB) and ask for them (0x7CDC); the points go to _AssociationReputation every 10 seconds
/// when they changed (<see cref="AssociationReputationQuery"/> on the overlap task), and the temple
/// gate jobs decide the winner of a temple when it opens (<see cref="DecideTempleWinner"/>).
/// </summary>
public sealed class AssociationReputationManager(ShardServices services)
{
    /// <summary>The points of one temple (ASSOC_TEMPLE_POINTS).</summary>
    public struct TemplePoints
    {
        /// <summary>+0 TraderHunter.</summary>
        public int Hunter;
        /// <summary>+4 Robber.</summary>
        public int Robber;
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => services;

    /// <summary>+04 the Anubis points.</summary>
    public TemplePoints Anubis;
    /// <summary>+0C the Anubis points of the last update.</summary>
    public TemplePoints SavedAnubis;
    /// <summary>+14 the Haroeris points.</summary>
    public TemplePoints Haroeris;
    /// <summary>+1C the Haroeris points of the last update.</summary>
    public TemplePoints SavedHaroeris;

    /// <summary>+24 m_bLoaded.</summary>
    public bool Loaded { get; set; }
    /// <summary>+28 the winner of the Anubis temple (<see cref="AssociationWinners"/>).</summary>
    public int AnubisWinner { get; set; }
    /// <summary>+2C the winner of the Haroeris temple.</summary>
    public int HaroerisWinner { get; set; }

    /// <summary>
    /// The update of the points goes here instead of the overlap task (not in the original: a
    /// test observes the statements). Null: the shard overlap task.
    /// </summary>
    internal Func<AssociationReputationQuery, bool>? PostJob { get; set; }

    /// <summary>
    /// CAssociationReputationMgr::SelectAssociation (0x434910): the reputation of
    /// <paramref name="code"/> ("TraderHunter" / "Robber") in <paramref name="temple"/>; the record
    /// goes back to its table. A failure or no row asserts and gives 0.
    /// </summary>
    public int SelectAssociation(string temple, string code)
    {
        DBTable? table = services.Db.GetTable(ShardTableSlot.AssociatedReputation);
        if (table == null)
        {
            Diagnostics.AssertFail("CAssociationReputationMgr::SelectAssociation: no table");
            return 0;
        }
        List<InstanceAssociatedReputation> list = [];
        if (table.SelectWhere(BuildSelectClause(temple, code), 6, list, 0) == 0)
        {
            table.FreeRecords(list);
            Diagnostics.AssertFail("CAssociationReputationMgr::SelectAssociation: select");
            return 0;
        }
        if (list.Count == 0)
        {
            Diagnostics.AssertFail("CAssociationReputationMgr::SelectAssociation: no row");
            return 0;
        }
        int nReputation = list[0].Reputation;
        table.FreeRecords(list);
        return nReputation;
    }

    /// <summary>The clause of <see cref="SelectAssociation"/>.</summary>
    public static string BuildSelectClause(string temple, string code) =>
        $"WHERE AssociationCodeName = '{code}' and AssociationTypeName = '{temple}'";

    /// <summary>
    /// CAssociationReputationMgr::LoadAssociations (0x434600, OnLocalDataInitialized): the four
    /// reputations, taken as saved; no winners yet.
    /// </summary>
    public void LoadAssociations()
    {
        Anubis.Hunter = SelectAssociation(AssociationTemples.AnubisCode, "TraderHunter");
        Anubis.Robber = SelectAssociation(AssociationTemples.AnubisCode, "Robber");
        SavedAnubis = Anubis;
        Haroeris.Hunter = SelectAssociation(AssociationTemples.HaroerisCode, "TraderHunter");
        Haroeris.Robber = SelectAssociation(AssociationTemples.HaroerisCode, "Robber");
        SavedHaroeris = Haroeris;
        Loaded = true;
        AnubisWinner = AssociationWinners.None;
        HaroerisWinner = AssociationWinners.None;
    }

    /// <summary>AssocRep_TempleIndexFromCode (0x434b70): 0 Anubis, 1 Haroeris, -1 another code.</summary>
    public static int TempleIndexFromCode(string code)
    {
        if (string.Equals(code, AssociationTemples.AnubisCode, StringComparison.Ordinal))
            return AssociationTemples.Anubis;
        return string.Equals(code, AssociationTemples.HaroerisCode, StringComparison.Ordinal) ? AssociationTemples.Haroeris : -1;
    }

    /// <summary>AssocRep_AddTempleCount1 (0x434af0, 0x74DB kind 1 / 3): the hunter points of the temple.</summary>
    public void AddHunterPoint(string temple, int nCount)
    {
        switch (TempleIndexFromCode(temple))
        {
            case AssociationTemples.Anubis:
                Anubis.Hunter += nCount;
                break;
            case AssociationTemples.Haroeris:
                Haroeris.Hunter += nCount;
                break;
        }
    }

    /// <summary>AssocRep_AddTempleCount2 (0x434b10, 0x74DB kind 2): the robber points of the temple.</summary>
    public void AddRobberPoint(string temple, int nCount)
    {
        switch (TempleIndexFromCode(temple))
        {
            case AssociationTemples.Anubis:
                Anubis.Robber += nCount;
                break;
            case AssociationTemples.Haroeris:
                Haroeris.Robber += nCount;
                break;
        }
    }

    /// <summary>AssocRep_GetTempleCount1 (0x434b30, 0x7CDC): the hunter points (an int written as a DWORD), 0 for another code.</summary>
    public uint GetHunterPoint(string temple) => TempleIndexFromCode(temple) switch
    {
        AssociationTemples.Anubis => (uint)Anubis.Hunter,
        AssociationTemples.Haroeris => (uint)Haroeris.Hunter,
        _ => 0,
    };

    /// <summary>AssocRep_GetTempleCount2 (0x434b50, 0x7CDC): the robber points, 0 for another code.</summary>
    public uint GetRobberPoint(string temple) => TempleIndexFromCode(temple) switch
    {
        AssociationTemples.Anubis => (uint)Anubis.Robber,
        AssociationTemples.Haroeris => (uint)Haroeris.Robber,
        _ => 0,
    };

    /// <summary>AssocRep_ResetTempleCount1 (0x434bc0): the hunter points of the temple 0; always true.</summary>
    public bool ResetHunterPoint(int nTemple)
    {
        if (nTemple == AssociationTemples.Anubis)
            Anubis.Hunter = 0;
        else if (nTemple == AssociationTemples.Haroeris)
            Haroeris.Hunter = 0;
        return true;
    }

    /// <summary>AssocRep_ResetTempleCount2 (0x434be0): the robber points of the temple 0; always true.</summary>
    public bool ResetRobberPoint(int nTemple)
    {
        if (nTemple == AssociationTemples.Anubis)
            Anubis.Robber = 0;
        else if (nTemple == AssociationTemples.Haroeris)
            Haroeris.Robber = 0;
        return true;
    }

    /// <summary>The winner of the Anubis temple (0x7CDC; the original reads +0x28).</summary>
    public byte GetAnubisWinner() => (byte)AnubisWinner;

    /// <summary>The winner of the Haroeris temple (0x7CDC; +0x2C).</summary>
    public byte GetHaroerisWinner() => (byte)HaroerisWinner;

    /// <summary>
    /// CAssociationReputationMgr::FlushIfChanged (0x434c00, every 10 s): after the load, with no
    /// negative points and a change since the last update, the points are saved.
    /// </summary>
    public void FlushIfChanged()
    {
        if (Loaded && Anubis.Hunter >= 0 && Anubis.Robber >= 0 && Haroeris.Hunter >= 0 && Haroeris.Robber >= 0 && IsChanged())
            QueueDBUpdate(Haroeris, Anubis);
    }

    /// <summary>
    /// CAssociationReputationMgr::QueueDBUpdate (0x434c40): posts the update of both temples
    /// (<see cref="AssociationReputationQuery"/>) and takes them as saved; false when the job
    /// cannot be posted.
    /// </summary>
    public bool QueueDBUpdate(TemplePoints haroeris, TemplePoints anubis)
    {
        AssociationReputationQuery job = AdminQueryJob.Create<AssociationReputationQuery>(services);
        job.Query = AssociationReputationQuery.BuildQuery(anubis.Hunter, anubis.Robber, haroeris.Hunter, haroeris.Robber);
        bool bPosted = PostJob != null ? PostJob(job) : services.HasMain && services.Main.PostShardOverlapJob(job);
        if (!bPosted)
            return false;
        SavedAnubis = anubis;
        SavedHaroeris = haroeris;
        return true;
    }

    /// <summary>CAssociationReputationMgr::IsChanged (0x434cd0): a point differs from the last update.</summary>
    public bool IsChanged() =>
        Anubis.Hunter != SavedAnubis.Hunter || Anubis.Robber != SavedAnubis.Robber ||
        Haroeris.Hunter != SavedHaroeris.Hunter || Haroeris.Robber != SavedHaroeris.Robber;

    /// <summary>CAssociationReputationMgr::UpdateTemple (0x434d00): the points of the temple start again from 0 and everything is saved.</summary>
    public bool UpdateTemple(int nTemple)
    {
        if (nTemple is AssociationTemples.Anubis or AssociationTemples.Haroeris)
        {
            if (!ResetHunterPoint(nTemple) || !ResetRobberPoint(nTemple))
                return false;
        }
        return QueueDBUpdate(Haroeris, Anubis);
    }

    /// <summary>
    /// CAssociationReputationMgr::DecideTempleWinner (0x434d60, the temple gate jobs): the
    /// association with more points wins the temple (equal: a draw; a teenage service is always a
    /// draw and keeps the points), then <see cref="UpdateTemple"/>. Another temple index does
    /// nothing (true).
    /// </summary>
    public bool DecideTempleWinner(int nTemple)
    {
        bool bTeenage = services.HasMain && services.Main.ShardInfo.Teenage == 1;
        if (bTeenage)
        {
            // Teenage service: no association war, the temple is a draw.
            if (nTemple == AssociationTemples.Anubis)
                AnubisWinner = AssociationWinners.Draw;
            else if (nTemple == AssociationTemples.Haroeris)
                HaroerisWinner = AssociationWinners.Draw;
            return true;
        }
        if (nTemple == AssociationTemples.Anubis)
            AnubisWinner = Winner(Anubis);
        else if (nTemple == AssociationTemples.Haroeris)
            // As the original (upstream 8552db2d): a Haroeris draw is 0. The game servers take 3
            // for Haroeris only on teenage shards (OpenGates and GameMsg_3CDE_TempleGate assert on it).
            HaroerisWinner = Winner(Haroeris, AssociationWinners.None);
        else
            return true;
        return UpdateTemple(nTemple);
    }

    /// <summary>The winner of the points: more hunter points TraderHunter, more robber points Robber, else <paramref name="draw"/>.</summary>
    public static byte Winner(TemplePoints points, byte draw = AssociationWinners.Draw)
    {
        if (points.Hunter > points.Robber)
            return AssociationWinners.TraderHunter;
        if (points.Hunter < points.Robber)
            return AssociationWinners.Robber;
        return draw;
    }
}
