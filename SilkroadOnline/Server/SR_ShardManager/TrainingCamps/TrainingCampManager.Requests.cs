using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.TrainingCamp;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;

namespace OpenVSRO.ShardManager.TrainingCamps;

// The requests of the game servers: 0x7C80 (answered with 0xBC80) and 0x7C81 (TrainingCamp.cpp).
public sealed partial class TrainingCampManager
{
    /// <summary>0xBC80 {request, 2, WORD code} to the session.</summary>
    private void SendAckError(uint dwSessionID, uint dwRequestID, ushort wCode) =>
        Send(dwSessionID, TrainingCampMessages.AckError(dwRequestID, wCode));

    /// <summary>{2, WORD code} into the prepared answer, which goes to the session.</summary>
    private void SendAckErrorTo(uint dwSessionID, Msg ack, ushort wCode)
    {
        ack.WriteByte(2).WriteUInt16(wCode);
        Send(dwSessionID, ack);
    }

    /// <summary>TrainingCamp_HandleReq7C80 (0x457610): {BYTE subtype, ...}; another subtype asserts.</summary>
    public void OnRequest7C80(Msg msg)
    {
        switch (msg.ReadByte())
        {
            case TrainingCampRequestTypes.Create:
                OnCreateCamp(msg);
                break;
            case TrainingCampRequestTypes.Disband:
                OnDisbandCamp(msg);
                break;
            case TrainingCampRequestTypes.AddMember:
                OnAddMember(msg);
                break;
            case TrainingCampRequestTypes.KickMember:
                OnKickMember(msg);
                break;
            case TrainingCampRequestTypes.GraduateMember:
                OnGraduateMember(msg);
                break;
            case TrainingCampRequestTypes.UpdateText:
                OnUpdateTextFields(msg);
                break;
            case TrainingCampRequestTypes.RegisterRecruit:
                OnRegisterRecruit(msg);
                break;
            case TrainingCampRequestTypes.UpdateRecruit:
                OnUpdateRecruit(msg);
                break;
            case TrainingCampRequestTypes.UnregisterRecruit:
                OnUnregisterRecruit(msg);
                break;
            case TrainingCampRequestTypes.RecruitListPage:
                OnRecruitListPage(msg);
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnRequest7C80: subtype");
                break;
        }
    }

    /// <summary>
    /// Subtype 0 (0x458e90) {request, JID, CharID}: the user's character creates a camp
    /// (_TRAINING_CAMP_CREATE, the record, the camp); 0x3C80 subtype 0, then {1, camp ID} and the
    /// leader online.
    /// </summary>
    private void OnCreateCamp(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null || dwCharID == 0 || user.CharID != dwCharID)
        {
            wResult = TrainingCampResults.NoLeader;
        }
        else
        {
            wResult = TrainingCamp.DBCreateCamp(Sql, out uint dwCampID, dwCharID);
            if (wResult == TrainingCampResults.Ok)
            {
                InstanceTrainingCamp? record = dwCampID != 0 ? TrainingCampCommon.DBLoadCamp(Db, dwCampID) : null;
                if (record == null || AddCamp(record) is not TrainingCamp camp)
                {
                    Diagnostics.AssertFail("CTrainingCampManager::OnCreateCamp: the new camp");
                    wResult = TrainingCampResults.Failed;
                }
                else
                {
                    if (camp.FindMember(dwCharID) == null)
                        Diagnostics.AssertFail("CTrainingCampManager::OnCreateCamp: no leader member");
                    user.TrainingCampID = dwCampID;
                    Broadcast(TrainingCampMessages.Camp(TrainingCampNotifyTypes.Created, dwCampID), 0);
                    Send(dwSessionID, TrainingCampMessages.Ack(dwRequestID).WriteByte(1).WriteUInt32(dwCampID));
                    camp.RefreshMemberStatus(dwCharID, 1, 0, user);
                    return;
                }
            }
        }
        msg.SkipRemaining();
        SendAckError(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 1 (0x457960) {request, camp, CharID}: the leader disbands the camp
    /// (<see cref="DeleteCamp"/>); 0x3C80 subtype 1, then {1}.
    /// </summary>
    private void OnDisbandCamp(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        ushort wResult;
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp == null)
        {
            wResult = TrainingCampResults.NoCamp;
        }
        else
        {
            TrainingCampMember? member = camp.FindMember(dwCharID);
            if (member == null)
            {
                wResult = TrainingCampResults.NoMember;
            }
            else if (!member.IsLeader)
            {
                wResult = TrainingCampResults.NotLeader;
            }
            else
            {
                wResult = DeleteCamp(dwCampID, dwCharID);
                if (wResult == TrainingCampResults.Ok)
                {
                    Broadcast(TrainingCampMessages.Camp(TrainingCampNotifyTypes.Disbanded, dwCampID), 0);
                    Send(dwSessionID, TrainingCampMessages.Ack(dwRequestID).WriteByte(1));
                    return;
                }
            }
        }
        SendAckError(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 2 (0x458b00) {request, camp, JID}: the user joins the camp (_TRAINING_CAMP_ADDMEMBER,
    /// the record); 0x3C80 subtype 2, {1}, the member online; while the leader recruits, its entry
    /// goes when the camp is full and the list pages are built again.
    /// </summary>
    private void OnAddMember(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwCampID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        TrainingCamp? camp = null;
        InstanceTrainingCampMember? record = null;
        uint dwCharID = 0;
        if (user == null)
        {
            wResult = TrainingCampResults.NoMember;
        }
        else if ((camp = FindTrainingCamp(dwCampID)) == null)
        {
            wResult = TrainingCampResults.NoCamp;
        }
        else if ((dwCharID = user.CharID) == 0)
        {
            Diagnostics.AssertFail("CTrainingCampManager::OnAddMember: no character");
            wResult = TrainingCampResults.Failed;
        }
        else if ((wResult = TrainingCamp.DBAddMember(Sql, dwCampID, dwCharID)) == TrainingCampResults.Ok)
        {
            record = LoadNewMember(camp, dwCampID, dwCharID, user, 1);
            if (record == null)
                wResult = TrainingCampResults.Failed;
        }
        if (record == null)
        {
            msg.SkipRemaining();
            SendAckError(dwSessionID, dwRequestID, wResult);
            return;
        }

        Broadcast(TrainingCampMessages.MemberAdded(TrainingCampNotifyTypes.MemberAdded, dwCampID, record), 0);
        Send(dwSessionID, TrainingCampMessages.Ack(dwRequestID).WriteByte(1));
        camp!.RefreshMemberStatus(dwCharID, 1, 0, user);

        if (!IsLeaderRecruiting(dwCampID))
            return;
        TrainingCampMember? leader = camp.FindMember((uint)camp.Leader!.CharID);
        User? leaderUser = _services.Users.FindUserByCharName(leader?.Name ?? string.Empty);
        if (leaderUser != null && Board.Find(leaderUser.CampRegID) is { } reg)
            UnregisterIfFull(camp, reg, leaderUser, leaderUser.CampRegID);
        Board.RebuildListMsgs();
    }

    /// <summary>Subtype 3 (0x457ae0) {request, camp, CharID, reason}: <see cref="KickMember"/>; {1} or the error.</summary>
    private void OnKickMember(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);
        ushort wResult = KickMember(byReason, dwCampID, dwCharID);
        if (wResult == TrainingCampResults.Ok)
        {
            ack.WriteByte(1);
            if (IsLeaderRecruiting(dwCampID))
                Board.RebuildListMsgs();
        }
        else
        {
            ack.WriteByte(2).WriteUInt16(wResult);
        }
        Send(dwSessionID, ack);
    }

    /// <summary>Subtype 4 (0x457c30) {request, camp, CharID, reason, int honor}: <see cref="GraduateMember"/>; {1} or the error.</summary>
    private void OnGraduateMember(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwCampID = msg.ReadUInt32();
        uint dwCharID = msg.ReadUInt32();
        byte byReason = msg.ReadByte();
        int nHonor = msg.ReadInt32();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);
        ushort wResult = GraduateMember(dwCampID, dwCharID, byReason, nHonor);
        if (wResult == TrainingCampResults.Ok)
        {
            ack.WriteByte(1);
            if (IsLeaderRecruiting(dwCampID))
                Board.RebuildListMsgs();
        }
        else
        {
            ack.WriteByte(2).WriteUInt16(wResult);
        }
        Send(dwSessionID, ack);
    }

    /// <summary>
    /// Subtype 7 (0x457da0) {request, camp, title, comment}: <see cref="TrainingCamp.UpdateTextFields"/>;
    /// 0x3C80 subtype 7, then {1}.
    /// </summary>
    private void OnUpdateTextFields(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwCampID = msg.ReadUInt32();
        string title = msg.ReadString();
        string comment = msg.ReadString();
        ushort wResult;
        TrainingCamp? camp = FindTrainingCamp(dwCampID);
        if (camp == null)
        {
            wResult = TrainingCampResults.NoCamp;
        }
        else
        {
            wResult = camp.UpdateTextFields(title, comment);
            if (wResult == TrainingCampResults.Ok)
            {
                Broadcast(TrainingCampMessages.TextUpdated(dwCampID, title, comment), 0);
                Send(dwSessionID, TrainingCampMessages.Ack(dwRequestID).WriteByte(1));
                return;
            }
        }
        SendAckError(dwSessionID, dwRequestID, wResult);
    }

    /// <summary>
    /// Subtype 16 (0x457f90) {request, JID, entry}: the camp leader registers on the recruit board
    /// (the entry's camp ID must be the user's; the camp must have room for what it asks for);
    /// {1, entry ID} and the list pages again.
    /// </summary>
    private void OnRegisterRecruit(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        TrainingCampRegInfo data = new();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);

        ushort wResult;
        TrainingCamp? camp;
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
        {
            wResult = TrainingCampResults.NoUser;
        }
        else if (user.TrainingCampID == 0)
        {
            wResult = TrainingCampResults.NoCamp;
        }
        else if (user.CampRegID != 0)
        {
            wResult = TrainingCampResults.Registered;
        }
        else if ((camp = FindTrainingCamp(user.TrainingCampID)) == null)
        {
            wResult = TrainingCampResults.NoCamp;
        }
        else
        {
            data.ReadFromMsg(msg);
            if (data.Dw04 != user.TrainingCampID || !camp.IsMemberLeader(user.CharID))
            {
                wResult = TrainingCampResults.NotLeader;
            }
            else if ((data.Flags & 1) != 0 && camp.IsTraineeFull())
            {
                wResult = TrainingCampResults.TraineeFull;
            }
            else if ((data.Flags & 2) != 0 && camp.IsMentorFull())
            {
                wResult = TrainingCampResults.MentorFull;
            }
            else if (Board.Register(camp, dwJID, data, out uint dwRegID))
            {
                user.CampRegID = dwRegID;
                ack.WriteByte(1).WriteUInt32(dwRegID);
                Send(dwSessionID, ack);
                Board.RebuildListMsgs();
                return;
            }
            else
            {
                wResult = TrainingCampResults.Failed;
            }
        }
        msg.SkipRemaining();
        SendAckErrorTo(dwSessionID, ack, wResult);
    }

    /// <summary>Subtype 17 (0x458270) {request, JID, entry}: the user's entry is updated; {1, entry ID} and the list pages again.</summary>
    private void OnUpdateRecruit(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        TrainingCampRegInfo data = new();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);

        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
        {
            wResult = TrainingCampResults.NoUser;
        }
        else if (user.CampRegID == 0)
        {
            wResult = TrainingCampResults.NoReg;
        }
        else
        {
            data.ReadFromMsg(msg);
            if (Board.Update(data, dwJID, user.CampRegID))
            {
                ack.WriteByte(1).WriteUInt32(user.CampRegID);
                Send(dwSessionID, ack);
                Board.RebuildListMsgs();
                return;
            }
            wResult = TrainingCampResults.Failed;
        }
        msg.SkipRemaining();
        SendAckErrorTo(dwSessionID, ack, wResult);
    }

    /// <summary>Subtype 18 (0x458480) {request, JID, entry ID}: the user's entry goes; {1, entry ID} and the list pages again.</summary>
    private void OnUnregisterRecruit(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        uint dwRegID = msg.ReadUInt32();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);

        ushort wResult;
        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
        {
            wResult = TrainingCampResults.NoUser;
        }
        else if (Board.Unregister(dwJID, dwRegID))
        {
            user.CampRegID = 0;
            ack.WriteByte(1).WriteUInt32(dwRegID);
            Send(dwSessionID, ack);
            Board.RebuildListMsgs();
            return;
        }
        else
        {
            wResult = TrainingCampResults.Failed;
        }
        msg.SkipRemaining();
        SendAckErrorTo(dwSessionID, ack, wResult);
    }

    /// <summary>
    /// Subtype 19 (0x458630) {request, JID, BYTE page}: a page of the recruit board {1, BYTE pages,
    /// BYTE page, BYTE count, entries}; the entry of the user, or the one of its camp's leader,
    /// goes in front of the page (counted). An unknown page gives page 0; no pages {1, 0, 0, 0}.
    /// </summary>
    private void OnRecruitListPage(Msg msg)
    {
        uint dwSessionID = msg.SessionId;
        uint dwRequestID = msg.ReadUInt32();
        uint dwJID = msg.ReadUInt32();
        byte byPage = msg.ReadByte();
        Msg ack = TrainingCampMessages.Ack(dwRequestID);

        User? user = _services.Users.FindUserByJID(dwJID);
        if (user == null)
        {
            msg.SkipRemaining();
            SendAckErrorTo(dwSessionID, ack, TrainingCampResults.NoUser);
            return;
        }

        TrainingCampRegData? own = null;
        uint dwRegID = user.CampRegID;
        if (dwRegID == 0 && user.TrainingCampID != 0)
        {
            TrainingCamp? camp = FindTrainingCamp(user.TrainingCampID);
            if (camp?.Leader != null && _services.Users.FindUserByCharName(camp.Leader.CharName) is { } leader)
                dwRegID = leader.CampRegID;
        }
        if (dwRegID != 0)
        {
            own = Board.Find(dwRegID);
            if (own == null)
            {
                msg.SkipRemaining();
                SendAckErrorTo(dwSessionID, ack, TrainingCampResults.NoCamp);
                return;
            }
        }

        int nPages = Board.Pages.Count;
        if (nPages == 0)
        {
            ack.WriteByte(1).WriteByte(0).WriteByte(0).WriteByte(0);
        }
        else
        {
            if (nPages >= 0xFF)
                Diagnostics.AssertFail("CTrainingCampManager::OnRecruitListPage: pages");
            if (nPages <= byPage)
                byPage = 0;
            TrainingCampRecruitPage page = Board.Pages[byPage];
            byte byCount = page.Count;
            if (own != null)
            {
                ++byCount;
                ack.WriteByte(1).WriteByte((byte)nPages).WriteByte(byPage).WriteByte(byCount);
                own.WriteEntryToMsg(ack, _services.Users);
            }
            else
            {
                ack.WriteByte(1).WriteByte((byte)nPages).WriteByte(byPage).WriteByte(byCount);
            }
            ack.WriteBytes(page.Payload);
        }
        Send(dwSessionID, ack);
    }

    // -------------------------------------------------------------------------------------------
    // 0x7C81

    /// <summary>TrainingCamp_HandleReq7C81 (0x457720): {BYTE subtype, DWORD camp, ...}: 5, 6 and 13; another subtype asserts.</summary>
    public void OnRequest7C81(Msg msg)
    {
        switch (msg.ReadByte())
        {
            case TrainingCampNotifyRequestTypes.MemberStatus:
                OnRefreshMemberStatus(msg);
                break;
            case TrainingCampNotifyRequestTypes.CampText:
                OnRelayCampText(msg);
                break;
            case TrainingCampNotifyRequestTypes.MemberStats:
                OnUpdateMemberStats(msg);
                break;
            default:
                Diagnostics.AssertFail("CTrainingCampManager::OnRequest7C81: subtype");
                break;
        }
    }

    /// <summary>Subtype 5 (0x457880) {camp, CharID, BYTE type, DWORD value}: <see cref="TrainingCamp.RefreshMemberStatus"/> (no user).</summary>
    private void OnRefreshMemberStatus(Msg msg)
    {
        TrainingCamp? camp = FindTrainingCamp(msg.ReadUInt32());
        if (camp == null)
            return;
        uint dwCharID = msg.ReadUInt32();
        byte byType = msg.ReadByte();
        uint dwValue = msg.ReadUInt32();
        camp.RefreshMemberStatus(dwCharID, byType, dwValue, null);
    }

    /// <summary>Subtype 6 (0x457930) {camp, ...}: <see cref="RelayCampText"/>.</summary>
    private void OnRelayCampText(Msg msg)
    {
        TrainingCamp? camp = FindTrainingCamp(msg.ReadUInt32());
        if (camp != null)
            RelayCampText(msg, camp);
    }

    /// <summary>Subtype 13 (0x457760) {camp, CharID, DWORD, four WORDs}: <see cref="TrainingCamp.UpdateMemberStats"/> except the sender.</summary>
    private void OnUpdateMemberStats(Msg msg)
    {
        TrainingCamp? camp = FindTrainingCamp(msg.ReadUInt32());
        if (camp == null)
            return;
        uint dwCharID = msg.ReadUInt32();
        uint dwValue = msg.ReadUInt32();
        ushort w1 = msg.ReadUInt16();
        ushort w2 = msg.ReadUInt16();
        ushort w3 = msg.ReadUInt16();
        ushort w4 = msg.ReadUInt16();
        camp.UpdateMemberStats(msg.SessionId, dwCharID, dwValue, w1, w2, w3, w4);
    }

    /// <summary>
    /// CTrainingCampManager::RelayCampText_Notify3C80 (0x456180): {BYTE type, string, string} to
    /// the game servers as 0x3C80 subtype 6 with the camp ID; a camp without record asserts.
    /// </summary>
    public void RelayCampText(Msg msg, TrainingCamp camp)
    {
        if (camp.Camp == null)
        {
            Diagnostics.AssertFail("CTrainingCampManager::RelayCampText: no camp");
            return;
        }
        byte byType = msg.ReadByte();
        string first = msg.ReadString();
        string second = msg.ReadString();
        Broadcast(TrainingCampMessages.CampText((uint)camp.Camp.ID, byType, first, second), 0);
    }
}
