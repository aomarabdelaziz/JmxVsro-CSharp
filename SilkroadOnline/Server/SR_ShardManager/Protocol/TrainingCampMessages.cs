using OpenVSRO.ServerCommon.Records;
using OpenVSRO.ServerCommon.TrainingCamp;

namespace OpenVSRO.ShardManager.Protocol;

/// <summary>The opcodes of the training camps (TrainingCamp.h).</summary>
public static class TrainingCampOpcodes
{
    /// <summary>MSG_TRAINING_CAMP_NOTIFY: shard -&gt; game servers {BYTE subtype, ...}.</summary>
    public const ushort Notify = 0x3C80;
    /// <summary>MSG_TRAINING_CAMP_ACK: the answer of a 0x7C80 request {DWORD request ID, BYTE result, ...}.</summary>
    public const ushort Ack = 0xBC80;
    /// <summary>MSG_TRAINING_CAMP_APPLY_REQ: the 0x7C00 transaction of a mentor application.</summary>
    public const ushort ApplyReq = 0x747E;
}

/// <summary>The subtypes of a 0x7C80 request (TrainingCamp_HandleReq7C80).</summary>
public static class TrainingCampRequestTypes
{
    public const byte Create = 0;
    public const byte Disband = 1;
    public const byte AddMember = 2;
    public const byte KickMember = 3;
    public const byte GraduateMember = 4;
    public const byte UpdateText = 7;
    public const byte RegisterRecruit = 16;
    public const byte UpdateRecruit = 17;
    public const byte UnregisterRecruit = 18;
    public const byte RecruitListPage = 19;
}

/// <summary>The subtypes of a 0x7C81 notification of a game server (TrainingCamp_HandleReq7C81).</summary>
public static class TrainingCampNotifyRequestTypes
{
    public const byte MemberStatus = 5;
    public const byte CampText = 6;
    public const byte MemberStats = 13;
}

/// <summary>The subtypes of a 0x3C80 notification.</summary>
public static class TrainingCampNotifyTypes
{
    /// <summary>A camp was created {camp}.</summary>
    public const byte Created = 0;
    /// <summary>A camp was disbanded {camp}.</summary>
    public const byte Disbanded = 1;
    /// <summary>A member joined {camp, member record}.</summary>
    public const byte MemberAdded = 2;
    /// <summary>A member was kicked or left {camp, char, reason}.</summary>
    public const byte MemberKicked = 3;
    /// <summary>A member graduated {camp, char, reason}.</summary>
    public const byte MemberGraduated = 4;
    /// <summary>The status of a member {camp, char, type, value}.</summary>
    public const byte MemberStatus = 5;
    /// <summary>A camp text relayed {camp, type, string, string}.</summary>
    public const byte CampText = 6;
    /// <summary>The title and comment of a camp {camp, title, comment}.</summary>
    public const byte TextUpdated = 7;
    /// <summary>Everything was reloaded {}.</summary>
    public const byte Reloaded = 8;
    /// <summary>The honor ranking was updated {}.</summary>
    public const byte HonorRankUpdated = 11;
    /// <summary>The stats of a member {camp, char, DWORD, four WORDs}.</summary>
    public const byte MemberStats = 13;
    /// <summary>The result of a mentor application {JID, 1, answer} or {JID, 2, WORD error}.</summary>
    public const byte MentorAnswer = 20;
    /// <summary>A member joined by a mentor application {camp, member record}.</summary>
    public const byte MemberAddedByApply = 21;
}

/// <summary>The result codes of the training camps (TRAINING_CAMP_ERR_*).</summary>
public static class TrainingCampResults
{
    public const ushort Ok = 1;
    public const ushort Failed = 2;
    public const ushort NoCamp = 0x680B;
    public const ushort NoLeader = 0x680C;
    public const ushort NoUser = 0x680D;
    public const ushort Name = 0x680F;
    public const ushort MentorFull = 0x6810;
    public const ushort InCamp = 0x6812;
    public const ushort Db = 0x6813;
    public const ushort DbState = 0x6814;
    public const ushort NoMember = 0x6815;
    public const ushort NotLeader = 0x6816;
    public const ushort TextLength = 0x6817;
    public const ushort IsLeader = 0x6819;
    public const ushort Registered = 0x6825;
    public const ushort NoReg = 0x6826;
    public const ushort RegPending = 0x6827;
    public const ushort TraineeFull = 0x6828;
    public const ushort LeaderRecruiting = 0x6829;
    public const ushort RegClass = 0x682A;
}

/// <summary>The message builders of the training camps (the anonymous helpers of TrainingCamp.cpp).</summary>
public static class TrainingCampMessages
{
    /// <summary>TrainingCamp_NewAckMsg (0x456fe0): 0xBC80 {DWORD request ID}.</summary>
    public static Msg Ack(uint dwRequestID) => new Msg(TrainingCampOpcodes.Ack).WriteUInt32(dwRequestID);

    /// <summary>0xBC80 {request, 2, WORD code}.</summary>
    public static Msg AckError(uint dwRequestID, ushort wCode) => Ack(dwRequestID).WriteByte(2).WriteUInt16(wCode);

    /// <summary>0x3C80 {BYTE subtype}.</summary>
    public static Msg Notify(byte bySubType) => new Msg(TrainingCampOpcodes.Notify).WriteByte(bySubType);

    /// <summary>TrainingCamp_Notify3C80_CampCreated (0x459620, 0) / _CampDisbanded (0x459810, 1): {camp}.</summary>
    public static Msg Camp(byte bySubType, uint dwCampID) => Notify(bySubType).WriteUInt32(dwCampID);

    /// <summary>TrainingCamp_Notify3C80_MemberAdded (0x459680, 2) / _MemberAdded_Job (0x459910, 21): {camp, member record}.</summary>
    public static Msg MemberAdded(byte bySubType, uint dwCampID, InstanceTrainingCampMember record)
    {
        Msg msg = Notify(bySubType).WriteUInt32(dwCampID);
        TrainingCampRecords.WriteMember(msg, record);
        return msg;
    }

    /// <summary>TrainingCamp_Notify3C80_MemberKicked (0x4596f0, 3) / _MemberGraduated (0x459780, 4): {camp, char, reason}.</summary>
    public static Msg MemberLeft(byte bySubType, uint dwCampID, uint dwCharID, byte byReason) =>
        Notify(bySubType).WriteUInt32(dwCampID).WriteUInt32(dwCharID).WriteByte(byReason);

    /// <summary>TrainingCamp_Notify3C80_TextUpdated (0x459870, 7): {camp, title, comment}.</summary>
    public static Msg TextUpdated(uint dwCampID, string title, string comment) =>
        Notify(TrainingCampNotifyTypes.TextUpdated).WriteUInt32(dwCampID).WriteString(title).WriteString(comment);

    /// <summary>CTrainingCamp::RefreshMemberStatus: 0x3C80 {5, camp, char, BYTE type, DWORD value}.</summary>
    public static Msg MemberStatus(uint dwCampID, uint dwCharID, byte byType, uint dwValue) =>
        Notify(TrainingCampNotifyTypes.MemberStatus).WriteUInt32(dwCampID).WriteUInt32(dwCharID).WriteByte(byType).WriteUInt32(dwValue);

    /// <summary>CTrainingCamp::UpdateMemberStats: 0x3C80 {13, camp, char, DWORD value, four WORDs}.</summary>
    public static Msg MemberStats(uint dwCampID, uint dwCharID, uint dwValue, ushort w1, ushort w2, ushort w3, ushort w4) =>
        Notify(TrainingCampNotifyTypes.MemberStats).WriteUInt32(dwCampID).WriteUInt32(dwCharID).WriteUInt32(dwValue)
            .WriteUInt16(w1).WriteUInt16(w2).WriteUInt16(w3).WriteUInt16(w4);

    /// <summary>CTrainingCampManager::RelayCampText: 0x3C80 {6, camp, BYTE type, string, string}.</summary>
    public static Msg CampText(uint dwCampID, byte byType, string first, string second) =>
        Notify(TrainingCampNotifyTypes.CampText).WriteUInt32(dwCampID).WriteByte(byType).WriteString(first).WriteString(second);

    /// <summary>TrainingCamp_NewNotifyMsg3C80 (0x457020): {20, JID, 1, BYTE answer}.</summary>
    public static Msg MentorAnswer(uint dwJID, byte byAnswer) =>
        Notify(TrainingCampNotifyTypes.MentorAnswer).WriteUInt32(dwJID).WriteByte(1).WriteByte(byAnswer);

    /// <summary>{20, JID, 2, WORD error}.</summary>
    public static Msg MentorError(uint dwJID, ushort wCode) =>
        Notify(TrainingCampNotifyTypes.MentorAnswer).WriteUInt32(dwJID).WriteByte(2).WriteUInt16(wCode);
}
