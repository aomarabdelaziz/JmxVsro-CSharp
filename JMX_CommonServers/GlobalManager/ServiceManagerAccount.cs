using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Users;
using OpenVSRO.GlobalManager.Jobs;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager;

// An SMC account as sent with 0x7401 / 0x7403 (SM_USER_RECORD, 0x206 bytes). The password and
// the fields A and B are not terminated in the message.
public sealed class SMUserRecord
{
    public const int Size = 0x206;

    public readonly byte[] Raw = new byte[Size];

    public uint Id => BinaryPrimitives.ReadUInt32LittleEndian(Raw);
    public string UserId => Field(0x04, 128);
    public string Password => Field(0x84, 32);
    public string Name => Field(0xA4, 16);
    public string A => Field(0xB4, 32);
    public string B => Field(0xD4, 32);
    public string C => Field(0xF4, 128);
    public string D => Field(0x174, 128);
    public byte By1F4 => Raw[0x1F4];
    public byte By1F5 => Raw[0x1F5];
    public string Sz1F6 => Field(0x1F6, 16);

    private string Field(int nOffset, int nLen) => Ansi.GetFixedString(Raw.AsSpan(nOffset, nLen));

    public static SMUserRecord Read(Msg msg)
    {
        SMUserRecord record = new();
        msg.ReadBytes(record.Raw);
        return record;
    }
}

// CServiceManagerProcess: SMC login, the architecture, the content users, the security
// descriptions, the SMC accounts, articles, punishments and the other queries (0x7001..0x7004,
// 0x7200..0x7209, 0x7300..0x7307, 0x7400..0x7412, 0x4023, 0x6313).
public sealed partial class ServiceManagerProcess
{
    // 0x7001: login {string ID, string password, string key, DWORD version}. Answer (massive)
    // 0xB001 {1, security, division, certification data} or {2, error}: 1 wrong version,
    // 2 refused, 3 query failed, 4 not allowed; {2} alone without version.
    private void OnMsg_7001(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        string password = msg.ReadString();
        string key = msg.ReadString();
        MassiveMsg reply = SMJobUtil.NewReply(0xB001);
        if (msg.UnreadSize == 0)
        {
            reply.WriteByte(2);
            reply.SendTo(msg.SessionId, false);
            return;
        }
        uint dwVersion = msg.ReadUInt32();
        byte byError;
        if (dwVersion != 24)
        {
            byError = 1;
        }
        else
        {
            // Without a row the nID stays 0 and the login is refused.
            DBQuery query = NewQuery(8);
            ServerBody self = ServerArch.SelfBody!;
            string proc = self.DivisionId is 20 or 29 ? "_CertifyUser_For_SMC" : "_CertifyUser";
            int nResult = query.ExecuteFormat($"exec {proc} '{GmUtil.Sql(id)}','{GmUtil.Sql(password)}','{GmUtil.Sql(key)}'");
            uint dwId = BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer);
            byte bySecurity = query.Buffer[4];
            if (nResult < 0)
            {
                byError = 3;
            }
            else if (dwId == 0)
            {
                byError = 2;
            }
            else if (!CertData.ContainsIP(bySecurity, CertData.GetSettingValue("SMC_Login")))
            {
                byError = 4;
            }
            else
            {
                SMUser user = new()
                {
                    Id = dwId,
                    UserId = id,
                    Password = password,
                    SessionId = msg.SessionId,
                    Security = bySecurity,
                };
                Users.TryAdd(msg.SessionId, user);
                ServerArch.NotifySessions.Add(user.SessionId);
                reply.WriteByte(1);
                reply.WriteByte(bySecurity);
                reply.WriteByte(self.Division?.Id ?? 0);
                CertData.SerializeRecordLists(reply);
                reply.SendTo(msg.SessionId, false);
                WriteLog(msg.SessionId, 9, $"Login : {id}");
                return;
            }
        }
        reply.WriteByte(2);
        reply.WriteByte(byError);
        reply.SendTo(msg.SessionId, false);
    }

    // 0x7002: the architecture, (massive) 0xB002 with each record list as
    // (BYTE 1, record)..., BYTE 0.
    private static void WriteRecordList<T>(MassiveMsg reply, IEnumerable<T>? list) where T : PackedRecord
    {
        foreach (T record in list ?? [])
        {
            reply.WriteByte(1);
            reply.Write(record.Raw);
        }
        reply.WriteByte(0);
    }

    private void OnMsg_7002(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg reply = SMJobUtil.NewReply(0xB002);
        WriteRecordList(reply, ServerArch.Modules);
        WriteRecordList(reply, ServerArch.Contents);
        WriteRecordList(reply, ServerArch.Divisions);
        WriteRecordList(reply, ServerArch.Farms);
        WriteRecordList(reply, ServerArch.FarmContents);
        WriteRecordList(reply, ServerArch.Shards);
        WriteRecordList(reply, ServerArch.Machines);
        WriteRecordList(reply, ServerArch.Bodies);
        WriteRecordList(reply, ServerArch.Cords);
        reply.SendTo(msg!.SessionId, false);
    }

    // 0x7003 / 0x7004: module versions and their files (jobs).
    private void OnMsg_7003(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        OverlapJobSMModuleVersion job = OverlapJobSMModuleVersion.Alloc();
        job.Setup(Task, msg!.SessionId);
        PostJob(job);
    }

    private void OnMsg_7004(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byModuleId = msg!.ReadByte();
        byte byContentId = msg.ReadByte();
        OverlapJobSMModuleVersionFile job = OverlapJobSMModuleVersionFile.Alloc();
        job.Setup(Task, msg.SessionId, byModuleId, byContentId);
        PostJob(job);
    }

    // -----------------------------------------------------------------------------------------
    // 0x7200..0x7205, 0xA20D: content users.

    private void OnMsg_7200(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string pattern = msg!.ReadString();
        WriteLog(msg.SessionId, 15, $"Online User Query REQ : {pattern}");
        MassiveMsg reply = SMJobUtil.NewReply(0xB200);
        reply.WriteByte(1);
        GlobalManagerMainProcess.Current!.Users.WriteUserQuery(reply, pattern);
        reply.SendTo(msg.SessionId, false);
    }

    // Ban: 0x620D {JID} to the user's AgentServer.
    private void OnMsg_7201(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        WriteLog(msg.SessionId, 14, $"Online User Ban REQ : {id}");
        ContentUser? user = GlobalManagerMainProcess.Current!.Users.FindByAccount(id);
        if (user == null)
        {
            Msg fail = NewMsg(0xB201);
            fail.WriteByte(2);
            fail.WriteByte(1);
            Send(msg.SessionId, fail);
            return;
        }
        Msg relay = NewMsg(0x620D);
        relay.WriteUInt32(user.JID);
        SMRelayParam param = new() { SessionId = msg.SessionId, Dw8 = user.JID, BodyId = user.AgentBodyId };
        if (!RelayWithParam(relay, user.AgentBodyId, param))
        {
            Msg reply = NewMsg(0xB201);
            reply.WriteByte(2);
            reply.WriteByte(2);
            Send(msg.SessionId, reply);
        }
    }

    // The AgentServer's answer {BYTE result}: 2 means the user was logged out (unregistered
    // here).
    private void OnMsg_A20D(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byResult = msg!.ReadByte();
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        if (byResult == 2)
            GlobalManagerMainProcess.Current!.Users.Unregister(param.Dw8);
        Msg reply = NewMsg(0xB201);
        reply.WriteByte(1);
        Send(param.SessionId, reply);
    }

    // 0xB204 {division, users, daily visitors, all visitors, users per shard}.
    private void OnMsg_7204(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ContentUserRegistry users = GlobalManagerMainProcess.Current!.Users;
        (int online, int visitedToday, int visitedTotal) = users.GetCounts();
        Msg reply = NewMsg(0xB204);
        reply.WriteByte(ServerArch.SelfBody!.DivisionId);
        reply.WriteInt32(online);
        reply.WriteInt32(visitedToday);
        reply.WriteInt32(visitedTotal);
        users.UpdateShardCounts();
        ContentUserRegistry.WriteShardCounts(reply);
        Send(msg!.SessionId, reply);
    }

    // Reloads the franchise addresses: 0xB205 {1, DWORD count} or {2}.
    private void OnMsg_7205(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        WriteLog(msg!.SessionId, 13, "Launch Server REQ");
        int nCount = GlobalManagerMainProcess.Current!.ReloadFranchiseAddresses();
        Msg reply = NewMsg(0xB205);
        if (nCount < 0)
        {
            reply.WriteByte(2);
        }
        else
        {
            reply.WriteByte(1);
            reply.WriteInt32(nCount);
        }
        Send(msg.SessionId, reply);
    }

    // 0x6313 {DWORD JID, string} (relayed from an AgentServer): logged with the user's account;
    // answered 0xA313 {1}.
    private void OnMsg_6313(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwJID = msg!.ReadUInt32();
        string text = msg.ReadString();
        ContentUser? user = GlobalManagerMainProcess.Current!.Users.Find(dwJID);
        if (user != null)
            WriteUserLog(text, user.ID);
        Msg reply = NewMsg(0xA313);
        reply.WriteByte(1);
        Process?.SendRelayReply(msg.SessionId, dwRelayId, reply);
    }

    // -----------------------------------------------------------------------------------------
    // 0x7206..0x7209: articles (jobs).

    private void OnMsg_7206(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byContentId = msg!.ReadByte();
        OverlapJobArticle job = OverlapJobArticle.Alloc();
        job.Setup(Task, 0, null, msg.SessionId, byContentId, 0, null);
        PostJob(job);
    }

    private void OnMsg_7207(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byContentId = msg!.ReadByte();
        string title = msg.ReadString();
        string text = msg.ReadString();
        WriteLog(msg.SessionId, 11, $"Add Article {title}");
        OverlapJobArticle job = OverlapJobArticle.Alloc();
        job.Setup(Task, 1, title, msg.SessionId, byContentId, 0, text);
        PostJob(job);
    }

    private void OnMsg_7208(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwArticleId = msg!.ReadUInt32();
        WriteLog(msg.SessionId, 11, $"Delete Article {(int)dwArticleId}");
        OverlapJobArticle job = OverlapJobArticle.Alloc();
        job.Setup(Task, 2, null, msg.SessionId, 0, dwArticleId, null);
        PostJob(job);
    }

    private void OnMsg_7209(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwArticleId = msg!.ReadUInt32();
        string title = msg.ReadString();
        string text = msg.ReadString();
        WriteLog(msg.SessionId, 11, "Edit Article");
        OverlapJobArticle job = OverlapJobArticle.Alloc();
        job.Setup(Task, 3, title, msg.SessionId, 0, dwArticleId, text);
        PostJob(job);
    }

    // -----------------------------------------------------------------------------------------
    // 0x7300..0x7307: security descriptions (division DB). Answers {1} (and the refreshed data
    // for the SMC) or {2, 0}.

    private void AnswerSecurityQuery(Msg msg, Msg reply, int nResult)
    {
        if (nResult >= 0)
        {
            reply.WriteByte(1);
            RefreshSecurityData(msg.SessionId);
        }
        else
        {
            reply.WriteByte(2);
            reply.WriteByte(0);
        }
        Send(msg.SessionId, reply);
    }

    private void OnMsg_7300(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string name = msg!.ReadString();
        string desc = msg.ReadString();
        WriteLog(msg.SessionId, 12, $"Add Security Description REQ : Name[{name}], Desc[{desc}]");
        Msg reply = NewMsg(0xB300);
        int nResult = NewQuery().ExecuteFormat($"insert _SecurityDescription values( '{GmUtil.Sql(name)}', '{GmUtil.Sql(desc)}')");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7301(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwId = msg!.ReadUInt32();
        CertDataSetting? setting = CertData.FindSetting(dwId);
        if (setting != null)
            WriteLog(msg.SessionId, 12, $"Delete Security Description REQ : ID[{(int)dwId}] Name[{setting.Name}]");
        Msg reply = NewMsg(0xB301);
        int nResult = NewQuery().ExecuteFormat($"delete _SecurityDescription where nID = {(int)dwId}");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7302(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string name = msg!.ReadString();
        string desc = msg.ReadString();
        WriteLog(msg.SessionId, 12, $"Add Security Description Group REQ : Name[{name}] Description[{desc}]");
        Msg reply = NewMsg(0xB302);
        int nResult = NewQuery().ExecuteFormat($"insert _SecurityDescriptionGroup values( '{GmUtil.Sql(name)}', '{GmUtil.Sql(desc)}')");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7303(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byId = msg!.ReadByte();
        CertDataGroup? group = CertData.FindGroup(byId);
        if (group != null)
            WriteLog(msg.SessionId, 12, $"Delete Security Description Group REQ : ID[{byId}] Name[{group.Name}]");
        Msg reply = NewMsg(0xB303);
        int nResult = NewQuery().ExecuteFormat($"delete _SecurityDescriptionGroup where nID = '{byId}'");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7304(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byGroupId = msg!.ReadByte();
        uint dwDescId = msg.ReadUInt32();
        WriteLog(msg.SessionId, 12, $"Add Security Descrition Group Assign : Group_ID[{byGroupId}] Description_ID[{(int)dwDescId}]");
        Msg reply = NewMsg(0xB304);
        int nResult = NewQuery().ExecuteFormat($"insert _SecurityDescriptionGroupAssign values( '{byGroupId}', '{(int)dwDescId}')");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7305(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        byte byGroupId = msg!.ReadByte();
        uint dwDescId = msg.ReadUInt32();
        WriteLog(msg.SessionId, 12, $"Delete Security Description Group Assign : Group_ID[{byGroupId}] Description_ID[{(int)dwDescId}]");
        Msg reply = NewMsg(0xB305);
        int nResult = NewQuery().ExecuteFormat(
            $"delete _SecurityDescriptionGroupAssign where nGroupID = {byGroupId} and nDescriptionID = {(int)dwDescId}");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    private void OnMsg_7307(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwId = msg!.ReadUInt32();
        string desc = msg.ReadString();
        WriteLog(msg.SessionId, 12, $"Modify Security Description : ID[{(int)dwId}] Description[{desc}]");
        Msg reply = NewMsg(0xB307);
        int nResult = NewQuery().ExecuteFormat($"update _SecurityDescription set szDesc = '{GmUtil.Sql(desc)}' where nID = {(int)dwId}");
        AnswerSecurityQuery(msg, reply, nResult);
    }

    // -----------------------------------------------------------------------------------------
    // 0x7400..0x7412: SMC accounts and queries.

    private void OnMsg_7400(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        WriteLog(msg.SessionId, 12, $"Query User REQ : {id}");
        OverlapJobQueryUser job = OverlapJobQueryUser.Alloc();
        job.Setup(Task, id, msg.SessionId);
        PostJob(job);
    }

    // {1}, or {2, 1} when the query failed.
    private static void AnswerUserQuery(Msg msg, Msg reply, int nResult)
    {
        if (nResult < 0)
            reply.WriteByte(2);
        reply.WriteByte(1);
        Send(msg.SessionId, reply);
    }

    private void OnMsg_7401(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        SMUserRecord rec = SMUserRecord.Read(msg!);
        WriteLog(msg!.SessionId, 12, $"Add User REQ : {rec.UserId}");
        Msg reply = NewMsg(0xB401);
        int nResult = NewQuery().ExecuteFormat(
            $"exec _AddUser '{GmUtil.Sql(rec.UserId)}','{GmUtil.Sql(rec.Password)}','{GmUtil.Sql(rec.Name)}','{GmUtil.Sql(rec.A)}'," +
            $"'{GmUtil.Sql(rec.B)}','{GmUtil.Sql(rec.C)}','{GmUtil.Sql(rec.D)}',{rec.By1F4},{rec.By1F5},'{GmUtil.Sql(rec.Sz1F6)}'");
        AnswerUserQuery(msg, reply, nResult);
    }

    private void OnMsg_7402(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        uint dwId = msg!.ReadUInt32();
        WriteLog(msg.SessionId, 12, $"Delete User REQ : ID[{(int)dwId}]");
        Msg reply = NewMsg(0xB402);
        int nResult = NewQuery().ExecuteFormat($"exec _DeleteUser {(int)dwId}");
        AnswerUserQuery(msg, reply, nResult);
    }

    private void OnMsg_7403(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        SMUserRecord rec = SMUserRecord.Read(msg!);
        WriteLog(msg!.SessionId, 12, $"Modify User REQ : ID[{(int)rec.Id}] User_ID[{rec.UserId}]");
        Msg reply = NewMsg(0xB403);
        int nResult = NewQuery().ExecuteFormat(
            $"exec _EditUser {(int)rec.Id},'{GmUtil.Sql(rec.Password)}','{GmUtil.Sql(rec.Name)}','{GmUtil.Sql(rec.A)}','{GmUtil.Sql(rec.B)}'," +
            $"'{GmUtil.Sql(rec.C)}','{GmUtil.Sql(rec.D)}',{rec.By1F4},{rec.By1F5},'{GmUtil.Sql(rec.Sz1F6)}'");
        AnswerUserQuery(msg, reply, nResult);
    }

    // {string account ("-": all), BYTE type, string begin, string end}
    private void OnMsg_7404(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        byte byType = msg.ReadByte();
        string begin = msg.ReadString();
        string end = msg.ReadString();
        if (id == "-")
            id = string.Empty;
        WriteLog(msg.SessionId, 23, $"Query SMLog REQ : User_ID[{id}] Begin[{begin}] End[{end}]");
        OverlapJobQuerySMLog job = OverlapJobQuerySMLog.Alloc();
        job.Setup(Task, begin, end, msg.SessionId, id, byType);
        PostJob(job);
    }

    // {BYTE type, string query when type 1}
    private void OnMsg_7405(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string query = string.Empty;
        byte byType = msg!.ReadByte();
        if (byType == 1)
        {
            query = msg.ReadString();
            WriteLog(msg.SessionId, 24, $"Query Content User Account REQ : Query String [{query}]");
        }
        else
        {
            WriteLog(msg.SessionId, 24, "Query Content User Account REQ : Query Blocked User");
        }
        OverlapJobQueryContentUserAccount job = OverlapJobQueryContentUserAccount.Alloc();
        job.Setup(Task, query, msg.SessionId, byType);
        PostJob(job);
    }

    private void OnMsg_7407(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        WriteLog(msg.SessionId, 24, $"Query Punishment REQ : User ID[ {id}]");
        OverlapJobQueryPunishment job = OverlapJobQueryPunishment.Alloc();
        job.Setup(Task, id, msg.SessionId);
        PostJob(job);
    }

    // (massive) {BYTE job, DWORD serial, DWORD JID, BYTE type, string, WORD shard, 5 strings,
    // 4 dates of 16 bytes (read as TIMESTAMP_STRUCT)}
    private void OnMsg_7408(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg m = massive!;
        byte byJob = m.ReadByte();
        uint dwSerial = m.ReadUInt32();
        uint dwJID = m.ReadUInt32();
        byte byType = m.ReadByte();
        string s1 = GmUtil.ReadMassiveString(m);
        ushort wShardId = m.ReadUInt16();
        string s2 = GmUtil.ReadMassiveString(m);
        string s3 = GmUtil.ReadMassiveString(m);
        string s4 = GmUtil.ReadMassiveString(m);
        string s5 = GmUtil.ReadMassiveString(m);
        string s6 = GmUtil.ReadMassiveString(m);
        Span<byte> b = stackalloc byte[16];
        m.Read(b);
        DBTimestamp t1 = SMJobUtil.ReadTimestamp(b);
        m.Read(b);
        DBTimestamp t2 = SMJobUtil.ReadTimestamp(b);
        m.Read(b);
        DBTimestamp t3 = SMJobUtil.ReadTimestamp(b);
        m.Read(b);
        DBTimestamp t4 = SMJobUtil.ReadTimestamp(b);
        WriteLog(m.SessionId, 24, $"Punishment Job REQ : Job[ {byJob}], Serial No[ {(int)dwSerial}], User ID[ {(int)dwJID}]");
        OverlapJobPunishment job = OverlapJobPunishment.Alloc();
        job.Setup(Task, s1, s2, m.SessionId, byJob, dwSerial, dwJID, byType, wShardId, s3, s4, s5, s6, t1, t2, t3, t4);
        PostJob(job);
    }

    private void OnMsg_7409(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        WriteQueryLog(msg.SessionId, $"Query Char Owned By User [{id}]");
        OverlapJobQueryCharOwnedUser job = OverlapJobQueryCharOwnedUser.Alloc();
        job.Setup(Task, id, msg.SessionId);
        PostJob(job);
    }

    private void OnMsg_7410(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        WriteQueryLog(msg.SessionId, $"Query User By User ID [{id}]");
        OverlapJobQueryUserByUserID job = OverlapJobQueryUserByUserID.Alloc();
        job.Setup(Task, id, msg.SessionId);
        PostJob(job);
    }

    // The JID of a game account (account DB; the table depends on the division): 0xB411
    // {1, DWORD}, {2, 1} without row, {2, 0} when the query failed.
    private void OnMsg_7411(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        string id = msg!.ReadString();
        Msg reply = NewMsg(0xB411);
        DBQuery query = new(GmDB.Account, 1, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(query.Buffer, 0xFFFFFFFF);
        query.Trigger = q =>
        {
            if (q.RowFetched)
            {
                reply.WriteByte(1);
                reply.WriteBytes(q.Buffer.AsSpan(q.BufferOffset, 4));
            }
            return true;
        };
        string sqlId = GmUtil.Sql(id);
        string text = (ServerArch.SelfBody!.Division?.Id ?? 0) switch
        {
            1 or 2 => $"select sr_code from sr_member1 with (nolock) where sr_id = '{sqlId}'",
            4 => $"select nID from sr_member1 with (nolock) where sr_id = '{sqlId}'",
            18 => $"select nID from _User with (nolock) where szUserID = '{sqlId}'",
            _ => $"select JID from TB_User with (nolock) where strUserID = '{sqlId}'",
        };
        if (query.ExecuteFormat(text) < 0)
        {
            reply.WriteByte(2);
            reply.WriteByte(0);
        }
        else if (BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer) == 0xFFFFFFFF)
        {
            reply.WriteByte(2);
            reply.WriteByte(1);
        }
        Send(msg.SessionId, reply);
    }

    // {WORD shard, BYTE type, string begin, string end}
    private void OnMsg_7412(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        ushort wShardId = msg!.ReadUInt16();
        byte byType = msg.ReadByte();
        string begin = msg.ReadString();
        string end = msg.ReadString();
        OverlapJobConcurrentUserLog job = OverlapJobConcurrentUserLog.Alloc();
        job.Setup(Task, msg.SessionId, wShardId, byType, begin, end);
        PostJob(job);
    }

    // -----------------------------------------------------------------------------------------
    // 0x4023 (massive) {WORD body, (BYTE 1, 2443-byte record)..., BYTE 0}: relayed to the body;
    // the answer 0x8023 goes back to the SMC.

    private void OnMsg_4023(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        MassiveMsg m = massive!;
        ushort wBodyId = m.ReadUInt16();
        MassiveMsg relay = SMJobUtil.NewReply(0x4023);
        byte byMore = m.ReadByte();
        byte[] record = new byte[2443];
        while (byMore == 1)
        {
            m.Read(record);
            relay.WriteByte(byMore);
            relay.Write(record);
            byMore = m.ReadByte();
        }
        relay.WriteByte(0);
        SMRelayParam param = new() { SessionId = m.SessionId, Dw8 = 0x4023, BodyId = wBodyId };
        uint dwHandle = AddParam(param);
        if (Process?.RelayMassiveMsgToBody(relay, wBodyId, 0, 0, dwHandle) != true)
        {
            _relayParams.Remove(dwHandle);
            Msg reply = NewMsg(0x8023);
            reply.WriteByte(0);
            Send(m.SessionId, reply);
        }
    }

    private void OnMsg_8023(Msg? msg, uint dwRelayId, uint dwContext, MassiveMsg? massive)
    {
        // Without context the original called through a NULL object; there is no SMC to answer.
        SMRelayParam? param = TakeParam(dwContext);
        if (param == null)
            return;
        Msg reply = NewMsg(0x8023);
        reply.WriteByte(1);
        Send(param.SessionId, reply);
    }
}
