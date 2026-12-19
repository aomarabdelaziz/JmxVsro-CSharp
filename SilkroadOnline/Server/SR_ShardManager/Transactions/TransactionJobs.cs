using OpenVSRO.ServerCommon.Guilds;
using OpenVSRO.ServerCommon.Parties;
using OpenVSRO.ShardManager.Protocol;
using OpenVSRO.ShardManager.Users;
using OpenVSRO.ShardManager.Worlds;

namespace OpenVSRO.ShardManager.Transactions;

/// <summary>The request opcodes of the transactions.</summary>
public static class TransactionOpcodes
{
    public const ushort FriendAdd = 0x7302;
    public const ushort MentorApply = 0x747E;
    public const ushort PartyMatchJoin = 0x706D;
    public const ushort PartySummon = 0x7D1B;
    public const ushort GuildWarDeclare = 0x7110;
    public const ushort GuildWarHostile = 0x7112;
    public const ushort CallUserMessenger = 0x702E;
    public const ushort CallUserGuild = 0x7030;
    public const ushort CallUserOne = 0x751A;
    /// <summary>The inner opcode of the summon answers to the requester's game server.</summary>
    public const ushort PartySummonAnswers = 0xB519;
}

/// <summary>trs_messenger_job (vftable 0x783644): the friend request 0x7302.</summary>
public sealed class MessengerJob(ShardServices services) : Transaction(services)
{
    /// <summary>0x420a00: the messenger gets the timeout answer.</summary>
    public override void OnTimeout()
    {
        if (Opcode != TransactionOpcodes.FriendAdd)
        {
            Diagnostics.AssertFail("trs_messenger_job::OnTimeout");
            return;
        }
        Services.Messenger.OnFriendAddAnswer(RequesterJID, TargetJID, AnswerTimeout);
    }

    /// <summary>0x420900: {BYTE answer} to the messenger.</summary>
    public override void OnAnswer(Msg msg, uint dwAnswerJID)
    {
        if (Opcode != TransactionOpcodes.FriendAdd)
        {
            Diagnostics.AssertFail("trs_messenger_job::OnAnswer");
            return;
        }
        Services.Messenger.OnFriendAddAnswer(RequesterJID, TargetJID, msg.ReadByte());
    }

    /// <summary>0x420950: the request data to the target's game server.</summary>
    public override bool SendRequest(Msg? msg)
    {
        if (msg != null && msg.UnreadSize != 0)
        {
            Msg output = BuildAuthorizeReq(Opcode, TargetJID, JobID, RequesterJID);
            if (TargetSessionID == 0)
                Diagnostics.AssertFail("trs_messenger_job::SendRequest: no session");
            output.WriteBytes(msg.UnreadSpan);
            Services.Main.SendToSession(TargetSessionID, output);
        }
        msg?.SkipRemaining();
        return true;
    }

    /// <summary>0x420a40.</summary>
    public override bool AddPending(User user)
    {
        if (Opcode != TransactionOpcodes.FriendAdd)
        {
            Diagnostics.AssertFail("trs_messenger_job::AddPending");
            return false;
        }
        return user.AddPendingJob(TargetJID, TransactionOpcodes.FriendAdd);
    }

    /// <summary>0x420a80.</summary>
    public override void RemovePending()
    {
        User? user = FindRequester();
        if (user == null)
            return;
        if (Opcode == TransactionOpcodes.FriendAdd)
            user.RemovePendingJob(TransactionOpcodes.FriendAdd, TargetJID);
        else
            Diagnostics.AssertFail("trs_messenger_job::RemovePending");
    }
}

/// <summary>The application of a character to a training camp (TrainingCampApplyReq, Transaction.h; 0x2C bytes).</summary>
public sealed class TrainingCampApplyReq
{
    public uint RegID { get; set; }
    public uint Dw04 { get; set; }
    public byte By08 { get; set; }
    public byte Level { get; set; }
    public uint Dw0C { get; set; }
    public string Text { get; set; } = string.Empty;

    /// <summary>0x45d530: entry ID, DWORD, two BYTEs (the second is the level), DWORD, text.</summary>
    public void ReadFromMsg(Msg msg)
    {
        RegID = msg.ReadUInt32();
        Dw04 = msg.ReadUInt32();
        By08 = msg.ReadByte();
        Level = msg.ReadByte();
        Dw0C = msg.ReadUInt32();
        Text = msg.ReadString();
    }

    /// <summary>sMentorJobData_Write (0x427ae0): the application into the 0x7C00 request.</summary>
    public void Write(Msg msg)
    {
        msg.WriteUInt32(RegID).WriteUInt32(Dw04).WriteByte(By08).WriteByte(Level).WriteUInt32(Dw0C);
        msg.WriteString(Text);
    }

    /// <summary>trs_mentor_job::vf03 (0x41fe20): cleared.</summary>
    public void Clear()
    {
        RegID = 0;
        Dw04 = 0;
        By08 = 0;
        Level = 0;
        Dw0C = 0;
        Text = string.Empty;
    }
}

/// <summary>trs_mentor_job (vftable 0x783670): the training camp application 0x747E.</summary>
public sealed class MentorJob(ShardServices services) : Transaction(services)
{
    /// <summary>+3C the application.</summary>
    public TrainingCampApplyReq Request { get; } = new();

    protected override void ResetJobData() => Request.Clear();

    /// <summary>0x420b40.</summary>
    public override void OnTimeout()
    {
        if (Opcode != TransactionOpcodes.MentorApply)
        {
            Diagnostics.AssertFail("trs_mentor_job::OnTimeout");
            return;
        }
        Services.TrainingCamps.ProcessMentorJob(this, AnswerTimeout);
    }

    /// <summary>0x420b70: {BYTE answer} while the target is online.</summary>
    public override void OnAnswer(Msg msg, uint dwAnswerJID)
    {
        if (Opcode != TransactionOpcodes.MentorApply)
        {
            Diagnostics.AssertFail("trs_mentor_job::OnAnswer");
            return;
        }
        if (Services.Users.FindUserByJID(TargetJID) == null)
            return;
        Services.TrainingCamps.ProcessMentorJob(this, msg.ReadByte());
    }

    /// <summary>0x420be0: the application to the target's game server.</summary>
    public override bool SendRequest(Msg? msg)
    {
        if (TargetSessionID == 0)
            return true;
        Msg output = BuildAuthorizeReq(Opcode, TargetJID, JobID, RequesterJID);
        if (Opcode == TransactionOpcodes.MentorApply)
            Request.Write(output);
        else if (msg != null)
            AppendUnreadKeep(output, msg);
        msg?.SkipRemaining();
        Services.Main.SendToSession(TargetSessionID, output);
        return true;
    }

    /// <summary>0x420ca0.</summary>
    public override bool AddPending(User user)
    {
        if (Opcode != TransactionOpcodes.MentorApply)
        {
            Diagnostics.AssertFail("trs_mentor_job::AddPending");
            return false;
        }
        return user.AddPendingJob(TargetJID, TransactionOpcodes.MentorApply);
    }

    /// <summary>0x420ce0.</summary>
    public override void RemovePending()
    {
        User? user = FindRequester();
        if (user == null)
            return;
        if (Opcode == TransactionOpcodes.MentorApply)
            user.RemovePendingJob(TransactionOpcodes.MentorApply, TargetJID);
        else
            Diagnostics.AssertFail("trs_mentor_job::RemovePending");
    }
}

/// <summary>The answers of a party member summon (sSummonPartyMemberData, Transaction.h; 0x48 bytes).</summary>
public sealed class SummonPartyMemberData
{
    /// <summary>+08 the requester.</summary>
    public uint RequesterJID { get; set; }
    /// <summary>+0C world ID, layer ID.</summary>
    public uint WorldLayer { get; set; }
    /// <summary>+10 the requests sent.</summary>
    public byte Sent { get; set; }
    /// <summary>+11 the answers received.</summary>
    public byte Answered { get; set; }
    /// <summary>+14 the time of the reset.</summary>
    public DateTime Time { get; private set; } = DateTime.Now;
    /// <summary>+3C the answers by member.</summary>
    public SortedDictionary<uint, PartySetting> Answers { get; } = [];

    /// <summary>sSummonPartyMemberData::Reset (0x41ffa0).</summary>
    public void Reset()
    {
        RequesterJID = 0;
        WorldLayer = 0;
        Sent = 0;
        Answered = 0;
        Time = DateTime.Now;
        Answers.Clear();
    }

    /// <summary>sSummonPartyMemberData::AddMember (0x420070): false (asserted) for a member that answered before.</summary>
    public bool AddMember(PartySetting setting)
    {
        if (!Answers.TryAdd(setting.Dw00, setting))
        {
            Diagnostics.AssertFail("sSummonPartyMemberData::AddMember: answered");
            return false;
        }
        return true;
    }
}

/// <summary>trs_party_job (vftable 0x7836a4): the party match join 0x706D and the party member summon 0x7D1B.</summary>
public sealed class PartyJob(ShardServices services) : Transaction(services)
{
    /// <summary>+3C the party info.</summary>
    public PartyInfo Info { get; } = new();
    /// <summary>+B0 the answer of the match entry's master.</summary>
    public PartyMemberInfo Master { get; } = new();
    /// <summary>+114 the summon answers.</summary>
    public SummonPartyMemberData Summon { get; } = new();

    protected override void ResetJobData() => Info.Reset();

    /// <summary>0x420dc0: the summon data reset and the requester noted.</summary>
    public override void Init(uint dwRequesterJID, ushort wOpcode, uint dwTargetJID, float fTimeout, uint dwData1, uint dwData2)
    {
        base.Init(dwRequesterJID, wOpcode, dwTargetJID, fTimeout, dwData1, dwData2);
        Summon.Reset();
        Summon.RequesterJID = dwRequesterJID;
    }

    /// <summary>0x421500.</summary>
    public override void Reset()
    {
        base.Reset();
        TargetSessionID = 0;
        Info.Reset();
        Master.Clear();
        Summon.Reset();
    }

    /// <summary>0x420e10.</summary>
    public override void OnTimeout()
    {
        if (Opcode == TransactionOpcodes.PartyMatchJoin)
            Services.Parties.OnPartyMatchJoinAnswer(this, AnswerTimeout);
        else if (Opcode != TransactionOpcodes.PartySummon)
            Diagnostics.AssertFail("trs_party_job::OnTimeout");
    }

    /// <summary>
    /// 0x420e50. 0x706D: the master's answer (with his member info when he accepts without
    /// party). 0x7D1B: the answer of a summoned member; when every member answered the
    /// requester's game server gets 0x7C00 {0xB519, requester, 1, count, the answers}.
    /// </summary>
    public override void OnAnswer(Msg msg, uint dwAnswerJID)
    {
        if (Opcode == TransactionOpcodes.PartyMatchJoin)
        {
            User? target = Services.Users.FindUserByJID(TargetJID);
            if (target == null)
                return;
            byte byAnswer = msg.ReadByte();
            if (byAnswer == 1 && target.PartyMember.PartyID == 0)
                Master.Read(msg);
            Services.Parties.OnPartyMatchJoinAnswer(this, byAnswer);
            return;
        }
        if (Opcode != TransactionOpcodes.PartySummon)
        {
            Diagnostics.AssertFail("trs_party_job::OnAnswer");
            return;
        }
        PartySetting setting = new() { W06 = 0xFFFF };
        setting.Read(msg);
        if (Summon.AddMember(setting))
            ++Summon.Answered;
        if (Summon.Sent == 0 || Summon.Sent != Summon.Answered)
            return;
        // A requester who left gets no answer (the original sends through NULL).
        User? requester = FindRequester();
        if (requester == null)
            return;
        Msg output = new Msg(ShardOpcodes.AuthorizeReq).WriteUInt16(TransactionOpcodes.PartySummonAnswers).WriteUInt32(RequesterJID)
            .WriteByte(1).WriteByte((byte)Summon.Answers.Count);
        foreach (PartySetting p in Summon.Answers.Values)
            output.WriteUInt32(p.Dw00).WriteByte(p.B04).WriteByte(p.B05).WriteUInt16(p.W06);
        Services.Main.SendToSession(requester.LoginInfo.GameServerSession, output);
    }

    /// <summary>
    /// 0x421120. 0x706D: the party info to the master's game server. 0x7D1B: 0x7C00 {opcode,
    /// member, job, requester, world and layer, BYTE member count of the layer} to every online
    /// participant.
    /// </summary>
    public override bool SendRequest(Msg? msg)
    {
        if (Opcode == TransactionOpcodes.PartyMatchJoin)
        {
            if (TargetSessionID == 0)
                return true;
            Msg output = BuildAuthorizeReq(Opcode, TargetJID, JobID, RequesterJID);
            Info.Write(output);
            msg?.SkipRemaining();
            Services.Main.SendToSession(TargetSessionID, output);
            return true;
        }
        if (Opcode != TransactionOpcodes.PartySummon)
        {
            Diagnostics.AssertFail("trs_party_job::SendRequest");
            return true;
        }
        foreach (uint dwJID in Participants)
        {
            User? user = Services.Users.FindUserByJID(dwJID);
            if (user == null)
                continue;
            uint dwWorldLayer = Summon.WorldLayer;
            byte byLayer = 0;
            GameWorld? world = Services.GameWorlds.FindWorld((ushort)dwWorldLayer);
            if (world?.LayerAt((ushort)(dwWorldLayer >> 16)) is { } layer)
                byLayer = (byte)layer.Members.Count;
            Msg output = new Msg(ShardOpcodes.AuthorizeReq).WriteUInt16(Opcode).WriteUInt32(dwJID).WriteUInt32(JobID)
                .WriteUInt32(RequesterJID).WriteUInt32(Summon.WorldLayer).WriteByte(byLayer);
            Services.Main.SendToSession(user.LoginInfo.GameServerSession, output);
            ++Summon.Sent;
        }
        return true;
    }

    /// <summary>0x421370.</summary>
    public override bool AddPending(User user)
    {
        if (Opcode == TransactionOpcodes.PartyMatchJoin)
            return user.AddPendingJob(TargetJID, TransactionOpcodes.PartyMatchJoin);
        if (Opcode != TransactionOpcodes.PartySummon)
        {
            Diagnostics.AssertFail("trs_party_job::AddPending");
            return false;
        }
        foreach (uint dwJID in Participants)
            user.AddPendingJob(dwJID, Opcode);
        return true;
    }

    /// <summary>0x421420: 0x7D1B removes the pending entry of every member that answered.</summary>
    public override void RemovePending()
    {
        User? user = FindRequester();
        if (user == null)
            return;
        if (Opcode == TransactionOpcodes.PartyMatchJoin)
        {
            user.RemovePendingJob(TransactionOpcodes.PartyMatchJoin, TargetJID);
            return;
        }
        if (Opcode != TransactionOpcodes.PartySummon)
        {
            Diagnostics.AssertFail("trs_party_job::RemovePending");
            return;
        }
        foreach (PartySetting p in Summon.Answers.Values)
            user.RemovePendingJob(Opcode, p.Dw00);
    }
}

/// <summary>trs_guild_job: the guild war requests 0x7110 (declaration) and 0x7112 (hostile request).</summary>
public sealed class GuildJob(ShardServices services) : Transaction(services)
{
    /// <summary>+3C the guild war data.</summary>
    public GuildJobData Data;

    protected override void ResetJobData() => Data = default;

    /// <summary>0x4217f0: the guild manager drops the hostile request.</summary>
    public override void OnTimeout()
    {
        if (Opcode != TransactionOpcodes.GuildWarHostile)
        {
            Diagnostics.AssertFail("trs_guild_job::OnTimeout");
            return;
        }
        Services.Guilds.OnUnjoinHostileGuild(Data1, Data2);
    }

    /// <summary>0x421650: asserts.</summary>
    public override void OnAnswer(Msg msg, uint dwAnswerJID) => Diagnostics.AssertFail("trs_guild_job::OnAnswer");

    /// <summary>0x421660: 0x7110 sends the guild name and the war data instead of the request data.</summary>
    public override bool SendRequest(Msg? msg)
    {
        if (TargetSessionID == 0)
            return true;
        Msg output = BuildAuthorizeReq(Opcode, TargetJID, JobID, RequesterJID);
        if (Opcode == TransactionOpcodes.GuildWarDeclare)
        {
            Guilds.Guild? guild = Services.Guilds.FindGuildT(Data1);
            if (guild == null)
            {
                Diagnostics.AssertFail("trs_guild_job::SendRequest: no guild");
                return false;
            }
            string name = string.Empty;
            guild.GetName(ref name);
            output.WriteString(name);
            Data.Write(output);
        }
        else if (msg != null)
        {
            AppendUnreadKeep(output, msg);
        }
        msg?.SkipRemaining();
        Services.Main.SendToSession(TargetSessionID, output);
        return true;
    }

    /// <summary>0x421830.</summary>
    public override bool AddPending(User user)
    {
        if (Opcode != TransactionOpcodes.GuildWarHostile)
        {
            Diagnostics.AssertFail("trs_guild_job::AddPending");
            return false;
        }
        return user.AddPendingJob(TargetJID, TransactionOpcodes.GuildWarHostile);
    }

    /// <summary>0x421870.</summary>
    public override void RemovePending()
    {
        User? user = FindRequester();
        if (user == null)
            return;
        if (Opcode == TransactionOpcodes.GuildWarHostile)
            user.RemovePendingJob(TransactionOpcodes.GuildWarHostile, TargetJID);
        else
            Diagnostics.AssertFail("trs_guild_job::RemovePending");
    }
}

/// <summary>
/// trs_calluser_job: the call user requests 0x702E, 0x7030 and 0x751A (<see cref="CallUserManager"/>);
/// the position of the caller goes to the users that accept.
/// </summary>
public sealed class CallUserJob(ShardServices services) : Transaction(services)
{
    /// <summary>+3C the caller's world.</summary>
    public ushort WorldID { get; set; } = 1;
    /// <summary>+3E the caller's layer.</summary>
    public ushort LayerID { get; set; } = 1;
    /// <summary>+40 the caller's region.</summary>
    public ushort RegionID { get; set; }
    /// <summary>+44 the caller's position (one 12-byte block).</summary>
    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }
    /// <summary>+50.</summary>
    public uint Dw50 { get; set; }

    /// <summary>The world and layer as one DWORD.</summary>
    public uint WorldLayer => WorldID | ((uint)LayerID << 16);

    /// <summary>One of the call user opcodes.</summary>
    public static bool IsCallUserOpcode(ushort wOpcode) =>
        wOpcode is TransactionOpcodes.CallUserMessenger or TransactionOpcodes.CallUserGuild or TransactionOpcodes.CallUserOne;

    /// <summary>0x41a530: the caller's position of the request {DWORD world | layer, WORD region, 12 bytes, DWORD}.</summary>
    public void ReadCallerPosition(Msg msg)
    {
        uint dwWorldLayer = msg.ReadUInt32();
        WorldID = (ushort)dwWorldLayer;
        LayerID = (ushort)(dwWorldLayer >> 16);
        RegionID = msg.ReadUInt16();
        X = msg.ReadSingle();
        Y = msg.ReadSingle();
        Z = msg.ReadSingle();
        Dw50 = msg.ReadUInt32();
    }

    /// <summary>0x421ad0: only the opcode check.</summary>
    public override void OnTimeout()
    {
        if (!IsCallUserOpcode(Opcode))
            Diagnostics.AssertFail("trs_calluser_job::OnTimeout");
    }

    /// <summary>0x421930: the answer byte to <see cref="CallUserManager.OnCallUserResult"/>.</summary>
    public override void OnAnswer(Msg msg, uint dwAnswerJID)
    {
        if (!IsCallUserOpcode(Opcode))
        {
            Diagnostics.AssertFail("trs_calluser_job::OnAnswer");
            return;
        }
        Services.CallUsers.OnCallUserResult(dwAnswerJID, this, msg.ReadByte());
    }

    /// <summary>0x421990: every participant gets the request data; the request is read once at the end.</summary>
    public override bool SendRequest(Msg? msg)
    {
        foreach (uint dwJID in Participants)
        {
            Msg output = BuildAuthorizeReq(Opcode, dwJID, JobID, RequesterJID);
            if (msg != null)
                AppendUnreadKeep(output, msg);
            if (Services.Users.FindUserByJID(dwJID) is { } user)
                Services.Main.SendToSession(user.LoginInfo.GameServerSession, output);
        }
        msg?.SkipRemaining();
        return true;
    }

    /// <summary>0x421af0.</summary>
    public override bool AddPending(User user)
    {
        if (!IsCallUserOpcode(Opcode))
        {
            Diagnostics.AssertFail("trs_calluser_job::AddPending");
            return false;
        }
        return user.AddPendingJob(TargetJID, Opcode);
    }

    /// <summary>0x421b40.</summary>
    public override void RemovePending()
    {
        User? user = FindRequester();
        if (user == null)
            return;
        if (IsCallUserOpcode(Opcode))
            user.RemovePendingJob(Opcode, TargetJID);
        else
            Diagnostics.AssertFail("trs_calluser_job::RemovePending");
    }
}
