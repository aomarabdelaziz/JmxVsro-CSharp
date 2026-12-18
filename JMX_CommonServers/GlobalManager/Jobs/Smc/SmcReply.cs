using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.BSNet;
using OpenVSRO.ServerFramework;

namespace OpenVSRO.GlobalManager.Jobs.Smc;

/// <summary>
/// Helpers of the SMC answers. Most queries answer with a massive message: BYTE 1, then every
/// row as BYTE 1 + the raw row, BYTE 0 after the rows; a failed query answers {2} (some {2, error}).
/// </summary>
public static class SmcReply
{
    // Row sizes of the result sets (the packed rows go to the SMC as they are).
    public const int ModuleRowSize = ModuleVersionRecord.Size;     // 332
    public const int FileRowSize = ModuleVersionFile.Size;         // 550
    public const int AccountRowSize = 0x206;                       // SM_USER_RECORD
    public const int LogRowSize = 401;
    public const int ContentAccountRowSize = 165;
    public const int PunishmentRowSize = 2124;
    public const int CharOwnerRowSize = 194;
    public const int UserInfoRowSize = 128;
    public const int ArticleRowSize = 1125;
    public const int ConcurrentUserRowSize = 38;

    public static MassiveMsg NewMassive(ushort opcode) => new(MassiveMode.Write) { Opcode = opcode };

    /// <summary>A new massive answer {2} to the session.</summary>
    public static void SendFailure(ushort opcode, uint sessionId) =>
        NewMassive(opcode).WriteByte(2).SendTo(sessionId, false);

    public static void Send(uint sessionId, Msg msg) => NetEngine.Current?.SendMsg(sessionId, msg);

    public static bool IsSessionOpen(uint sessionId) => NetEngine.Current?.GetSessionSocketState(sessionId) != -1;

    /// <summary>The row trigger of the SMC queries: BYTE 1 and the row go to the reply.</summary>
    public static Func<DBQuery, bool> RowsTo(MassiveMsg reply, int rowSize) => q =>
    {
        if (q.RowFetched)
            reply.WriteByte(1).Write(q.Buffer.AsSpan(q.BufferOffset, rowSize));
        else
            Array.Clear(q.Buffer);
        return true;
    };

    /// <summary>A query on connection 0 of the session with a row of the size.</summary>
    public static DBQuery Query(DBSessionMgr? session, int rowSize, Func<DBQuery, bool>? trigger = null) =>
        new(session, 0, rowSize) { Trigger = trigger };

    /// <summary>A TIMESTAMP_STRUCT of 16 bytes (the SMC sends its dates so).</summary>
    public static DBTimestamp ReadTimestamp(ReadOnlySpan<byte> b) =>
        new(BinaryPrimitives.ReadInt16LittleEndian(b), BinaryPrimitives.ReadUInt16LittleEndian(b[2..]),
            BinaryPrimitives.ReadUInt16LittleEndian(b[4..]), BinaryPrimitives.ReadUInt16LittleEndian(b[6..]),
            BinaryPrimitives.ReadUInt16LittleEndian(b[8..]), BinaryPrimitives.ReadUInt16LittleEndian(b[10..]),
            BinaryPrimitives.ReadUInt32LittleEndian(b[12..]));

    /// <summary>"yyyy-MM-dd HH:mm:ss" (SM_FormatDateTime).</summary>
    public static string FormatDateTime(DBTimestamp t) =>
        $"{t.Year}-{t.Month:D2}-{t.Day:D2} {t.Hour:D2}:{t.Minute:D2}:{t.Second:D2}";

    /// <summary>WORD length and the text of a NUL-terminated field.</summary>
    public static void WriteFieldString(MassiveMsg msg, ReadOnlySpan<byte> field)
    {
        int length = field.IndexOf((byte)0);
        if (length < 0)
            length = field.Length;
        msg.WriteUInt16((ushort)length);
        if (length != 0)
            msg.Write(field[..length]);
    }
}

/// <summary>The security descriptions of the division DB (settings, groups, group addresses).</summary>
public static class SecurityRecords
{
    public static bool Load(DBSessionMgr? session, int connection, out List<CertDataSetting> settings,
                            out List<CertDataGroup> groups, out List<CertDataGroupIP> groupIPs)
    {
        settings = [];
        groups = [];
        groupIPs = [];
        return LoadAll(session, connection, "select * from _SecurityDescription with (NOLOCK)", settings)
            && LoadAll(session, connection, "select * from _SecurityDescriptionGroup with (NOLOCK)", groups)
            && LoadAll(session, connection, "select * from _SecurityDescriptionGroupAssign with (NOLOCK)", groupIPs);
    }

    /// <summary>Loads the records and makes them the privileged address maps.</summary>
    public static bool LoadAndApply(DBSessionMgr? session, int connection, bool replace)
    {
        if (!Load(session, connection, out List<CertDataSetting> settings, out List<CertDataGroup> groups,
                  out List<CertDataGroupIP> groupIPs))
        {
            return false;
        }
        if (replace)
            CertData.FreeAll();
        CertData.BuildPrivilegedIPMaps(groups, settings, groupIPs);
        return true;
    }

    private static bool LoadAll<T>(DBSessionMgr? session, int connection, string text, List<T> list) where T : PackedRecord, new()
    {
        int size = new T().Raw.Length;
        DBQuery query = new(session, connection, size)
        {
            Trigger = q =>
            {
                if (!q.RowFetched)
                {
                    Array.Clear(q.Buffer);
                    return true;
                }
                T record = new();
                q.Buffer.AsSpan(q.BufferOffset, size).CopyTo(record.Raw);
                list.Add(record);
                return true;
            },
        };
        return query.ExecuteFormat(text) >= 0;
    }
}

/// <summary>
/// An SMC query with one result set: the rows go to the reply as they come; OnComplete ends the
/// rows with BYTE 0 and sends the reply.
/// </summary>
public abstract class SmcQueryJob : GlobalJob
{
    protected uint SessionId { get; private set; }
    protected MassiveMsg? Reply { get; private set; }

    /// <summary>The job answering the session with the opcode (the reply starts with BYTE 1).</summary>
    protected static T Create<T>(ProcessTask? owner, uint sessionId, ushort replyOpcode) where T : SmcQueryJob, new()
    {
        T job = Create<T>(owner);
        job.SessionId = sessionId;
        job.Reply = SmcReply.NewMassive(replyOpcode).WriteByte(1);
        return job;
    }

    /// <summary>Runs the query with its rows to the reply; drops the reply when it fails.</summary>
    protected bool Run(DBSessionMgr? session, int rowSize, string text)
    {
        if (SmcReply.Query(session, rowSize, SmcReply.RowsTo(Reply!, rowSize)).ExecuteFormat(text) >= 0)
            return true;
        DropReply();
        return false;
    }

    protected void DropReply()
    {
        Reply?.ReleaseMsgs();
        Reply = null;
    }

    public override bool OnComplete()
    {
        Reply!.WriteByte(0).SendTo(SessionId, false);
        return true;
    }

    /// <summary>The failure answer: {2} by default.</summary>
    public override bool OnFail()
    {
        SmcReply.SendFailure(FailureOpcode, SessionId);
        return true;
    }

    protected abstract ushort FailureOpcode { get; }
}
