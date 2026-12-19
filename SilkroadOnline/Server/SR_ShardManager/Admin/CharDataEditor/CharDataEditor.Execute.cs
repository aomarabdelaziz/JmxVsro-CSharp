using System.Buffers.Binary;
using OpenVSRO.BSLib.DB;
using OpenVSRO.ShardManager.Protocol;

namespace OpenVSRO.ShardManager.Admin;

/// <summary>
/// The statement, the SMC log and the follow-up work of CCharDataEditor: Execute (0x48bc80),
/// OnQueryRow (0x48c070), GetEditTypeDesc (0x48b930), BuildSMCLog (0x48bb10) and BuildReply
/// (0x48bec0).
/// </summary>
public sealed partial class CharDataEditor
{
    /// <summary>The row of an item creation: {int error or slot, QWORD item ID, QWORD serial}.</summary>
    public const int AddItemRowSize = 20;

    /// <summary>The codes of the edit types (table 0x48baac); null: empty.</summary>
    private static readonly string?[] s_editTypes =
    [
        "MCP",  // 0 position
        "MCN",  // 1 character rename
        "DEC",  // 2 character deletion
        "MCS",  // 3 stats
        "MCG",  // 4 guild
        null,   // 5
        "MCK",  // 6 PK data
        "MCO",  // 7 trade job
        null,   // 8
        "MII",  // 9 item edits
        "MCI",  // 10
        "MGI",  // 11
        null,   // 12 timed job deletion
        "MGN",  // 13 guild member nickname
        "MCO",  // 14 trade job nickname
        "MTC",  // 15 training camp edit
        "DTC",  // 16 training camp deletion
        "MCM",  // 17 camp member edit
        "DCM",  // 18 camp member deletion
        "MAI",  // 19 item edit
        "MCC",  // 20 collection book
    ];

    /// <summary>The item operation suffixes (<see cref="ItemOp"/> 1 .. 4).</summary>
    private static readonly string[] s_itemOps = ["_D", "_A", "_M", "_G"];

    /// <summary>
    /// CCharDataEditor::Execute (0x48bc80): the statement (connection 5) with a row of 20 bytes for
    /// an item creation, else the int result; a failed statement or no row is result 7. Then the
    /// reply ends with 0 and the SMC log statement (<see cref="BuildSMCLog"/>) runs on the log DB
    /// (connection 2, no return value; its result is not checked).
    /// </summary>
    public override bool Execute()
    {
        int nRowSize = ItemOp == 2 ? AddItemRowSize : 4;
        if (RunStatement(Connection, nRowSize) < 0 || NoRow)
        {
            Result = AdminQueryResults.NoRow;
            return false;
        }
        OnStatementDone();
        if (LogQuery.Length != 0)
            Database.ExecDirectWithReturnValue(Services.Db.LogSession, LogConnection, LogQuery, false, false, out _);
        return true;
    }

    /// <summary>The part of <see cref="Execute"/> after a statement with a row: the reply ends with 0, the log statement is built into <see cref="LogQuery"/>.</summary>
    public void OnStatementDone()
    {
        Reply!.WriteByte(0);
        LogQuery = BuildSMCLog(EditDesc, this, DefaultDescription);
    }

    /// <summary>
    /// CCharDataEditor::OnQueryRow (0x48c070): an item creation (operation 2) reads {int error
    /// or slot, QWORD item ID, QWORD serial}: the slot, item ID and serial are kept and the
    /// description gets "(ID : .., SN : .., SlotTo : ..)", or "(Add Item Failed (ErrCode:..)!!)"
    /// for a negative error. Every row goes to the reply as {1, row}.
    /// </summary>
    public override bool OnQueryRow(ReadOnlySpan<byte> row)
    {
        if (ItemOp == 2)
        {
            int nError = BinaryPrimitives.ReadInt32LittleEndian(row);
            string text;
            if (nError >= 0)
            {
                Slot = (byte)nError;
                ItemID = BinaryPrimitives.ReadUInt64LittleEndian(row[4..]);
                Serial = BinaryPrimitives.ReadUInt64LittleEndian(row[0xC..]);
                text = $"(ID : {(long)ItemID}, SN : {(long)Serial}, SlotTo : {Slot})";
            }
            else
            {
                text = $"(Add Item Failed (ErrCode:{nError})!!)";
            }
            if (!Fits(text, 0xFF))
            {
                Diagnostics.AssertFail("CCharDataEditor::OnQueryRow: StringCchPrintfA failed");
                return false;
            }
            Message += text;
        }
        Reply!.WriteByte(1);
        Reply.Write(row);
        return true;
    }

    /// <summary>
    /// CCharDataEditor::GetEditTypeDesc (0x48b930): the log code of the edit type ("MCP", "MCN",
    /// ...; empty for the others) and of the item operation ("_D", "_A", "_M", "_G"), kept in
    /// <see cref="EditType"/>.
    /// </summary>
    public string GetEditTypeDesc()
    {
        string type = QueryType < s_editTypes.Length ? s_editTypes[QueryType] ?? string.Empty : string.Empty;
        if (ItemOp >= 1 && ItemOp <= 4)
            type += s_itemOps[ItemOp - 1];
        EditType = type;
        return type;
    }

    /// <summary>
    /// BuildSMCLog (0x48bb10): the _ADDLOGCHAR (character edits) or _ADDLOGITEM (item edits 9,
    /// 10, 11, 19) statement of an edit (0x80 characters); edit types 5, 8 and above 20 return
    /// <paramref name="output"/> unchanged. A statement that does not fit logs "BuildSMCLog() :
    /// failed to make string!" and is empty (the original executes the cut one, which fails).
    /// </summary>
    public static string BuildSMCLog(string desc, CharDataEditor editor, string output)
    {
        string text;
        switch (editor.QueryType)
        {
            case 0: case 1: case 2: case 3: case 4: case 6: case 7: case 12: case 13: case 14:
            case 15: case 16: case 17: case 18: case 20:
                text = $"{{CALL _ADDLOGCHAR (0,199,0,0,'{editor.GetEditTypeDesc()}','{desc}')}}";
                break;
            case 9: case 10: case 11: case 19:
                text = $"{{CALL _ADDLOGITEM (0,{(int)editor.RefItemID},{(long)editor.Serial},{(int)editor.RequestID}, " +
                       $"0,99,255,{editor.Slot}, '{editor.GetEditTypeDesc()}','{desc}', 0)}}";
                break;
            default:
                return output;
        }
        if (Fits(text, 0x80))
            return text;
        Log.Printf(LogFlags.Fatal, $"BuildSMCLog() : failed to make string! [query_target: {editor.QueryType}, desc: {desc}]");
        return string.Empty;
    }

    /// <summary>
    /// CCharDataEditor::BuildReply (0x48bec0): a character rename (1) relays 0x6210 {shard, JID,
    /// new name, old name} to the GlobalManager (the web DB keeps the names; not sent: "Failed To
    /// Change Character Name of WebDB" FatalToFile) and reloads the guilds, as the guild edits (2,
    /// 4, 13) do ("Guild Information Reloaded!!!"); the training camp edits (15 .. 18) reload the
    /// camps ("TrainingCamp Information Reloaded!!!"). Always true.
    /// </summary>
    public override bool BuildReply()
    {
        byte byType = QueryType;
        if (byType == 1)
        {
            bool bSent = false;
            if (Services.HasMain)
            {
                Msg msg = BuildWebDbRename(ShardMainProcess.ShardID, Jid, NewName, OldName);
                bSent = Services.Main.RelayMsgToBody(msg, ShardMainProcess.GlobalManagerID, 0, 0, 0);
            }
            if (!bSent)
                Log.Printf(LogFlags.FatalToFile, $"Failed To Change Character Name of WebDB[JID: {(int)Jid}, Old: {OldName}, New: {NewName}]");
        }
        else if (byType != 4 && byType != 2 && byType != 13)
        {
            if (byType is 15 or 16 or 17 or 18 && Services.TrainingCamps.Reload())
                Log.Printf(LogFlags.Notify, "TrainingCamp Information Reloaded!!!");
            return true;
        }

        if (Services.Guilds.Reset())
            Log.Printf(LogFlags.Notify, "Guild Information Reloaded!!!");
        return true;
    }

    /// <summary>The 0x6210 of a character rename to the GlobalManager: {WORD shard, DWORD JID, new name, old name}.</summary>
    public static Msg BuildWebDbRename(ushort wShardID, uint dwJID, string newName, string oldName) =>
        new Msg(ShardOpcodes.CharRenameReq).WriteUInt16(wShardID).WriteUInt32(dwJID).WriteString(newName).WriteString(oldName);
}
