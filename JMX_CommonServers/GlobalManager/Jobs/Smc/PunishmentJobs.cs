using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.GlobalManager.Punishments;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs.Smc;

/// <summary>A punishment as the SMC sends it (0x7408).</summary>
public sealed record PunishmentRequest(
    byte Job, uint Serial, uint JID, byte Type, string Reason, ushort ShardId,
    string Text2, string Text3, string Text4, string Text5, string Text6,
    DBTimestamp Time1, DBTimestamp Begin, DBTimestamp End, DBTimestamp Time4);

/// <summary>
/// 0x7408: registers (job 0) or updates (job 1) a punishment; 0xB408 {1, job} or {2, job, error}.
/// Error 1: the query failed or the procedure returned another negative value; 2 / 3: it returned
/// -1 (register / update); 4: unknown job. A registered punishment goes to the punishment manager.
/// </summary>
public sealed class SavePunishmentJob : GlobalJob
{
    private const byte JobRegister = 0;
    private const byte JobUpdate = 1;

    private uint _sessionId;
    private PunishmentRequest _request = null!;
    private PunishmentManager? _punishments;
    private byte _error;

    public static SavePunishmentJob Create(ProcessTask? owner, uint sessionId, PunishmentRequest request, PunishmentManager punishments)
    {
        SavePunishmentJob job = Create<SavePunishmentJob>(owner);
        job._sessionId = sessionId;
        job._request = request;
        job._punishments = punishments;
        return job;
    }

    public override bool Execute()
    {
        PunishmentRequest r = _request;
        // -1 (failure) when the procedure answers without a row.
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteInt32LittleEndian(query.Buffer, -1);
        // The quoted texts and times; the original separated them with "," for a register and ", " for an update.
        string[] values =
        [
            .. new[] { r.Text2, r.Text3, r.Text4, r.Text5, r.Text6 }.Select(t => $"'{GmUtil.Sql(t)}'"),
            .. new[] { r.Time1, r.Begin, r.End, r.Time4 }.Select(t => $"'{SmcReply.FormatDateTime(t)}'"),
        ];
        int result = r.Job switch
        {
            JobRegister => query.ExecuteFormat(
                $"EXEC _RegisterPunishment {(int)r.JID},{r.Type},'{GmUtil.Sql(r.Reason)}',{r.ShardId},{string.Join(",", values)}"),
            JobUpdate => query.ExecuteFormat(
                $"EXEC _UpdatePunishment {(int)r.Serial},{(int)r.JID},{r.Type},'{GmUtil.Sql(r.Reason)}', {r.ShardId}, {string.Join(", ", values)}"),
            _ => int.MinValue,
        };
        if (result == int.MinValue)
        {
            _error = 4;
            return false;
        }
        if (result < 0)
        {
            _error = 1;
            return false;
        }
        int returned = BinaryPrimitives.ReadInt32LittleEndian(query.Buffer);
        if (returned < 0)
        {
            _error = returned == -1 ? (byte)(r.Job == JobRegister ? 2 : 3) : (byte)1;
            return false;
        }
        return true;
    }

    public override bool OnComplete()
    {
        SmcReply.Send(_sessionId, new Msg(0xB408, true).WriteByte(1).WriteByte(_request.Job));
        _punishments?.Add(_request.JID, _request.Type, _request.Begin, _request.End);
        Log.Notify("New Punishment inserted!");
        return true;
    }

    public override bool OnFail()
    {
        SmcReply.Send(_sessionId, new Msg(0xB408).WriteByte(2).WriteByte(_request.Job).WriteByte(_error));
        return true;
    }
}

/// <summary>
/// A punishment of the failed-validation tracking (_RegisterAutomatedPunishment); no answer. A
/// failed query or procedure is logged.
/// </summary>
public sealed class AutomatedPunishmentJob : GlobalJob
{
    private string _account = string.Empty;
    private string _punisher = string.Empty;
    private string _guide = string.Empty;
    private string _description = string.Empty;
    private uint _blockMinutes;

    public static AutomatedPunishmentJob Create(ProcessTask? owner, string account, string punisher, string guide,
                                                string description, uint blockMinutes)
    {
        AutomatedPunishmentJob job = Create<AutomatedPunishmentJob>(owner);
        job._account = account;
        job._punisher = punisher;
        job._guide = guide;
        job._description = description;
        job._blockMinutes = blockMinutes;
        return job;
    }

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Account, 0, 4);
        BinaryPrimitives.WriteInt32LittleEndian(query.Buffer, -1);
        string text = $"EXEC _RegisterAutomatedPunishment '{GmUtil.Sql(_account)}',1,'{GmUtil.Sql(_punisher)}'," +
                      $"'{GmUtil.Sql(_guide)}','{GmUtil.Sql(_description)}',{(int)_blockMinutes}";
        if (query.ExecuteFormat(text) < 0)
        {
            Log.Warning($"Query failed!: [{text}]");
            return false;
        }
        int result = BinaryPrimitives.ReadInt32LittleEndian(query.Buffer);
        if (result < 0)
        {
            if (result != -1)
                Log.Warning($"_RegisterAutomatedPunishment Query failed!: [ret: {result}, User: {_account}]");
            return false;
        }
        return true;
    }
}

/// <summary>
/// The articles (_Notice) of a content: 0x7206 list (massive 0xB206), 0x7207 add (0xB207),
/// 0x7208 delete (0xB208), 0x7209 edit (0xB209). Quotes in the texts become spaces.
/// </summary>
public sealed class ArticleJob : GlobalJob
{
    public enum Operation : byte
    {
        List = 0,
        Add = 1,
        Delete = 2,
        Edit = 3,
    }

    private uint _sessionId;
    private Operation _operation;
    private byte _contentId;
    private uint _articleId;
    private string _title = string.Empty;
    private string _text = string.Empty;
    private MassiveMsg? _list;

    public static ArticleJob Create(ProcessTask? owner, uint sessionId, Operation operation, byte contentId = 0,
                                    uint articleId = 0, string? title = null, string? text = null)
    {
        ArticleJob job = Create<ArticleJob>(owner);
        job._sessionId = sessionId;
        job._operation = operation;
        job._contentId = contentId;
        job._articleId = articleId;
        job._title = WithoutQuotes(title ?? string.Empty);
        job._text = WithoutQuotes(text ?? string.Empty);
        if (operation == Operation.List)
            job._list = SmcReply.NewMassive(0xB206).WriteByte(1);
        return job;
    }

    private static string WithoutQuotes(string text) => text.Replace('\'', ' ').Replace('"', ' ');

    public override bool Execute()
    {
        DBQuery query = new(GmDB.Default, 0, SmcReply.ArticleRowSize);
        int result = _operation switch
        {
            Operation.List => List(query),
            Operation.Add => query.ExecuteFormat($"exec _AddArticleData {_contentId},'{GmUtil.Sql(_title)}','{GmUtil.Sql(_text)}'"),
            Operation.Delete => query.ExecuteFormat($"exec _DeleteArticleData {(int)_articleId}"),
            Operation.Edit => query.ExecuteFormat($"exec _UpdateArticleData {(int)_articleId},'{GmUtil.Sql(_title)}','{GmUtil.Sql(_text)}'"),
            _ => 0,
        };
        return result >= 0;
    }

    // Each row: DWORD ID, BYTE, title (80), text (1024), TIMESTAMP_STRUCT edit date.
    private int List(DBQuery query)
    {
        query.Trigger = q =>
        {
            if (!q.RowFetched)
            {
                Array.Clear(q.Buffer);
                return true;
            }
            ReadOnlySpan<byte> row = q.Buffer.AsSpan(q.BufferOffset, SmcReply.ArticleRowSize);
            _list!.WriteByte(1).Write(row[..5]);
            SmcReply.WriteFieldString(_list, row.Slice(5, 80));
            SmcReply.WriteFieldString(_list, row.Slice(85, 1024));
            _list.Write(row.Slice(1109, 16));
            return true;
        };
        return query.ExecuteFormat($"select * from _Notice where ContentID = {_contentId} order by EditDate desc");
    }

    public override bool OnComplete()
    {
        if (_operation == Operation.List)
            _list!.WriteByte(0).SendTo(_sessionId, false);
        else
            Answer(1);
        return true;
    }

    public override bool OnFail()
    {
        if (_operation != Operation.List)
        {
            Answer(2);
            return true;
        }
        _list?.ReleaseMsgs();
        SmcReply.SendFailure(0xB206, _sessionId);
        return true;
    }

    // The answer of add, delete and edit (an unknown operation keeps the opcode 0, as the original).
    private void Answer(byte result)
    {
        ushort opcode = _operation switch
        {
            Operation.Add => 0xB207,
            Operation.Delete => 0xB208,
            Operation.Edit => 0xB209,
            _ => 0,
        };
        SmcReply.Send(_sessionId, new Msg(opcode).WriteByte(result));
    }
}
