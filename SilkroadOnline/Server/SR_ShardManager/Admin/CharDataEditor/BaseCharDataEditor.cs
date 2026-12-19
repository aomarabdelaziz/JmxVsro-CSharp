using System.Globalization;
using OpenVSRO.BSLib.DB;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// CBaseCharDataEditor (CharDataEditor.h; vftable 0x78ac2c, 0x64 bytes): the worker object of
/// AQ_CharDataEditor (<see cref="CharDataEditorQuery"/>). <see cref="ReadRequest"/> formats one
/// statement from the request, <see cref="Execute"/> runs it on the overlap task and copies the
/// result rows into <see cref="Reply"/>, <see cref="BuildReply"/> does the follow-up work after a
/// success on the main thread. Mode 0 is <see cref="CharDataEditSelector"/>, mode 1
/// <see cref="CharDataEditor"/>. The checks of the original (CCharDataEditor::CheckNotInGame,
/// CheckCharMgrReady, CheckGameServersStopped) are members here and use the shard services.
/// </summary>
public abstract class BaseCharDataEditor
{
    /// <summary>The result code of a check that finds the character in game or users logged in.</summary>
    public const byte ResultInGame = 14;
    /// <summary>The result code of a check that finds a game server running.</summary>
    public const byte ResultServersRunning = 15;

    /// <summary>The services of the shard.</summary>
    protected ShardServices Services { get; }

    /// <summary>CBaseCharDataEditor (0x486850): no result, no reply.</summary>
    protected BaseCharDataEditor(ShardServices services)
    {
        Services = services;
    }

    /// <summary>+04 m_dwRequestID: the request ID of the job.</summary>
    public uint RequestID { get; set; }
    /// <summary>+08 m_strOperator: the operator of the job.</summary>
    public string Operator { get; set; } = string.Empty;
    /// <summary>+24 m_byResult: AQ_RESULT_* or 14 / 15 of the checks; 0xFF none.</summary>
    public byte Result { get; set; } = 0xFF;
    /// <summary>+25 m_byQueryType: the query / edit type, written to the console answer.</summary>
    public byte QueryType { get; set; } = 0xFF;
    /// <summary>+28 m_pReply: the rows of the statement ({1, row}..., 0).</summary>
    public MassiveMsg? Reply { get; set; }
    /// <summary>+2C m_strQuery: the statement.</summary>
    public string Query { get; set; } = string.Empty;
    /// <summary>+48 m_strMessage: the console description.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>vf01: reads the request after the AQ header (the request ID and operator of the job).</summary>
    public abstract bool ReadRequest(Msg msg, uint dwRequestID, string op);
    /// <summary>vf02: back to the state of a new object (the reply released).</summary>
    public abstract void Reset();
    /// <summary>vf03: runs the statement (overlap task).</summary>
    public abstract bool Execute();
    /// <summary>vf04: the follow-up work of a success (main thread).</summary>
    public abstract bool BuildReply();

    /// <summary>The allocation of the reply in the request readers (an existing one asserts and is dropped).</summary>
    protected void AllocReply()
    {
        if (Reply != null)
        {
            Diagnostics.AssertFail("CBaseCharDataEditor::ReadRequest: reply exists");
            Reply.ReleaseMsgs();
        }
        Reply = new MassiveMsg(MassiveMode.Write);
    }

    /// <summary>Releases the reply (CMassiveMsg::Free of Reset).</summary>
    protected void FreeReply()
    {
        Reply?.ReleaseMsgs();
        Reply = null;
    }

    /// <summary>The "CharDataEdit Request Message is invalid!!" catch of the readers: logged, result 5.</summary>
    protected bool OnInvalidRequest()
    {
        Log.Printf(LogFlags.Warning, "CharDataEdit Request Message is invalid!!");
        Result = AdminQueryResults.Injection;
        return false;
    }

    // ---- checks ------------------------------------------------------------------------------

    /// <summary>CMainProcess::IsValidCharName of the readers (no main process asserts; not in the original: false instead of the crash).</summary>
    public bool IsValidName(string name)
    {
        if (!Services.HasMain)
        {
            Diagnostics.AssertFail("CCharDataEditor: no main process");
            return false;
        }
        return Services.Main.IsValidCharName(name);
    }

    /// <summary>
    /// CCharDataEditor::CheckNotInGame (0x4663e0): true when no user plays the character;
    /// otherwise "User In Game!! - CharEdit" and result 14.
    /// </summary>
    public bool CheckNotInGame(string name)
    {
        if (Services.Users.FindUserByCharName(name) == null)
            return true;
        Log.Printf(LogFlags.Warning, "User In Game!! - CharEdit");
        Result = ResultInGame;
        return false;
    }

    /// <summary>CCharDataEditor::CheckCharMgrReady (0x466430): true while no user is logged in (the JID map is empty); otherwise result 14.</summary>
    public bool CheckCharMgrReady()
    {
        if (Services.Users.Count == 0)
            return true;
        Result = ResultInGame;
        return false;
    }

    /// <summary>
    /// CCharDataEditor::CheckGameServersStopped (0x466470): <see cref="CheckCharMgrReady"/>, then
    /// this server in state 4 and every SR_GameServer body stopped (state 0, 4 or 5); otherwise
    /// result 15.
    /// </summary>
    public bool CheckGameServersStopped()
    {
        if (!CheckCharMgrReady())
            return false;
        if (!AreGameServersStopped(ServerArch.SelfBody, ServerArch.Bodies, ServerArch.FindModuleByName("SR_GameServer")))
        {
            Result = ResultServersRunning;
            return false;
        }
        return true;
    }

    /// <summary>
    /// The body states of <see cref="CheckGameServersStopped"/>: the self body in state 4 and
    /// every other body of the game server module in state 0, 4 or 5 (the original reads every
    /// body of the architecture, any shard). Not in the original: no self body is false (the
    /// original dereferences it).
    /// </summary>
    public static bool AreGameServersStopped(ServerBody? self, IReadOnlyList<ServerBody>? bodies, CertModule? gameServer)
    {
        if (self == null || self.State != 4)
            return false;
        if (bodies == null)
            return true;
        foreach (ServerBody body in bodies)
        {
            if (body == self || body.Module != gameServer)
                continue;
            int nState = body.State;
            if (nState != 0 && nState != 4 && nState != 5)
                return false;
        }
        return true;
    }

    // ---- statement formatting ----------------------------------------------------------------

    /// <summary>
    /// A text formatted into a buffer of <paramref name="nCch"/> characters (StringCchPrintfA):
    /// one that does not fit asserts and throws (the readers catch it as an invalid message).
    /// </summary>
    public static string Fit(string text, int nCch)
    {
        if (Ansi.Encoding.GetByteCount(text) > nCch - 1)
        {
            Diagnostics.AssertFail("CCharDataEditor: StringCchPrintfA failed");
            throw new FormatOverflowException();
        }
        return text;
    }

    /// <summary>True when the text fits a buffer of <paramref name="nCch"/> characters.</summary>
    public static bool Fits(string text, int nCch) => Ansi.Encoding.GetByteCount(text) <= nCch - 1;

    /// <summary>The "%f" of a float (six decimals; the CRT texts of infinity and NaN).</summary>
    public static string F(float f)
    {
        double d = f;
        if (double.IsNaN(d))
            return double.IsNegative(d) ? "-nan(ind)" : "nan";
        if (double.IsInfinity(d))
            return d < 0 ? "-inf" : "inf";
        return d.ToString("F6", CultureInfo.InvariantCulture);
    }

    /// <summary>The thrown "int" of a failed statement format (CheckFormatted).</summary>
    public sealed class FormatOverflowException : Exception
    {
        /// <summary>A text that does not fit its buffer.</summary>
        public FormatOverflowException() : base("the text does not fit its buffer") { }
    }

    // ---- statement execution -----------------------------------------------------------------

    /// <summary>
    /// The AQ_DBQuery of Execute: the statement on connection <paramref name="nConnection"/> of
    /// the shard DB with a row buffer of <paramref name="nRowSize"/> bytes and the row trigger
    /// <see cref="OnQueryRow"/> (before a row: <see cref="OnBeforeRow"/>, the buffer cleared). The
    /// DBQuery result.
    /// </summary>
    protected int RunStatement(int nConnection, int nRowSize)
    {
        NoRow = true;
        DBQuery query = new(Services.Db.Session, nConnection, nRowSize);
        query.Trigger = q =>
        {
            if (q.RowFetched)
                return OnQueryRow(q.Buffer.AsSpan(q.BufferOffset, nRowSize));
            OnBeforeRow();
            q.BufferOffset = 0;
            q.Buffer.AsSpan(0, nRowSize).Clear();
            return true;
        };
        // The statement goes through "%s" (the original passes it as the format string).
        return query.ExecuteFormat(Query);
    }

    /// <summary>m_bNoRow of the AQ_DBQuery: true until the trigger runs before the first row.</summary>
    public bool NoRow { get; set; } = true;

    /// <summary>The part of the row trigger before a row: the "no row" flag cleared.</summary>
    public void OnBeforeRow() => NoRow = false;

    /// <summary>The part of the row trigger with a fetched row; false stops the statement.</summary>
    public abstract bool OnQueryRow(ReadOnlySpan<byte> row);
}
