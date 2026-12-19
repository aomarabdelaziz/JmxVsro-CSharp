namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// AQ_CharDataEditor (0x4007, AdminQueryJobs.h / .cpp; 0x58 bytes): mode 0 selects character
/// data (<see cref="CharDataEditSelector"/>), mode 1 edits it (<see cref="CharDataEditor"/>);
/// the editor object does the work. The answer (0x8007) is {description, 1, mode, query type,
/// rows of the editor} or {description, 2, result}.
/// </summary>
public sealed class CharDataEditorQuery : AdminQueryJob
{
    /// <summary>AQ_OPCODE_CHAR_DATA_EDIT: the answer.</summary>
    public const ushort ResponseOpcode = 0x8007;

    /// <summary>+50 m_byMode: 0 select, 1 edit; 0xFF none.</summary>
    public byte Mode { get; set; } = 0xFF;
    /// <summary>+54 m_pEditor: the worker of the mode.</summary>
    public BaseCharDataEditor? Editor { get; set; }

    /// <summary>AQ_CharDataEditor::ReleaseId (0x466780): no mode, the editor released.</summary>
    public override void ReturnToPool()
    {
        base.ReturnToPool();
        Mode = 0xFF;
        Editor?.Reset();
        Editor = null;
    }

    /// <summary>
    /// AQ_CharDataEditor::ReadRequest (0x466630): the AQ header, {BYTE mode}, then the request of
    /// the editor of the mode; a failed editor request hands its result over. An unknown mode or a
    /// short message logs "Invalid CharDataEdit Request Message Query Type!!" (result 5).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRelayID)
    {
        if (!base.ReadRequest(msg, dwRelayID))
            return false;
        try
        {
            Mode = msg.ReadByte();
        }
        catch (MsgReadException)
        {
            return OnInvalidMode();
        }
        if (Mode == 0)
            Editor = new CharDataEditSelector(Services);
        else if (Mode == 1)
            Editor = new CharDataEditor(Services);
        else
            return OnInvalidMode();

        if (!Editor.ReadRequest(msg, RequestID, Operator))
        {
            Result = Editor.Result;
            return false;
        }
        return true;
    }

    /// <summary>The catch block of ReadRequest (0x46674f): logged, result 5.</summary>
    private bool OnInvalidMode()
    {
        Log.Printf(LogFlags.Warning, "Invalid CharDataEdit Request Message Query Type!!");
        Result = AdminQueryResults.Injection;
        return false;
    }

    /// <summary>AQ_CharDataEditor::Execute (0x4667b0): the answer begun, the editor's statement; a failure takes the editor's result.</summary>
    public override bool Execute()
    {
        BeginResponse(ResponseOpcode);
        BaseCharDataEditor editor = Editor!;
        if (editor.Execute())
            return true;
        Result = editor.Result;
        return false;
    }

    /// <summary>
    /// AQ_CharDataEditor::OnComplete (0x4667e0): the editor's follow-up work, then the answer
    /// {description, BYTE 1, BYTE mode, BYTE query type, the editor's rows} sent.
    /// </summary>
    public override bool OnComplete()
    {
        BaseCharDataEditor editor = Editor!;
        if (!editor.BuildReply())
            return false;
        MassiveMsg? response = Response;
        if (response != null)
        {
            response.WriteString(editor.Message).WriteByte(1).WriteByte(Mode).WriteByte(editor.QueryType);
            if (editor.Reply != null)
                response.AppendFrom(editor.Reply, false);
        }
        return base.OnComplete();
    }

    /// <summary>
    /// AQ_CharDataEditor::OnFail (0x4668c0): the editor's description (empty when the request
    /// failed before the mode selected an editor), then {2, result}.
    /// </summary>
    public override bool OnFail()
    {
        Response?.WriteString(Editor?.Message ?? string.Empty);
        return base.OnFail();
    }

    /// <summary>AQ_CharDataEditor::OnInitFailed (0x4668a0): the answer begun with the opcode and sent as <see cref="OnFail"/>.</summary>
    public override bool OnInitFailed(ushort wOpcode)
    {
        BeginResponse(wOpcode);
        return OnFail();
    }
}
