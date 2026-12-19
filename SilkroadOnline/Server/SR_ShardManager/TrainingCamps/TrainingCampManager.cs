using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Transactions;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.TrainingCamps;

/// <summary>
/// The training camps (academies) of the shard (CTrainingCampManager, TrainingCamp.cpp; static
/// object 0x89a660, g_pTrainingCampManager 0x8a8930): the camps and their members, the recruit
/// board (<see cref="Board"/>) and the mentor applications. Requests come from the game servers
/// with 0x7C80 (answered with 0xBC80), 0x7C81 and 0x7C00 (0x747E); changes go to the game servers
/// as 0x3C80. The statements run on the main thread (<see cref="Sql"/>), as the original does.
/// </summary>
/// <remarks>
/// Split by topic: this file has the camps, the members and the mentor applications;
/// <c>TrainingCampManager.Requests.cs</c> the 0x7C80 / 0x7C81 requests.
/// </remarks>
public sealed partial class TrainingCampManager : TrainingCampMgrCommon
{
    private readonly ShardServices _services;
    /// <summary>+98 m_mapCharCamp: the camp of every member by CharID.</summary>
    private readonly Dictionary<uint, TrainingCamp> _charCamps = [];

    /// <summary>CTrainingCampManager::ctor (0x456e10): no camps, an empty recruit board.</summary>
    public TrainingCampManager(ShardServices services)
        : base(services.Db)
    {
        _services = services;
        Sql = new TrainingCampSql(services);
        Board = new TrainingCampRecruitBoard(services.Users);
    }

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => _services;

    /// <summary>The training camp statements (a test may replace it).</summary>
    public TrainingCampSql Sql { get; set; }

    /// <summary>The recruit board (the CRegMatchMgr base of the original).</summary>
    public TrainingCampRecruitBoard Board { get; }

    /// <summary>The camps of the members by CharID.</summary>
    public IReadOnlyDictionary<uint, TrainingCamp> CharCamps => _charCamps;

    /// <summary>
    /// Every message the training camps send, with the session it goes to (0: a broadcast to the
    /// game servers). Not in the original: an observer for the tests.
    /// </summary>
    internal Action<uint, Msg>? SentMessages { get; set; }

    /// <summary>The local time (GetLocalTime of the evaluation date). Not in the original: a test may replace it.</summary>
    internal Func<DateTime> LocalNow { get; set; } = static () => DateTime.Now;

    /// <summary>SendAndRelease (TrainingCamp.cpp): the message to one session.</summary>
    internal void Send(uint dwSessionID, Msg msg)
    {
        SentMessages?.Invoke(dwSessionID, msg);
        if (_services.HasMain)
            _services.Main.SendToSession(dwSessionID, msg);
    }

    /// <summary>Broadcast (TrainingCamp.cpp): to the running game servers except <paramref name="dwExceptSession"/>.</summary>
    internal void Broadcast(Msg msg, uint dwExceptSession)
    {
        SentMessages?.Invoke(0, msg);
        if (_services.HasMain)
            _services.Main.BroadcastToGameServers(msg, dwExceptSession);
        else
            Diagnostics.AssertFail("CTrainingCampManager: no main process");
    }

    /// <summary>CMainProcess::BroadcastToAllGameServers: to every game server of the shard (Reload).</summary>
    private void BroadcastToAll(Msg msg)
    {
        SentMessages?.Invoke(0, msg);
        if (_services.HasMain)
            _services.Main.BroadcastToAllGameServers(msg);
        else
            Diagnostics.AssertFail("CTrainingCampManager::Reload: no main process");
    }

    private void SendMentorAnswer(User user, byte byAnswer) => Send(user.SessionID, TrainingCampMessages.MentorAnswer(user.JID, byAnswer));

    private void SendMentorError(User user, ushort wCode) => Send(user.SessionID, TrainingCampMessages.MentorError(user.JID, wCode));

    // -------------------------------------------------------------------------------------------
    // Load and reload

    /// <summary>
    /// 0x457190 (vf01, OnLocalDataInitialized): the camps (<see cref="TrainingCampMgrCommon.Load"/>),
    /// the camp of every member, then the start-up honor ranking (the original runs the update
    /// when the check gives false).
    /// </summary>
    public override bool Load()
    {
        if (!base.Load())
            return false;
        foreach (TrainingCampCommon common in Camps.Values)
        {
            if (common is not TrainingCamp camp)
                continue;
            foreach (uint dwCharID in camp.Members.Keys)
                _charCamps.TryAdd(dwCharID, camp);
        }
        if (!TrainingCamp.DBIsHonorUpdateNeeded(Sql))
            TrainingCamp.DBUpdateHonorRank(this);
        return true;
    }

    /// <summary>
    /// 0x4572a0 (vf03): everything again (the process exits when that fails), the recruit board
    /// bound to the new camps (<see cref="RefreshRecruitCamps"/>), 0x3C80 subtype 8 to every game
    /// server. Always true.
    /// </summary>
    public override bool Reload()
    {
        _charCamps.Clear();
        if (!ClearAndLoad())
            Environment.Exit(0);
        RefreshRecruitCamps();
        BroadcastToAll(TrainingCampMessages.Notify(TrainingCampNotifyTypes.Reloaded));
        return true;
    }

    /// <summary>
    /// CTrainingCampManager::RefreshRecruitCamps (no address in the C++: the reload replaces every
    /// camp object): the board entries are bound again to the camps by camp ID (Dw04); an entry
    /// whose registrant is gone, is no longer the leader of that camp or has another entry ID is
    /// dropped (the user's entry ID cleared). The list pages are built again.
    /// </summary>
    public void RefreshRecruitCamps()
    {
        uint[] ids = [.. Board.Entries.Keys];
        foreach (uint dwID in ids)
        {
            if (!Board.Entries.TryGetValue(dwID, out TrainingCampRegData? reg))
                continue;
            User? user = _services.Users.FindUserByJID(reg.JID);
            TrainingCamp? camp = FindTrainingCamp(reg.Dw04);
            if (user != null && user.CampRegID == dwID && camp != null && user.TrainingCampID == reg.Dw04 &&
                camp.IsMemberLeader(user.CharID))
            {
                reg.Camp = camp;
                continue;
            }
            if (user != null && user.CampRegID == dwID)
                user.CampRegID = 0;
            Board.Unregister(reg.JID, dwID);
        }
        Board.RebuildListMsgs();
    }

    /// <summary>
    /// 0x457340 (vf04): a camp for the record (loaded with its members) in the camp list and its
    /// members in the character map; null for a camp that cannot be loaded (its record is freed).
    /// A camp ID that exists asserts and keeps the old camp.
    /// </summary>
    public override TrainingCampCommon? AddCamp(InstanceTrainingCamp record)
    {
        TrainingCamp camp = new(this);
        if (!camp.Load(record))
        {
            // delete pCamp: ~CTrainingCampCommon clears the camp.
            camp.Clear();
            return null;
        }
        if (!Camps.TryAdd((uint)record.ID, camp))
            Diagnostics.AssertFail($"CTrainingCampManager::AddCamp: camp {record.ID} exists");
        foreach (uint dwCharID in camp.Members.Keys)
            _charCamps.TryAdd(dwCharID, camp);
        return camp;
    }

    /// <summary>CTrainingCampManager::FindTrainingCamp: the camp of the ID as the shard's class.</summary>
    public TrainingCamp? FindTrainingCamp(uint dwCampID) => FindCamp(dwCampID) as TrainingCamp;

    /// <summary>0x455ef0: the member's camp (an existing entry stays).</summary>
    public void InsertCharCampMap(uint dwCharID, TrainingCamp camp) => _charCamps.TryAdd(dwCharID, camp);

    /// <summary>0x455f20.</summary>
    public void EraseCharCampMap(uint dwCharID) => _charCamps.Remove(dwCharID);

    /// <summary>CTrainingCampManager::FindCampByChar (0x455f70): the camp the character is a member of, null if none.</summary>
    public TrainingCamp? FindCampByChar(uint dwCharID) => _charCamps.GetValueOrDefault(dwCharID);

    /// <summary>
    /// CTrainingCampManager::IsCampLeaderOnline (0x457060): the leader of the camp is online and has
    /// a recruit board entry.
    /// </summary>
    public bool IsLeaderRecruiting(uint dwCampID)
    {
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp?.Leader == null)
            return false;
        TrainingCampMember? leader = camp.FindMember((uint)camp.Leader.CharID);
        if (leader?.Record == null)
            return false;
        User? user = _services.Users.FindUserByCharName(leader.Name ?? string.Empty);
        return user != null && user.CampRegID != 0;
    }

    // -------------------------------------------------------------------------------------------
    // Camps and members

    /// <summary>
    /// 0x4574c0: _TRAINING_CAMP_DELCAMP (<see cref="DBDeleteCamp"/>); on success the camp is
    /// dropped and the recruit board bound again. 1 or the error.
    /// </summary>
    public ushort DeleteCamp(uint dwCampID, uint dwCharID)
    {
        if (FindCamp(dwCampID) is not TrainingCamp camp)
            return TrainingCampResults.NoCamp;
        ushort wResult = DBDeleteCamp(dwCharID, camp);
        if (wResult == TrainingCampResults.Ok)
        {
            // delete: ~CTrainingCampCommon gives the camp record back to its table.
            camp.Clear();
            Camps.Remove(dwCampID);
            RefreshRecruitCamps();
        }
        return wResult;
    }

    /// <summary>
    /// 0x456b50: _TRAINING_CAMP_DELCAMP (-2000 not the leader, -1000 no camp); on success every
    /// member leaves the character map, its user loses the camp and the member is freed. 1, 3
    /// without a camp record, 2 or the error.
    /// </summary>
    public ushort DBDeleteCamp(uint dwCharID, TrainingCamp camp)
    {
        if (camp.Camp == null)
            return 3;
        uint dwCampID = (uint)camp.Camp.ID;
        if (dwCampID == 0)
            return TrainingCampResults.Failed;
        if ((Sql.Exec(TrainingCampSql.DelCamp(dwCampID, dwCharID), out int nRet) & ~1) != 0)
            return TrainingCampResults.Failed;
        if (nRet <= 0)
        {
            if (nRet == -2000)
                return TrainingCampResults.NotLeader;
            return nRet == -1000 ? TrainingCampResults.NoCamp : TrainingCampResults.Failed;
        }
        foreach ((uint dwMemberCharID, TrainingCampMember member) in camp.Members)
        {
            EraseCharCampMap(dwMemberCharID);
            if (member.User is User user)
                user.TrainingCampID = 0;
            TrainingCampMember? toFree = member;
            PooledObject.FreePtr(ref toFree);
        }
        camp.Members.Clear();
        return TrainingCampResults.Ok;
    }

    /// <summary>
    /// CTrainingCampManager::KickMember (0x458a60): the member leaves (<see cref="TrainingCamp.DBDelMember"/>;
    /// reason 3: the character is deleted for good) and the game servers hear of it (0x3C80
    /// subtype 3). 1 or the error.
    /// </summary>
    public ushort KickMember(byte byReason, uint dwCampID, uint dwCharID)
    {
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp == null)
            return TrainingCampResults.NoCamp;
        ushort wResult = camp.DBDelMember(byReason, dwCampID, dwCharID);
        if (wResult == TrainingCampResults.Ok)
        {
            EraseCharCampMap(dwCharID);
            Broadcast(TrainingCampMessages.MemberLeft(TrainingCampNotifyTypes.MemberKicked, dwCampID, dwCharID, byReason), 0);
        }
        return wResult;
    }

    /// <summary>
    /// 0x458ab0: the member graduates (<see cref="TrainingCamp.DBMemberGraduate"/>) and the game
    /// servers hear of it (0x3C80 subtype 4). 1 or the error.
    /// </summary>
    public ushort GraduateMember(uint dwCampID, uint dwCharID, byte byReason, int nHonor)
    {
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp == null)
            return TrainingCampResults.NoCamp;
        ushort wResult = camp.DBMemberGraduate(dwCampID, dwCharID, nHonor);
        if (wResult == TrainingCampResults.Ok)
        {
            EraseCharCampMap(dwCharID);
            Broadcast(TrainingCampMessages.MemberLeft(TrainingCampNotifyTypes.MemberGraduated, dwCampID, dwCharID, byReason), 0);
        }
        return wResult;
    }

    /// <summary>
    /// The new member after _TRAINING_CAMP_ADDMEMBER (the inlined part of OnAddMember and
    /// AddMember): its record (null, asserted, when it cannot be read) and buffs (not for a
    /// mentor; none asserts), the user gets the camp, the member joins the camp and the character
    /// map.
    /// </summary>
    private InstanceTrainingCampMember? LoadNewMember(TrainingCamp camp, uint dwCampID, uint dwCharID, User user, uint dwStatus)
    {
        InstanceTrainingCampMember? record = TrainingCampCommon.DBLoadMember(Db, dwCharID, dwCampID);
        if (record == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager: the new member cannot be loaded");
            return null;
        }
        List<InstanceTrainingCampBuffStatus> buffs = [];
        if (record.MemberClass != TrainingCampClass.Mentor && !TrainingCampCommon.DBLoadMemberBuffs(Db, dwCampID, buffs, dwCharID))
            Diagnostics.AssertFail("CTrainingCampManager: no buffs of the new member");
        user.TrainingCampID = dwCampID;
        camp.AddMember(dwStatus, record, user, buffs);
        InsertCharCampMap(dwCharID, camp);
        return record;
    }

    /// <summary>
    /// 0x459400: the applicant of an accepted mentor job joins <paramref name="dwCampID"/>
    /// (_TRAINING_CAMP_ADDMEMBER, the record, 0x3C80 subtype 21, the online state); the list pages
    /// are built again while the leader recruits. 1 or the error.
    /// </summary>
    public ushort AddMember(uint dwCampID, User user)
    {
        uint dwCharID = user.CharID;
        if (dwCharID == 0)
        {
            Diagnostics.AssertFail("CTrainingCampManager::AddMember: no character");
            return TrainingCampResults.Failed;
        }
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager::AddMember: no camp");
            return TrainingCampResults.NoCamp;
        }
        ushort wResult = TrainingCamp.DBAddMember(Sql, dwCampID, dwCharID);
        if (wResult != TrainingCampResults.Ok)
            return wResult;
        InstanceTrainingCampMember? record = LoadNewMember(camp, dwCampID, dwCharID, user, 0);
        if (record == null)
            return TrainingCampResults.Failed;
        Broadcast(TrainingCampMessages.MemberAdded(TrainingCampNotifyTypes.MemberAddedByApply, dwCampID, record), 0);
        camp.RefreshMemberStatus(dwCharID, 1, 0, user);
        if (IsLeaderRecruiting(dwCampID))
            Board.RebuildListMsgs();
        return TrainingCampResults.Ok;
    }

    /// <summary>
    /// The leader's board entry goes when the camp has no room left for what it asks for (flag 1
    /// trainees, flag 2 mentors). The inlined part of OnAddMember and ProcessMentorJob.
    /// </summary>
    private void UnregisterIfFull(TrainingCamp camp, TrainingCampRegData reg, User leader, uint dwRegID)
    {
        bool bTraineeFull = true;
        if ((reg.Flags & 1) != 0)
            bTraineeFull = camp.IsTraineeFull();
        if (((reg.Flags & 2) == 0 || camp.IsMentorFull()) && bTraineeFull)
        {
            Board.Unregister(leader.JID, dwRegID);
            leader.CampRegID = 0;
        }
    }

    /// <summary>
    /// CTrainingCampManager::ProcessMentorJob (0x459b30): the leader's answer to an application (0
    /// refused, 1 accepted, 2 timeout). Refused and timed out: the applicant hears the answer.
    /// Accepted: with both online and the leader's entry and camp still valid, the applicant joins
    /// (<see cref="AddMember"/>), both hear the answer and the entry goes when the camp is full;
    /// otherwise both (or the one online) get the error (0x3C80 subtype 20).
    /// </summary>
    public void ProcessMentorJob(MentorJob job, byte byAnswer)
    {
        User? applicant = _services.Users.FindUserByJID(job.RequesterJID);
        User? leader = _services.Users.FindUserByJID(job.TargetJID);
        TrainingCampRegData? reg = Board.Find(job.Request.RegID);
        if (reg != null)
            reg.Pending = false;

        if (byAnswer is 0 or 2)
        {
            if (applicant != null)
                SendMentorAnswer(applicant, byAnswer);
            return;
        }
        if (byAnswer != 1)
        {
            Diagnostics.AssertFail($"CTrainingCampManager::ProcessMentorJob: answer {byAnswer}");
            return;
        }

        if (applicant == null || leader == null)
        {
            User? other = applicant ?? leader;
            if (other != null)
                SendMentorError(other, TrainingCampResults.NoUser);
            return;
        }
        if (reg == null || reg.JID != leader.JID || leader.CampRegID != job.Request.RegID)
        {
            SendMentorError(applicant, TrainingCampResults.NoReg);
            SendMentorError(leader, TrainingCampResults.NoReg);
            return;
        }
        TrainingCamp? camp = FindTrainingCamp(leader.TrainingCampID);
        if (camp == null || camp != reg.Camp || !camp.IsMemberLeader(leader.CharID))
        {
            SendMentorError(applicant, TrainingCampResults.NoCamp);
            SendMentorError(leader, TrainingCampResults.NoCamp);
            return;
        }
        ushort wResult = AddMember(leader.TrainingCampID, applicant);
        if (wResult != TrainingCampResults.Ok)
        {
            SendMentorError(applicant, wResult);
            SendMentorError(leader, wResult);
            return;
        }

        SendMentorAnswer(applicant, byAnswer);
        SendMentorAnswer(leader, byAnswer);
        UnregisterIfFull(camp, reg, leader, job.Request.RegID);
        Board.RebuildListMsgs();
    }

    /// <summary>
    /// The class check of an application (OnApplyToRecruit): up to level 39 a trainee, 40 .. 59 a
    /// mentor, above 3; the camp must have room and the entry must ask for the class. 1 when the
    /// application may go on.
    /// </summary>
    public static ushort CheckApplication(byte byLevel, TrainingCamp camp, byte byFlags)
    {
        if (byLevel <= 39)
        {
            if (camp.IsTraineeFull())
                return TrainingCampResults.TraineeFull;
            return (byFlags & 1) == 0 ? TrainingCampResults.RegClass : TrainingCampResults.Ok;
        }
        if (byLevel > 59)
            return 3;
        if (camp.IsMentorFull())
            return TrainingCampResults.MentorFull;
        return (byFlags & 2) == 0 ? TrainingCampResults.RegClass : TrainingCampResults.Ok;
    }

    /// <summary>
    /// TrainingCamp_HandleReq7C00_ApplyToRecruit (0x45a010, 0x7C00 with 0x747E): the application
    /// of a user without camp to a board entry; when the class fits, no other application waits
    /// and the leader is online, a <see cref="MentorJob"/> of 15 s asks the leader. 1 when the job
    /// started, otherwise the 0x3C01 error.
    /// </summary>
    public ushort OnApplyToRecruit(uint dwJID, ushort wOpcode, Msg msg)
    {
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
            return TrainingCampResults.Failed;
        MentorJob job = new(_services);
        ushort wResult;
        if (wOpcode != TrainingCampOpcodes.ApplyReq)
        {
            Diagnostics.AssertFail($"CTrainingCampManager::OnApplyToRecruit: 0x{wOpcode:X4}");
            wResult = TrainingCampResults.Failed;
        }
        else if (user.TrainingCampID != 0)
        {
            wResult = TrainingCampResults.InCamp;
        }
        else
        {
            TrainingCampApplyReq req = job.Request;
            req.Clear();
            req.ReadFromMsg(msg);
            TrainingCampRegData? reg = Board.Find(req.RegID);
            if (reg == null)
            {
                wResult = TrainingCampResults.NoReg;
            }
            else
            {
                if (reg.Camp == null)
                    Diagnostics.AssertFail("CTrainingCampManager::OnApplyToRecruit: entry without camp");
                wResult = CheckApplication(req.Level, reg.Camp!, reg.Flags);
                User? leader = null;
                if (wResult == TrainingCampResults.Ok && reg.Pending)
                {
                    wResult = TrainingCampResults.RegPending;
                }
                else if (wResult == TrainingCampResults.Ok && (leader = _services.Users.FindUserByJID(reg.JID)) == null)
                {
                    wResult = TrainingCampResults.NoLeader;
                }
                else if (wResult == TrainingCampResults.Ok)
                {
                    reg.Pending = true;
                    job.Init(dwJID, wOpcode, reg.JID, 15.0f, 0, 0);
                    job.TargetSessionID = leader!.SessionID;
                    if (_services.Transactions.StartJob(job, user, msg))
                        return TrainingCampResults.Ok;
                    reg.Pending = false;
                    job.Release();
                    return TrainingCampResults.Failed;
                }
            }
        }
        job.Release();
        return wResult;
    }

    /// <summary>
    /// TrainingCamp_UnregisterOnLogout (0x459ad0, CUser::Reset): the board entry of the user goes
    /// and the list pages are built again; a failure is logged.
    /// </summary>
    public void UnregisterOnLogout(User user)
    {
        if (Board.Unregister(user.JID, user.CampRegID))
        {
            Board.RebuildListMsgs();
            return;
        }
        Log.Printf(LogFlags.Warning, $"Failed to unregister training camp by Char[{user.CharName}] logout!");
    }
}
