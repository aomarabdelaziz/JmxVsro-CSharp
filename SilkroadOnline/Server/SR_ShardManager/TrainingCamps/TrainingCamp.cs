using OpenVSRO.BSLib.DB;
using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.TrainingCamps;

/// <summary>
/// A training camp of the shard (CTrainingCamp, TrainingCamp.cpp; 0x18 bytes, ctor 0x455fd0):
/// the common camp with the member operations that change the DB. The statements run on the
/// main thread (<see cref="TrainingCampManager.Sql"/>), as the original does.
/// </summary>
public sealed class TrainingCamp(TrainingCampManager manager) : TrainingCampCommon(manager.Services.Db)
{
    /// <summary>The update group of the comment title and comment.</summary>
    private const int CampGroupComment = 4;
    /// <summary>The longest title (bytes).</summary>
    public const int MaxTitleBytes = 0x80;
    /// <summary>The longest comment (bytes).</summary>
    public const int MaxCommentBytes = 0x800;

    /// <summary>The manager of the camp.</summary>
    public TrainingCampManager Manager => manager;

    /// <summary>The services of the shard.</summary>
    public ShardServices Services => manager.Services;

    private TrainingCampSql Sql => manager.Sql;

    /// <summary>
    /// 0x4560a0: the leader's current and maximum level, RefObjID and name, the graduates, the
    /// rank, the mentor and the trainee count. A camp without record or leader asserts (nothing
    /// is written without a leader).
    /// </summary>
    public void WriteSummaryToMsg(Msg msg)
    {
        if (Camp == null)
            Diagnostics.AssertFail("CTrainingCamp::WriteSummaryToMsg: no camp");
        if (Leader == null)
        {
            Diagnostics.AssertFail("CTrainingCamp::WriteSummaryToMsg: no leader");
            return;
        }
        uint dwTrainees = CountTrainees();
        uint dwMentors = CountMentors();
        msg.WriteByte(Leader.CharCurLevel).WriteByte(Leader.CharMaxLevel).WriteInt32(Leader.RefObjID).WriteString(Leader.CharName)
           .WriteInt32(Camp!.GraduateCount).WriteByte(Camp.Rank).WriteUInt32(dwMentors).WriteUInt32(dwTrainees);
    }

    /// <summary>
    /// CTrainingCamp::UpdateMemberStats_Notify3C80 (0x456350): the DWORD and the four WORDs of the
    /// member, then 0x3C80 subtype 13 to the game servers except <paramref name="dwExceptSession"/>.
    /// Nothing for an unknown member.
    /// </summary>
    public void UpdateMemberStats(uint dwExceptSession, uint dwCharID, uint dwValue, ushort w1, ushort w2, ushort w3, ushort w4)
    {
        TrainingCampMember? member = FindMember(dwCharID);
        if (member == null)
            return;
        member.Dw08 = dwValue;
        member.Aw0C[0] = w1;
        member.Aw0C[1] = w2;
        member.Aw0C[2] = w3;
        member.Aw0C[3] = w4;
        manager.Broadcast(TrainingCampMessages.MemberStats(GetID(), dwCharID, dwValue, w1, w2, w3, w4), dwExceptSession);
    }

    /// <summary>
    /// CTrainingCamp::RefreshMemberStatus (0x456470): type 1 the online state (value 0 entered the
    /// game with <paramref name="user"/>, 1 left), 2 / 6 the maximum / current level (the procedure
    /// on the DB, then the record), 3 the honor points, 7 the RefObjID; another type asserts. The
    /// change goes to the game servers (0x3C80 subtype 5) in every case.
    /// </summary>
    public void RefreshMemberStatus(uint dwCharID, byte byType, uint dwValue, User? user)
    {
        TrainingCampMember? member;
        switch (byType)
        {
            case 1:
                member = FindMember(dwCharID);
                if (member != null)
                {
                    if (dwValue == 0)
                    {
                        if (user == null)
                            Diagnostics.AssertFail("CTrainingCamp::RefreshMemberStatus: no user");
                        member.User = user;
                    }
                    else if (dwValue == 1)
                    {
                        member.User = null;
                    }
                }
                break;
            case 2:
            case 6:
                member = FindMember(dwCharID);
                if (member != null)
                {
                    Sql.ExecDirectWithReturnValue(TrainingCampSql.RefreshMemberStatus(GetID(), dwCharID, byType, dwValue), false, out _);
                    if (byType == 2)
                        member.Record!.CharMaxLevel = (byte)dwValue;
                    else
                        member.Record!.CharCurLevel = (byte)dwValue;
                }
                break;
            case 3:
                member = FindMember(dwCharID);
                if (member != null)
                    member.Record!.HonorPoint = (int)dwValue;
                break;
            case 7:
                member = FindMember(dwCharID);
                if (member != null)
                    member.Record!.RefObjID = (int)dwValue;
                break;
            default:
                Diagnostics.AssertFail($"CTrainingCamp::RefreshMemberStatus: type {byType}");
                break;
        }
        manager.Broadcast(TrainingCampMessages.MemberStatus(GetID(), dwCharID, byType, dwValue), 0);
    }

    /// <summary>
    /// The result of _TRAINING_CAMP_DELMEMBER up to 0: -1 no member, -2000 no camp, -2001 not the
    /// leader, another value a failure (2).
    /// </summary>
    public static ushort DelMemberResult(int nRet)
    {
        if (nRet > -2000)
            return nRet == -1 ? TrainingCampResults.NoMember : TrainingCampResults.Failed;
        if (nRet == -2000)
            return TrainingCampResults.NoCamp;
        if (nRet == -2001)
            return TrainingCampResults.NotLeader;
        return TrainingCampResults.Failed;
    }

    /// <summary>
    /// 0x4566d0: the member leaves. Reason 2 (kicked by the leader) is refused while the leader
    /// recruits; reason 3 (the character is deleted) skips _TRAINING_CAMP_DELMEMBER. The user of
    /// the member loses the camp and the member is freed. 1 or the error.
    /// </summary>
    public ushort DBDelMember(byte byReason, uint dwCampID, uint dwCharID)
    {
        if (dwCampID == 0 || dwCharID == 0)
            return 5;
        TrainingCampMember? member = FindMember(dwCharID);
        if (member == null)
            return TrainingCampResults.NoMember;
        if (member.IsLeader)
            return TrainingCampResults.IsLeader;

        if (byReason != 3)
        {
            byte byKicked = 0;
            if (byReason == 2)
            {
                if (Leader == null)
                    return TrainingCampResults.NoLeader;
                User? leader = Services.Users.FindUserByCharName(Leader.CharName);
                if (leader != null && leader.CampRegID != 0)
                    return TrainingCampResults.LeaderRecruiting;
                byKicked = 1;
            }
            if ((Sql.Exec(TrainingCampSql.DelMember(dwCampID, dwCharID, byKicked), out int nRet) & ~1) != 0)
                return TrainingCampResults.Failed;
            if (nRet <= 0)
                return DelMemberResult(nRet);
        }

        FreeMember(dwCharID, member);
        return TrainingCampResults.Ok;
    }

    /// <summary>
    /// The result of _TRAINING_CAMP_MEMBER_GRADUATE up to 0: -1, -2002 and -2003 no member, -2000
    /// no camp, -2001 not the leader, another value a failure (2).
    /// </summary>
    public static ushort GraduateResult(int nRet)
    {
        if (nRet > -2000)
            return nRet == -1 ? TrainingCampResults.NoMember : TrainingCampResults.Failed;
        if (nRet == -2000)
            return TrainingCampResults.NoCamp;
        if (nRet < -2003)
            return TrainingCampResults.Failed;
        if (nRet <= -2002)
            return TrainingCampResults.NoMember;
        if (nRet == -2001)
            return TrainingCampResults.NotLeader;
        return TrainingCampResults.Failed;
    }

    /// <summary>The honor of a mentor for a graduate: a tenth (float 0.1 as double, truncated) of the leader's.</summary>
    public static int MentorHonor(uint dwHonor) => (int)(long)(dwHonor * (double)0.1f);

    /// <summary>
    /// 0x4568a0: _TRAINING_CAMP_MEMBER_GRADUATE. A trainee counts as graduate of the camp; one that
    /// joined at level 30 or below adds <paramref name="nHonor"/> to the camp's evaluation (dated
    /// now) and gives the leader its graduate honor and every mentor a tenth of it. Then the user
    /// of the member loses the camp and the member is freed. 1 or the error.
    /// </summary>
    public ushort DBMemberGraduate(uint dwCampID, uint dwCharID, int nHonor)
    {
        if (dwCampID == 0 || dwCharID == 0)
            return 5;
        TrainingCampMember? member = FindMember(dwCharID);
        if (member == null)
            return TrainingCampResults.NoMember;
        if (member.IsLeader)
            return TrainingCampResults.IsLeader;

        if ((Sql.Exec(TrainingCampSql.MemberGraduate(dwCampID, dwCharID, nHonor), out int nRet) & ~1) != 0)
            return TrainingCampResults.Failed;
        if (nRet <= 0)
            return GraduateResult(nRet);

        if (member.IsTrainee)
        {
            Camp!.GraduateCount += 1;
            if (member.Record!.CharJoinedLevel <= 30)
            {
                Camp.EvaluationPoint += nHonor;
                Camp.LatestEvaluationDate = DBTimestamps.OfLocal(manager.LocalNow());
                // The leader gets the full honor of the graduate, every mentor a tenth.
                uint dwHonor = (uint)member.GetGraduateHonor();
                int nMentorHonor = MentorHonor(dwHonor);
                foreach (TrainingCampMember other in Members.Values)
                {
                    if (other.CharID == member.CharID)
                        continue;
                    if (other.IsLeader)
                        other.Record!.HonorPoint += (int)dwHonor;
                    else if (other.IsMentor)
                        other.Record!.HonorPoint += nMentorHonor;
                }
            }
        }

        FreeMember(dwCharID, member);
        return TrainingCampResults.Ok;
    }

    /// <summary>The user of the member loses the camp and the member is freed (DBDelMember, DBMemberGraduate).</summary>
    private void FreeMember(uint dwCharID, TrainingCampMember member)
    {
        if (member.User is User user)
            user.TrainingCampID = 0;
        if (!Members.Remove(dwCharID))
            Diagnostics.AssertFail("CTrainingCamp: member not in the map");
        TrainingCampMember? toFree = member;
        PooledObject.FreePtr(ref toFree);
    }

    /// <summary>
    /// 0x456ca0: the title (1 .. 0x80 bytes) and the comment (1 .. 0x800 bytes) of the camp, saved
    /// with the update of group 4 on connection 7; a failed update restores the old texts. 1, 3
    /// without a camp record, <see cref="TrainingCampResults.TextLength"/> or 2.
    /// </summary>
    public ushort UpdateTextFields(string title, string comment)
    {
        if (Camp == null)
            return 3;
        int nTitle = Ansi.Encoding.GetByteCount(title);
        int nComment = Ansi.Encoding.GetByteCount(comment);
        if (nTitle == 0 || nTitle > MaxTitleBytes || nComment == 0 || nComment > MaxCommentBytes)
            return TrainingCampResults.TextLength;
        string oldTitle = Camp.CommentTitle;
        string oldComment = Camp.Comment;
        Camp.CommentTitle = title;
        Camp.Comment = comment;
        if (Camp.BuildUpdate(out string sql, CampGroupComment) == 0 ||
            (Sql.ExecDirectWithReturnValue(sql, false, out _) & ~1) != 0)
        {
            Camp.CommentTitle = oldTitle;
            Camp.Comment = oldComment;
            return TrainingCampResults.Failed;
        }
        return TrainingCampResults.Ok;
    }

    // -- DB procedures (static members of the original) ---------------------------------------

    /// <summary>The result of _TRAINING_CAMP_CREATE up to 0 (CTrainingCamp::DBCreateCamp); null for an unknown value.</summary>
    public static ushort? CreateCampResult(int nRet) => nRet switch
    {
        -7 => TrainingCampResults.Db,
        -6 => TrainingCampResults.Failed,
        -5 or -3 or -2005 => TrainingCampResults.DbState,
        -2 => TrainingCampResults.Name,
        -1 => TrainingCampResults.NoMember,
        _ => null,
    };

    /// <summary>
    /// CTrainingCamp::DBCreateCamp (0x459090): _TRAINING_CAMP_CREATE, the new camp ID in
    /// <paramref name="dwCampID"/> on success (1). An unknown result is logged.
    /// </summary>
    public static ushort DBCreateCamp(TrainingCampSql sql, out uint dwCampID, uint dwCharID)
    {
        dwCampID = 0;
        if ((sql.Exec(TrainingCampSql.CreateCamp(dwCharID), out int nRet) & ~1) != 0)
            return TrainingCampResults.Db;
        if (nRet > 0)
        {
            dwCampID = (uint)nRet;
            return TrainingCampResults.Ok;
        }
        if (CreateCampResult(nRet) is ushort wResult)
            return wResult;
        Log.Printf(LogFlags.FatalToFile, $"Create TrainingCamp Failed!!! [UNKNOWN REASON:{nRet}]");
        return TrainingCampResults.Failed;
    }

    /// <summary>The result of _TRAINING_CAMP_ADDMEMBER up to 0 (CTrainingCamp::DBAddMember).</summary>
    public static ushort AddMemberResult(int nRet) => nRet switch
    {
        -5 or -2005 => TrainingCampResults.DbState,
        -2 => TrainingCampResults.Name,
        -1 or -1001 => TrainingCampResults.NoMember,
        -11 => TrainingCampResults.MentorFull,
        -12 => TrainingCampResults.TraineeFull,
        -1000 => TrainingCampResults.NoCamp,
        _ => TrainingCampResults.Failed,
    };

    /// <summary>CTrainingCamp::DBAddMember (0x459240): _TRAINING_CAMP_ADDMEMBER; 1 or the error.</summary>
    public static ushort DBAddMember(TrainingCampSql sql, uint dwCampID, uint dwCharID)
    {
        if ((sql.Exec(TrainingCampSql.AddMember(dwCampID, dwCharID), out int nRet) & ~1) != 0)
            return TrainingCampResults.DbState;
        return nRet > 0 ? TrainingCampResults.Ok : AddMemberResult(nRet);
    }

    /// <summary>
    /// CTrainingCamp::DBIsHonorUpdateNeeded (0x459990): true when the procedure returns 0; a failed
    /// query (a negative exec result) is logged and gives false.
    /// </summary>
    public static bool DBIsHonorUpdateNeeded(TrainingCampSql sql)
    {
        int nResult = sql.Exec(TrainingCampSql.HonorUpdateNeeded, out int nRet);
        if (nResult < 0)
        {
            Log.Printf(LogFlags.Warning, $"Failed To Check Last Honor Ranking Update Date! Query Error: {nResult}!");
            return false;
        }
        return nRet == 0;
    }

    /// <summary>
    /// CTrainingCamp::DBUpdateHonorRank (0x459a00): _TRAINING_CAMP_UPDATEHONORRANK; on success the
    /// game servers hear of it (0x3C80 subtype 11), a failure is logged.
    /// </summary>
    public static void DBUpdateHonorRank(TrainingCampManager manager)
    {
        int nResult = manager.Sql.Exec(TrainingCampSql.UpdateHonorRank, out int nRet);
        if (nResult < 0)
        {
            Log.Printf(LogFlags.Warning, $"Failed To Update Training Camp Honor Ranking! Query Error: {nResult}!");
            return;
        }
        if (nRet <= 0)
        {
            Log.Printf(LogFlags.Warning, $"Failed To Update Training Camp Honor Ranking! Result: {nRet}");
            return;
        }
        manager.Broadcast(TrainingCampMessages.Notify(TrainingCampNotifyTypes.HonorRankUpdated), 0);
    }
}
