using JmxVsro.BSLib.DB;
using JmxVsro.BSNet;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Guilds;
using JmxVsro.ServerCommon.Records;
using JmxVsro.ServerCommon.Util;

namespace JmxVsro.ServerCommon.TrainingCamp;

/// <summary>
/// A training camp (academy) with its members (CTrainingCampCommon, ServerCommon\
/// TrainingCampCommon.cpp; 0x18 bytes, ctor 0x45de80). The camps live in _TRAININGCAMP, the
/// members in _TRAININGCAMPMEMBER and their buffs in _TRAININGCAMPBUFFSTATUS. The shard manager's
/// CTrainingCamp derives from it.
/// </summary>
/// <remarks>
/// The shard DB (g_pShardDB of the original) is passed in; without one <see cref="Clear"/> does
/// nothing and the loads assert and fail. The selects use connection 6. The game server's members
/// (GetGraduateCount, GetRank, GetFirstWeekSecondsLeft) are SR_GameServer\Social\TrainingCamps\TrainingCamp.cs.
/// </remarks>
public class TrainingCampCommon
{
    /// <summary>The connection index of the training camp selects.</summary>
    public const int SelectConn = 6;

    /// <summary>CTrainingCampCommon::ctor (0x45de80): no records. <paramref name="db"/>: the shard DB of the records.</summary>
    public TrainingCampCommon(ShardDb? db)
    {
        Db = db;
    }

    /// <summary>The shard DB (g_pShardDB).</summary>
    public ShardDb? Db { get; }

    /// <summary>+04 m_pCamp.</summary>
    public InstanceTrainingCamp? Camp { get; set; }

    /// <summary>+08 m_pLeader: the member record of class 0.</summary>
    public InstanceTrainingCampMember? Leader { get; set; }

    /// <summary>+0C m_mapMember: CharID -> member, in CharID order (the order on the wire).</summary>
    public SortedDictionary<uint, TrainingCampMember> Members { get; } = [];

    /// <summary>
    /// 0x45e0d0: binds the camp record (a bound camp or ID 0 asserts) and loads its members
    /// ("WHERE CampID = %d") with their buffs (not for mentors), each added with status 1; the
    /// leader record becomes <see cref="Leader"/> (a second one asserts). False when the member
    /// table is missing or the select fails (the rows are freed).
    /// </summary>
    public virtual bool Load(InstanceTrainingCamp camp)
    {
        if (Camp != null)
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::Load: camp bound");
        if (camp.ID == 0)
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::Load: camp ID 0");
        Camp = camp;

        DBTable? table = MemberTable();
        if (table == null)
            return false;
        List<InstanceTrainingCampMember> rows = [];
        if (table.SelectWhere($"WHERE CampID = {Camp.ID}", SelectConn, rows, 0) == 0)
        {
            table.FreeRecords(rows);
            return false;
        }
        foreach (InstanceTrainingCampMember member in rows)
        {
            List<InstanceTrainingCampBuffStatus> buffs = [];
            if (member.MemberClass != TrainingCampClass.Mentor)
                DBLoadMemberBuffs(Db, (uint)Camp.ID, buffs, (uint)member.CharID);
            AddMember(1, member, null, buffs);
            if (member.MemberClass == TrainingCampClass.Leader)
            {
                if (Leader != null)
                    ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::Load: second leader");
                Leader = member;
            }
        }
        return true;
    }

    /// <summary>
    /// 0x45dfc0: frees every member (<see cref="TrainingCampMember.Cleanup"/>) and the camp record
    /// (to _TRAININGCAMP); nothing without a shard DB.
    /// </summary>
    public virtual void Clear()
    {
        if (Db == null)
            return;
        foreach (TrainingCampMember member in Members.Values)
        {
            TrainingCampMember? toFree = member;
            PooledObject.FreePtr(ref toFree);
        }
        Members.Clear();
        if (Camp != null)
        {
            DBTable? table = Db.GetTable(ShardTableSlot.TrainingCamp);
            if (table == null)
                ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::Clear: no camp table");
            table?.FreeRecord(Camp);
            Camp = null;
        }
    }

    /// <summary>0x45e340: a new member (<see cref="TrainingCampMember.Init"/>) for the record; a duplicate CharID asserts and keeps the old entry.</summary>
    public virtual void AddMember(uint dwStatus, InstanceTrainingCampMember record, object? user,
                                  IReadOnlyList<InstanceTrainingCampBuffStatus> buffs)
    {
        TrainingCampMember member = new(Db);
        member.Init(dwStatus, user, record, buffs);
        if (!Members.TryAdd((uint)record.CharID, member))
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::AddMember: duplicate CharID " + record.CharID);
    }

    /// <summary>0x45e460: the camp data of <paramref name="byMask"/> (<see cref="TrainingCampRecords.WriteCamp"/>), then the members (<see cref="WriteMembersToMsg"/>).</summary>
    public virtual void WriteToMsg(Msg msg, byte byMask)
    {
        TrainingCampRecords.WriteCamp(byMask, Camp!, msg);
        WriteMembersToMsg(msg);
    }

    /// <summary>0x45e3d0: the member count (BYTE) and every member in CharID order.</summary>
    public virtual void WriteMembersToMsg(Msg msg)
    {
        msg.WriteByte((byte)Members.Count);
        foreach (TrainingCampMember member in Members.Values)
            member.WriteToMsg(msg);
    }

    /// <summary>Guild_GetID_45E4F0 (0x45e4f0): the camp ID, 0 without a record.</summary>
    public uint GetID() => Camp != null ? (uint)Camp.ID : 0;

    /// <summary>0x45e490: null for 0 or an unknown character.</summary>
    public TrainingCampMember? FindMember(uint dwCharID)
    {
        if (dwCharID == 0)
            return null;
        return Members.TryGetValue(dwCharID, out TrainingCampMember? member) ? member : null;
    }

    /// <summary>CTrainingCampCommon::IsMemberFlagSet (0x45e500): the member is the leader; false for no member, a member without record asserts.</summary>
    public bool IsMemberLeader(uint dwCharID)
    {
        TrainingCampMember? member = FindMember(dwCharID);
        if (member == null)
            return false;
        if (member.Record == null)
        {
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon::IsMemberLeader: no record");
            return false;
        }
        return member.IsLeader;
    }

    /// <summary>0x45e530: the mentors.</summary>
    public uint CountMentors()
    {
        uint dwCount = 0;
        foreach (TrainingCampMember member in Members.Values)
        {
            if (member.IsMentor)
                ++dwCount;
        }
        return dwCount;
    }

    /// <summary>0x45e5b0: the trainees.</summary>
    public uint CountTrainees()
    {
        uint dwCount = 0;
        foreach (TrainingCampMember member in Members.Values)
        {
            if (member.IsTrainee)
                ++dwCount;
        }
        return dwCount;
    }

    /// <summary>TrainingCamp_IsMentorFull (0x45e5a0): two mentors.</summary>
    public bool IsMentorFull() => CountMentors() >= 2;

    /// <summary>TrainingCamp_IsTraineeFull (0x45e620): five trainees.</summary>
    public bool IsTraineeFull() => CountTrainees() >= 5;

    private DBTable? MemberTable()
    {
        if (Db == null)
        {
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon: no shard DB");
            return null;
        }
        DBTable? table = Db.GetTable(ShardTableSlot.TrainingCampMember);
        if (table == null)
            ServerCommonDiagnostics.AssertFail("CTrainingCampCommon: no member table");
        return table;
    }

    // -- DB loads (free functions of the original) ---------------------------------------------------

    private static DBTable? Table(ShardDb? db, ShardTableSlot slot)
    {
        if (db == null)
        {
            ServerCommonDiagnostics.AssertFail("TrainingCamp DB load: no shard DB");
            return null;
        }
        DBTable? table = db.GetTable(slot);
        if (table == null)
            ServerCommonDiagnostics.AssertFail("TrainingCamp DB load: no table " + slot);
        return table;
    }

    /// <summary>
    /// TrainingCamp_DBLoadMember (0x45e630): the member record of <paramref name="dwCharID"/> in
    /// <paramref name="dwCampID"/> ("WHERE CampID = %d AND CharID = %d"); null for an ID of 0, no
    /// row or a failed select (asserted). More than one row asserts; the first is returned.
    /// </summary>
    public static InstanceTrainingCampMember? DBLoadMember(ShardDb? db, uint dwCharID, uint dwCampID)
    {
        if (dwCampID == 0 || dwCharID == 0)
            return null;
        DBTable? table = Table(db, ShardTableSlot.TrainingCampMember);
        if (table == null)
            return null;
        List<InstanceTrainingCampMember> rows = [];
        if (table.SelectWhere($"WHERE CampID = {(int)dwCampID} AND CharID = {(int)dwCharID}", SelectConn, rows, 0) == 0)
        {
            table.FreeRecords(rows);
            ServerCommonDiagnostics.AssertFail("TrainingCamp_DBLoadMember: select failed");
            return null;
        }
        if (rows.Count == 0)
            return null;
        if (rows.Count > 1)
            ServerCommonDiagnostics.AssertFail("TrainingCamp_DBLoadMember: more than one row");
        return rows[0];
    }

    /// <summary>
    /// TrainingCamp_DBLoadMemberBuffs (0x45e780): the buff records of a member by slot ("WHERE
    /// CampID = %d AND RecipientCharID = %d ORDER BY BuffSlotIdx ASC") appended to
    /// <paramref name="list"/>; true when there is at least one. False for an ID of 0 or a failed
    /// select (the list is freed, asserted).
    /// </summary>
    public static bool DBLoadMemberBuffs(ShardDb? db, uint dwCampID, List<InstanceTrainingCampBuffStatus> list, uint dwCharID)
    {
        if (dwCampID == 0 || dwCharID == 0)
            return false;
        DBTable? table = Table(db, ShardTableSlot.TrainingCampBuffStatus);
        if (table == null)
            return false;
        string clause = $"WHERE CampID = {(int)dwCampID} AND RecipientCharID = {(int)dwCharID} ORDER BY BuffSlotIdx ASC";
        if (table.SelectWhere(clause, SelectConn, list, 0) == 0)
        {
            table.FreeRecords(list);
            ServerCommonDiagnostics.AssertFail("TrainingCamp_DBLoadMemberBuffs: select failed");
            return false;
        }
        return list.Count != 0;
    }

    /// <summary>
    /// TrainingCamp_DBLoadCamp (0x45ebf0): the camp record ("WHERE ID = %d"); null for no row or a
    /// failed select (asserted). More than one row asserts; the first is returned.
    /// </summary>
    public static InstanceTrainingCamp? DBLoadCamp(ShardDb? db, uint dwCampID)
    {
        DBTable? table = Table(db, ShardTableSlot.TrainingCamp);
        if (table == null)
            return null;
        List<InstanceTrainingCamp> rows = [];
        if (table.SelectWhere($"WHERE ID = {(int)dwCampID}", SelectConn, rows, 0) == 0)
        {
            table.FreeRecords(rows);
            ServerCommonDiagnostics.AssertFail("TrainingCamp_DBLoadCamp: select failed");
            return null;
        }
        if (rows.Count == 0)
            return null;
        if (rows.Count > 1)
            ServerCommonDiagnostics.AssertFail("TrainingCamp_DBLoadCamp: more than one row");
        return rows[0];
    }
}

/// <summary>
/// The training camp manager base (CTrainingCampMgrCommon, 0x10 bytes; ctor 0x45e830): the camps
/// by ID. The shard manager's CTrainingCampManager derives from it and supplies
/// <see cref="Reload"/> (vf03) and <see cref="AddCamp"/> (vf04, which creates the camp, loads it
/// and adds it to <see cref="Camps"/>).
/// </summary>
public abstract class TrainingCampMgrCommon
{
    /// <summary>A manager of the shard DB <paramref name="db"/> (g_pShardDB).</summary>
    protected TrainingCampMgrCommon(ShardDb? db)
    {
        Db = db;
    }

    /// <summary>The shard DB.</summary>
    public ShardDb? Db { get; }

    /// <summary>+04 m_mapCamp: camp ID -> camp, in ID order.</summary>
    public SortedDictionary<uint, TrainingCampCommon> Camps { get; } = [];

    /// <summary>
    /// 0x45e950: every camp of _TRAININGCAMP ("WHERE ID &lt;&gt; 0") through <see cref="AddCamp"/>.
    /// False (asserted) without the table or when the select fails (the rows are freed).
    /// </summary>
    public virtual bool Load()
    {
        if (Db == null)
        {
            ServerCommonDiagnostics.AssertFail("CTrainingCampMgrCommon::Load: no shard DB");
            return false;
        }
        DBTable? table = Db.GetTable(ShardTableSlot.TrainingCamp);
        if (table == null)
        {
            ServerCommonDiagnostics.AssertFail("CTrainingCampMgrCommon::Load: no camp table");
            return false;
        }
        List<InstanceTrainingCamp> rows = [];
        if (table.SelectWhere("WHERE ID <> 0", TrainingCampCommon.SelectConn, rows, 0) == 0)
        {
            table.FreeRecords(rows);
            ServerCommonDiagnostics.AssertFail("CTrainingCampMgrCommon::Load: select failed");
            return false;
        }
        foreach (InstanceTrainingCamp camp in rows)
            AddCamp(camp);
        return true;
    }

    /// <summary>0x45eb30: clears and drops every camp.</summary>
    public virtual void Clear()
    {
        foreach (TrainingCampCommon camp in Camps.Values)
            camp.Clear();
        Camps.Clear();
    }

    /// <summary>vf03: reloads everything (the shard manager's always returns true).</summary>
    public abstract bool Reload();

    /// <summary>vf04: the camp of the record.</summary>
    public abstract TrainingCampCommon? AddCamp(InstanceTrainingCamp camp);

    /// <summary>MgrCommon_Reset_441900 (0x441900): <see cref="Clear"/>, then <see cref="Load"/>.</summary>
    public bool ClearAndLoad()
    {
        Clear();
        return Load();
    }

    /// <summary>CTrainingCampMgrCommon::FindCamp (0x40be70): null for ID 0 or an unknown camp.</summary>
    public TrainingCampCommon? FindCamp(uint dwCampID)
    {
        if (dwCampID == 0)
            return null;
        return Camps.TryGetValue(dwCampID, out TrainingCampCommon? camp) ? camp : null;
    }
}
