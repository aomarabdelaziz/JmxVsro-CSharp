using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs.Smc;

/// <summary>0x7400 {account}: an SMC account (0xB400, SM_USER_RECORD rows); {2, 1} on failure.</summary>
public sealed class QuerySmcAccountJob : SmcQueryJob
{
    private string _account = string.Empty;

    public static QuerySmcAccountJob Create(ProcessTask? owner, uint sessionId, string account)
    {
        QuerySmcAccountJob job = Create<QuerySmcAccountJob>(owner, sessionId, 0xB400);
        job._account = account;
        return job;
    }

    protected override ushort FailureOpcode => 0xB400;

    public override bool Execute() => Run(GmDB.Default, SmcReply.AccountRowSize, $"exec _QueryUser '{GmUtil.Sql(_account)}'");

    public override bool OnFail()
    {
        SmcReply.NewMassive(0xB400).WriteByte(2).WriteByte(1).SendTo(SessionId, false);
        return true;
    }
}

/// <summary>0x7404: lines of the SMC log (0xB404).</summary>
public sealed class QuerySmcLogJob : SmcQueryJob
{
    private string _account = string.Empty;
    private byte _type;
    private string _begin = string.Empty;
    private string _end = string.Empty;

    public static QuerySmcLogJob Create(ProcessTask? owner, uint sessionId, string account, byte type, string begin, string end)
    {
        QuerySmcLogJob job = Create<QuerySmcLogJob>(owner, sessionId, 0xB404);
        job._account = account;
        job._type = type;
        job._begin = begin;
        job._end = end;
        return job;
    }

    protected override ushort FailureOpcode => 0xB404;

    public override bool Execute() =>
        Run(GmDB.Default, SmcReply.LogRowSize,
            $"exec _GetSMLog {_type}, '{GmUtil.Sql(_account)}', '{GmUtil.Sql(_begin)}', '{GmUtil.Sql(_end)}'");
}

/// <summary>0x7405: game accounts, blocked ones (type 0) or by a search text (type 1) (0xB406).</summary>
public sealed class QueryGameAccountsJob : SmcQueryJob
{
    private byte _type;
    private string _search = string.Empty;

    public static QueryGameAccountsJob Create(ProcessTask? owner, uint sessionId, byte type, string search)
    {
        QueryGameAccountsJob job = Create<QueryGameAccountsJob>(owner, sessionId, 0xB406);
        job._type = type;
        job._search = search;
        return job;
    }

    protected override ushort FailureOpcode => 0xB406;

    public override bool Execute() =>
        Run(GmDB.Account, SmcReply.ContentAccountRowSize, $"exec _ViewContentUser {_type},'{GmUtil.Sql(_search)}'");
}

/// <summary>0x7407 {account}: a game account, its details and its punishments (0xB407).</summary>
public sealed class QueryPunishmentsJob : SmcQueryJob
{
    // The fields of the _GetUserInfo row; field 1 is written twice (GM-006: the native TelP/Tel mapping).
    private static readonly int[] InfoFieldBounds = [0, 0x14, 0x2A, 0x3A, SmcReply.UserInfoRowSize];

    private string _account = string.Empty;

    public static QueryPunishmentsJob Create(ProcessTask? owner, uint sessionId, string account)
    {
        QueryPunishmentsJob job = Create<QueryPunishmentsJob>(owner, sessionId, 0xB407);
        job._account = account;
        return job;
    }

    protected override ushort FailureOpcode => 0xB407;

    public override bool Execute()
    {
        // -1 when the procedure answers without a row.
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(query.Buffer, uint.MaxValue);
        if (query.ExecuteFormat($"exec _GetUserJID '{GmUtil.Sql(_account)}'") >= 0
            && BinaryPrimitives.ReadUInt32LittleEndian(query.Buffer) is var jid and not uint.MaxValue)
        {
            query = new DBQuery(GmDB.Account, 0, SmcReply.UserInfoRowSize);
            if (query.ExecuteFormat($"exec _GetUserInfo {(int)jid}") >= 0)
            {
                Reply!.WriteUInt32(jid);
                for (int i = 0; i + 1 < InfoFieldBounds.Length; i++)
                {
                    ReadOnlySpan<byte> field = query.Buffer.AsSpan(InfoFieldBounds[i], InfoFieldBounds[i + 1] - InfoFieldBounds[i]);
                    SmcReply.WriteFieldString(Reply, field);
                    if (i == 1)
                        SmcReply.WriteFieldString(Reply, field);
                }
                return Run(GmDB.Account, SmcReply.PunishmentRowSize, $"select * from _Punishment where UserJID = {(int)jid}");
            }
        }
        DropReply();
        return false;
    }
}

/// <summary>0x7409 {character}: the account of a character (0xB409).</summary>
public sealed class QueryCharacterOwnerJob : SmcQueryJob
{
    private string _character = string.Empty;

    public static QueryCharacterOwnerJob Create(ProcessTask? owner, uint sessionId, string character)
    {
        QueryCharacterOwnerJob job = Create<QueryCharacterOwnerJob>(owner, sessionId, 0xB409);
        job._character = character;
        return job;
    }

    protected override ushort FailureOpcode => 0xB409;

    public override bool Execute() =>
        Run(GmDB.Account, SmcReply.CharOwnerRowSize, $"exec _QueryCharOwnedUser '{GmUtil.Sql(_character)}'");
}

/// <summary>
/// 0x7410 {account}: a game account by name. BUG(GM-008): the answer has the opcode of 0x7409's
/// answer (0xB409), kept for the SMC.
/// </summary>
public sealed class QueryGameAccountJob : SmcQueryJob
{
    private string _account = string.Empty;

    public static QueryGameAccountJob Create(ProcessTask? owner, uint sessionId, string account)
    {
        QueryGameAccountJob job = Create<QueryGameAccountJob>(owner, sessionId, 0xB409);
        job._account = account;
        return job;
    }

    protected override ushort FailureOpcode => 0xB409;

    public override bool Execute() =>
        Run(GmDB.Account, SmcReply.CharOwnerRowSize, $"exec _QueryUserByUserID '{GmUtil.Sql(_account)}'");
}

/// <summary>0x7412: the concurrent user log of a shard (0xB412 {WORD shard, rows of 38 bytes, 0}).</summary>
public sealed class ConcurrentUserLogJob : GlobalJob
{
    private uint _sessionId;
    private ushort _shardId;
    private byte _type;
    private string _begin = string.Empty;
    private string _end = string.Empty;
    private readonly MassiveMsg _reply = SmcReply.NewMassive(0xB412);

    public static ConcurrentUserLogJob Create(ProcessTask? owner, uint sessionId, ushort shardId, byte type, string begin, string end)
    {
        ConcurrentUserLogJob job = Create<ConcurrentUserLogJob>(owner);
        job._sessionId = sessionId;
        job._shardId = shardId;
        job._type = type;
        job._begin = begin;
        job._end = end;
        return job;
    }

    public override bool Execute()
    {
        _reply.WriteUInt16(_shardId);
        DBQuery query = SmcReply.Query(GmDB.Default, SmcReply.ConcurrentUserRowSize,
                                       SmcReply.RowsTo(_reply, SmcReply.ConcurrentUserRowSize));
        if (query.ExecuteFormat($"exec _GetConcurrentUserLog {_shardId}, {_type}, '{GmUtil.Sql(_begin)}', '{GmUtil.Sql(_end)}' ") < 0)
            return false;
        _reply.WriteByte(0);
        return true;
    }

    public override bool OnComplete()
    {
        _reply.SendTo(_sessionId, false);
        return true;
    }

    // As the original: BYTE 0 and the reply as it is.
    public override bool OnFail()
    {
        _reply.WriteByte(0).SendTo(_sessionId, false);
        return true;
    }
}

/// <summary>One line of the SMC audit log (_SMCLog). The result is not checked.</summary>
public sealed class SmcAuditJob : GlobalJob
{
    private string _account = string.Empty;
    private byte _type;
    private string _text = string.Empty;

    public static SmcAuditJob Create(ProcessTask? owner, string account, byte type, string text)
    {
        SmcAuditJob job = Create<SmcAuditJob>(owner);
        job._account = account;
        job._type = type;
        job._text = text;
        return job;
    }

    public override bool Execute()
    {
        new DBQuery(GmDB.Default, 0, 0x104).ExecuteFormat(
            $"insert _SMCLog values ('{GmUtil.Sql(_account)}', {_type}, '{GmUtil.Sql(_text)}', default)");
        return true;
    }
}
