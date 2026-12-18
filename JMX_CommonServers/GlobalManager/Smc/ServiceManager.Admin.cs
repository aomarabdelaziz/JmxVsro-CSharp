using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Jobs.Smc;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Smc;

// Administration: the security descriptions, the SMC accounts, the queries of accounts, logs and
// punishments, and the articles.
public sealed partial class ServiceManager
{
    private const int DateSize = 16;

    private void RegisterAdminHandlers()
    {
        // Security descriptions (division DB, at once)
        OnRequest(0x7300, OnAddSecurityDescription);
        OnRequest(0x7301, OnDeleteSecurityDescription);
        OnRequest(0x7302, OnAddSecurityGroup);
        OnRequest(0x7303, OnDeleteSecurityGroup);
        OnRequest(0x7304, msg => OnSecurityGroupAssignment(msg, add: true));
        OnRequest(0x7305, msg => OnSecurityGroupAssignment(msg, add: false));
        OnRequest(0x7307, OnEditSecurityDescription);

        // SMC accounts (division DB, at once) and queries (jobs)
        OnRequest(0x7400, OnQuerySmcAccount);
        OnRequest(0x7401, OnAddSmcAccount);
        OnRequest(0x7402, OnDeleteSmcAccount);
        OnRequest(0x7403, OnEditSmcAccount);
        OnRequest(0x7404, OnQuerySmcLog);
        OnRequest(0x7405, OnQueryGameAccounts);
        OnRequest(0x7407, OnQueryPunishments);
        OnMassiveRequest(0x7408, OnSavePunishment);
        OnRequest(0x7409, OnQueryCharacterOwner);
        OnRequest(0x7410, OnQueryGameAccount);
        OnRequest(0x7412, OnQueryConcurrentUserLog);

        // Articles (jobs)
        OnRequest(0x7206, msg => PostJob(ArticleJob.Create(Task, msg.SessionId, ArticleJob.Operation.List, contentId: msg.ReadByte())));
        OnRequest(0x7207, OnAddArticle);
        OnRequest(0x7208, OnDeleteArticle);
        OnRequest(0x7209, OnEditArticle);
    }

    // ---------------------------------------------------------------------------------------
    // Security descriptions: answers {1} (and the reloaded data for the SMC) or {2, 0}.

    private void OnAddSecurityDescription(Msg msg)
    {
        string name = msg.ReadString();
        string description = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Administration, $"Add Security Description REQ : Name[{name}], Desc[{description}]");
        RunSecurityChange(msg, 0xB300, $"insert _SecurityDescription values( '{GmUtil.Sql(name)}', '{GmUtil.Sql(description)}')");
    }

    private void OnDeleteSecurityDescription(Msg msg)
    {
        uint id = msg.ReadUInt32();
        if (CertData.FindSetting(id) is { } setting)
            Audit(msg.SessionId, SmcLogType.Administration, $"Delete Security Description REQ : ID[{(int)id}] Name[{setting.Name}]");
        RunSecurityChange(msg, 0xB301, $"delete _SecurityDescription where nID = {(int)id}");
    }

    private void OnAddSecurityGroup(Msg msg)
    {
        string name = msg.ReadString();
        string description = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Administration, $"Add Security Description Group REQ : Name[{name}] Description[{description}]");
        RunSecurityChange(msg, 0xB302, $"insert _SecurityDescriptionGroup values( '{GmUtil.Sql(name)}', '{GmUtil.Sql(description)}')");
    }

    private void OnDeleteSecurityGroup(Msg msg)
    {
        byte id = msg.ReadByte();
        if (CertData.FindGroup(id) is { } group)
            Audit(msg.SessionId, SmcLogType.Administration, $"Delete Security Description Group REQ : ID[{id}] Name[{group.Name}]");
        RunSecurityChange(msg, 0xB303, $"delete _SecurityDescriptionGroup where nID = '{id}'");
    }

    // 0x7304 / 0x7305 {BYTE group, DWORD description}: assign or remove a description of a group.
    private void OnSecurityGroupAssignment(Msg msg, bool add)
    {
        byte groupId = msg.ReadByte();
        uint descriptionId = msg.ReadUInt32();
        if (add)
        {
            // "Descrition" is the original's spelling.
            Audit(msg.SessionId, SmcLogType.Administration, $"Add Security Descrition Group Assign : Group_ID[{groupId}] Description_ID[{(int)descriptionId}]");
            RunSecurityChange(msg, 0xB304, $"insert _SecurityDescriptionGroupAssign values( '{groupId}', '{(int)descriptionId}')");
        }
        else
        {
            Audit(msg.SessionId, SmcLogType.Administration, $"Delete Security Description Group Assign : Group_ID[{groupId}] Description_ID[{(int)descriptionId}]");
            RunSecurityChange(msg, 0xB305,
                $"delete _SecurityDescriptionGroupAssign where nGroupID = {groupId} and nDescriptionID = {(int)descriptionId}");
        }
    }

    private void OnEditSecurityDescription(Msg msg)
    {
        uint id = msg.ReadUInt32();
        string description = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Administration, $"Modify Security Description : ID[{(int)id}] Description[{description}]");
        RunSecurityChange(msg, 0xB307, $"update _SecurityDescription set szDesc = '{GmUtil.Sql(description)}' where nID = {(int)id}");
    }

    private void RunSecurityChange(Msg msg, ushort replyOpcode, string sql)
    {
        Msg reply = new(replyOpcode);
        if (DivisionQuery().ExecuteFormat(sql) >= 0)
        {
            reply.WriteByte(1);
            PostJob(RefreshSecurityDataJob.Create(Task, msg.SessionId));
        }
        else
        {
            reply.WriteByte(2).WriteByte(0);
        }
        Send(msg.SessionId, reply);
    }

    // ---------------------------------------------------------------------------------------
    // SMC accounts: answers {1}, or {2, 1} when the query fails.

    private void OnQuerySmcAccount(Msg msg)
    {
        string account = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Administration, $"Query User REQ : {account}");
        PostJob(QuerySmcAccountJob.Create(Task, msg.SessionId, account));
    }

    private void OnAddSmcAccount(Msg msg)
    {
        SmcAccountRecord r = SmcAccountRecord.Read(msg);
        Audit(msg.SessionId, SmcLogType.Administration, $"Add User REQ : {r.Account}");
        RunAccountChange(msg, 0xB401,
            $"exec _AddUser '{GmUtil.Sql(r.Account)}','{GmUtil.Sql(r.Password)}','{GmUtil.Sql(r.Name)}','{GmUtil.Sql(r.A)}'," +
            $"'{GmUtil.Sql(r.B)}','{GmUtil.Sql(r.C)}','{GmUtil.Sql(r.D)}',{r.Flag1},{r.Flag2},'{GmUtil.Sql(r.E)}'");
    }

    private void OnDeleteSmcAccount(Msg msg)
    {
        uint id = msg.ReadUInt32();
        Audit(msg.SessionId, SmcLogType.Administration, $"Delete User REQ : ID[{(int)id}]");
        RunAccountChange(msg, 0xB402, $"exec _DeleteUser {(int)id}");
    }

    private void OnEditSmcAccount(Msg msg)
    {
        SmcAccountRecord r = SmcAccountRecord.Read(msg);
        Audit(msg.SessionId, SmcLogType.Administration, $"Modify User REQ : ID[{(int)r.Id}] User_ID[{r.Account}]");
        RunAccountChange(msg, 0xB403,
            $"exec _EditUser {(int)r.Id},'{GmUtil.Sql(r.Password)}','{GmUtil.Sql(r.Name)}','{GmUtil.Sql(r.A)}','{GmUtil.Sql(r.B)}'," +
            $"'{GmUtil.Sql(r.C)}','{GmUtil.Sql(r.D)}',{r.Flag1},{r.Flag2},'{GmUtil.Sql(r.E)}'");
    }

    private static void RunAccountChange(Msg msg, ushort replyOpcode, string sql)
    {
        Msg reply = new(replyOpcode);
        if (DivisionQuery().ExecuteFormat(sql) < 0)
            reply.WriteByte(2);
        reply.WriteByte(1);
        Send(msg.SessionId, reply);
    }

    // ---------------------------------------------------------------------------------------
    // Queries (jobs)

    /// <summary>0x7404 {account ("-": all), BYTE type, begin, end}: the SMC log.</summary>
    private void OnQuerySmcLog(Msg msg)
    {
        string account = msg.ReadString();
        byte type = msg.ReadByte();
        string begin = msg.ReadString();
        string end = msg.ReadString();
        if (account == "-")
            account = string.Empty;
        Audit(msg.SessionId, SmcLogType.LogQuery, $"Query SMLog REQ : User_ID[{account}] Begin[{begin}] End[{end}]");
        PostJob(QuerySmcLogJob.Create(Task, msg.SessionId, account, type, begin, end));
    }

    /// <summary>0x7405 {BYTE type, search text when type 1}: blocked accounts (0) or a search (1).</summary>
    private void OnQueryGameAccounts(Msg msg)
    {
        byte type = msg.ReadByte();
        string search = type == 1 ? msg.ReadString() : string.Empty;
        Audit(msg.SessionId, SmcLogType.AccountQuery, type == 1
            ? $"Query Content User Account REQ : Query String [{search}]"
            : "Query Content User Account REQ : Query Blocked User");
        PostJob(QueryGameAccountsJob.Create(Task, msg.SessionId, type, search));
    }

    private void OnQueryPunishments(Msg msg)
    {
        string account = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.AccountQuery, $"Query Punishment REQ : User ID[ {account}]");
        PostJob(QueryPunishmentsJob.Create(Task, msg.SessionId, account));
    }

    /// <summary>
    /// 0x7408 (massive) {BYTE job, DWORD serial, DWORD JID, BYTE type, reason, WORD shard,
    /// 5 texts, 4 dates of 16 bytes}: register or update a punishment.
    /// </summary>
    private void OnSavePunishment(MassiveMsg msg)
    {
        byte job = msg.ReadByte();
        uint serial = msg.ReadUInt32();
        uint jid = msg.ReadUInt32();
        byte type = msg.ReadByte();
        string reason = GmUtil.ReadMassiveString(msg);
        ushort shardId = msg.ReadUInt16();
        string[] texts = [.. Enumerable.Range(0, 5).Select(_ => GmUtil.ReadMassiveString(msg))];
        DBTimestamp[] dates = new DBTimestamp[4];
        Span<byte> date = stackalloc byte[DateSize];
        for (int i = 0; i < dates.Length; i++)
        {
            msg.Read(date);
            dates[i] = SmcReply.ReadTimestamp(date);
        }
        Audit(msg.SessionId, SmcLogType.AccountQuery, $"Punishment Job REQ : Job[ {job}], Serial No[ {(int)serial}], User ID[ {(int)jid}]");
        PunishmentRequest request = new(job, serial, jid, type, reason, shardId,
            texts[0], texts[1], texts[2], texts[3], texts[4], dates[0], dates[1], dates[2], dates[3]);
        PostJob(SavePunishmentJob.Create(Task, msg.SessionId, request, _main.Punishments));
    }

    private void OnQueryCharacterOwner(Msg msg)
    {
        string character = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Query, $"Query Char Owned By User [{character}]");
        PostJob(QueryCharacterOwnerJob.Create(Task, msg.SessionId, character));
    }

    private void OnQueryGameAccount(Msg msg)
    {
        string account = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Query, $"Query User By User ID [{account}]");
        PostJob(QueryGameAccountJob.Create(Task, msg.SessionId, account));
    }

    /// <summary>0x7412 {WORD shard, BYTE type, begin, end}: the concurrent user log of a shard.</summary>
    private void OnQueryConcurrentUserLog(Msg msg)
    {
        ushort shardId = msg.ReadUInt16();
        byte type = msg.ReadByte();
        string begin = msg.ReadString();
        string end = msg.ReadString();
        PostJob(ConcurrentUserLogJob.Create(Task, msg.SessionId, shardId, type, begin, end));
    }

    // ---------------------------------------------------------------------------------------
    // Articles

    /// <summary>0x7207 {BYTE content, title, text}.</summary>
    private void OnAddArticle(Msg msg)
    {
        byte contentId = msg.ReadByte();
        string title = msg.ReadString();
        string text = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Article, $"Add Article {title}");
        PostJob(ArticleJob.Create(Task, msg.SessionId, ArticleJob.Operation.Add, contentId, title: title, text: text));
    }

    /// <summary>0x7208 {DWORD article}.</summary>
    private void OnDeleteArticle(Msg msg)
    {
        uint articleId = msg.ReadUInt32();
        Audit(msg.SessionId, SmcLogType.Article, $"Delete Article {(int)articleId}");
        PostJob(ArticleJob.Create(Task, msg.SessionId, ArticleJob.Operation.Delete, articleId: articleId));
    }

    /// <summary>0x7209 {DWORD article, title, text}.</summary>
    private void OnEditArticle(Msg msg)
    {
        uint articleId = msg.ReadUInt32();
        string title = msg.ReadString();
        string text = msg.ReadString();
        Audit(msg.SessionId, SmcLogType.Article, "Edit Article");
        PostJob(ArticleJob.Create(Task, msg.SessionId, ArticleJob.Operation.Edit, articleId: articleId, title: title, text: text));
    }
}
