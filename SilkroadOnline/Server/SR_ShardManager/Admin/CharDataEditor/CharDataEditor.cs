namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// CCharDataEditor (CharDataEditor.cpp; vftable 0x78ac5c, 0x120 bytes): mode 1 of
/// AQ_CharDataEditor, the changes of character data. The request reader (0x4883e0) fills the
/// edit fields, the statement, the console description and the arguments of the SMC log
/// (CharDataEditor.Requests.cs, .Items.cs); Execute runs the statement and writes the
/// _ADDLOGCHAR / _ADDLOGITEM line, BuildReply tells the GlobalManager about a rename and reloads
/// the guilds or training camps (CharDataEditor.Execute.cs).
/// </summary>
public sealed partial class CharDataEditor : BaseCharDataEditor
{
    /// <summary>The connection of the statement (AQ_DBQuery::Setup).</summary>
    public const int Connection = 5;
    /// <summary>The connection of the log statement on the log DB.</summary>
    public const int LogConnection = 2;
    /// <summary>The description that stays when the request fails (and the default of the log statement).</summary>
    public const string DefaultDescription = "No Log. Some Error was Occurred";

    /// <summary>CCharDataEditor (0x488180).</summary>
    public CharDataEditor(ShardServices services) : base(services)
    {
    }

    /// <summary>+64 m_byItemOp: the item / timed job operation (1 delete, 2 add, 3 edit, 4 gold); 0xFF none.</summary>
    public byte ItemOp { get; set; } = 0xFF;
    /// <summary>+68 m_dwRefItemID: the item of an item edit (_ADDLOGITEM).</summary>
    public uint RefItemID { get; set; }
    /// <summary>+70 m_qwItemID.</summary>
    public ulong ItemID { get; set; }
    /// <summary>+78 m_qwSerial.</summary>
    public ulong Serial { get; set; }
    /// <summary>+80 m_bySlot; 0xFF none.</summary>
    public byte Slot { get; set; } = 0xFF;
    /// <summary>+88 m_dwJID: the account of a character rename.</summary>
    public uint Jid { get; set; }
    /// <summary>+8C m_dw8C: the second DWORD of a rename request (unused).</summary>
    public uint RenameParam { get; set; }
    /// <summary>+90 m_strOldName: the name before a character rename.</summary>
    public string OldName { get; set; } = string.Empty;
    /// <summary>+AC m_strNewName.</summary>
    public string NewName { get; set; } = string.Empty;
    /// <summary>+C8 m_strEditType: the log code of the edit (<see cref="GetEditTypeDesc"/>).</summary>
    public string EditType { get; private set; } = string.Empty;
    /// <summary>+E4 m_strLogQuery: the _ADDLOGCHAR / _ADDLOGITEM statement.</summary>
    public string LogQuery { get; set; } = string.Empty;
    /// <summary>+100 m_strEditDesc: the arguments of the edit for the SMC log.</summary>
    public string EditDesc { get; set; } = string.Empty;

    /// <summary>CCharDataEditor::Reset (0x48bbf0): every field back to its start value, the reply released.</summary>
    public override void Reset()
    {
        Result = 0xFF;
        QueryType = 0xFF;
        ItemOp = 0xFF;
        Query = string.Empty;
        FreeReply();
        Jid = 0;
        RenameParam = 0;
        OldName = string.Empty;
        NewName = string.Empty;
        LogQuery = string.Empty;
        EditDesc = string.Empty;
        ItemID = 0;
        Serial = 0;
        RefItemID = 0;
        Slot = 0xFF;
    }

    /// <summary>
    /// CDE_TEXT: the three texts of an edit request: the statement (0xC00 characters), the console
    /// description (0xFF, "No Log. Some Error was Occurred" until set) and the arguments of the
    /// edit for the SMC log (0x80, empty). A text that does not fit throws (invalid message).
    /// </summary>
    public sealed class EditText
    {
        /// <summary>szQuery.</summary>
        public string Query { get; private set; } = string.Empty;
        /// <summary>szDesc.</summary>
        public string Desc { get; private set; } = DefaultDescription;
        /// <summary>szLog.</summary>
        public string Log { get; private set; } = string.Empty;

        /// <summary>The statement (0xC00 characters).</summary>
        public void SetQuery(string text) => Query = Fit(text, 0xC00);
        /// <summary>The description (0xFF characters; <paramref name="nCch"/> 0x80 for the timed job deletion).</summary>
        public void SetDesc(string text, int nCch = 0xFF) => Desc = Fit(text, nCch);
        /// <summary>The SMC log arguments (0x80 characters).</summary>
        public void SetLog(string text) => Log = Fit(text, 0x80);
    }

    /// <summary>
    /// CCharDataEditor::ReadRequest (0x4883e0): {BYTE edit type, fields of the type} through the
    /// reader of the type (jump table 0x48b8d8); on success the statement, the description and
    /// the log arguments. A type without a reader (5, 8, above 20), a short message or a text that
    /// does not fit logs "CharDataEdit Request Message is invalid!!" (result 5); a failed check
    /// fails without a result, or with 14 (in game) / 15 (game servers running).
    /// </summary>
    public override bool ReadRequest(Msg msg, uint dwRequestID, string op)
    {
        RequestID = dwRequestID;
        Operator = op;
        EditText text = new();
        try
        {
            AllocReply();
            QueryType = msg.ReadByte();
            Func<Msg, EditText, bool>? reader = GetReader(QueryType);
            if (reader == null)
                return OnInvalidRequest();
            if (!reader(msg, text))
                return false;
            Query = text.Query;
            Message = text.Desc;
            EditDesc = text.Log;
            return true;
        }
        catch (Exception e) when (e is MsgReadException or FormatOverflowException)
        {
            // CCharDataEditor::vf01 catch block (0x48b889)
            return OnInvalidRequest();
        }
    }

    /// <summary>s_apfnEditReader (jump table 0x48b8d8): the reader of an edit type; null for 5, 8 and above 20.</summary>
    private Func<Msg, EditText, bool>? GetReader(byte byType) => byType switch
    {
        0 => ReadCharPosition,
        1 => ReadCharRename,
        2 => ReadCharDelete,
        3 => ReadCharStat,
        4 => ReadGuild,
        6 => ReadCharPK,
        7 => ReadTrijob,
        9 or 10 or 11 or 19 => ReadItemEdit,
        12 => ReadTimedJob,
        13 => ReadGuildNick,
        14 => ReadTrijobNick,
        15 => ReadTrainingCamp,
        16 => ReadTrainingCampDelete,
        17 => ReadTrainingCampMember,
        18 => ReadTrainingCampMemberDelete,
        20 => ReadCollectionBook,
        _ => null,
    };
}
