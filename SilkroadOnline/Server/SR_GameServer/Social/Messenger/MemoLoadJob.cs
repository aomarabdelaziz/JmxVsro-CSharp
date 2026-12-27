using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Db;
using JmxVsro.ServerCommon.Records;

namespace JmxVsro.GameServer.Social.Messenger;

/// <summary>
/// AQ_CharDataLoader of the target CHAR_DATA_LOAD_MEMO (3; AsyncQuery_CharDataLoader.cpp, job type
/// 0): the memos of a character whose messenger logs in (CMessenger::Load). The _Memo rows are read
/// on the first overlap task; the messenger takes them on the main task.
/// </summary>
/// <remarks>The original keeps the job in a class pool; the port makes a job per load.</remarks>
public sealed class MemoLoadJob(Game game) : OverlapJobLocal
{
    /// <summary>+m_dwJID: the account.</summary>
    public uint JID { get; private set; }
    /// <summary>+m_dwCharID: the character.</summary>
    public uint CharID { get; private set; }
    /// <summary>+m_listMemo: the loaded memos.</summary>
    public List<InstanceMemo?> Records { get; } = [];

    /// <summary>
    /// AQ_CharDataLoader::Init (sub_43D140, target 3): the JID and the CharID (both asserted); the
    /// job is owned by the main task.
    /// </summary>
    public void Init(uint dwJID, uint dwCharID)
    {
        if (dwJID == 0 || dwCharID == 0)
            Diagnostics.AssertFail("AQ_CharDataLoader::Init: JID / CharID 0");
        Init(game.Services.HasMain ? game.Services.Main.MainTask : null);
        AcquireId();
        JID = dwJID;
        CharID = dwCharID;
        Records.Clear();
    }

    /// <inheritdoc/>
    public override bool Prepare() => true;

    /// <summary>
    /// AQ_CharDataLoader::Execute, CHAR_DATA_LOAD_MEMO: false without a CharID; "WHERE CharID = %d"
    /// on the memo table (0x15). A missing table or a failed select asserts and fails (the rows
    /// read go back to the table).
    /// </summary>
    public override bool Execute()
    {
        if (CharID == 0)
            return false;
        string clause = string.Create(CultureInfo.InvariantCulture, $"WHERE CharID = {unchecked((int)CharID)}");
        if (game.Services.Queries.HasTable(ShardTableSlot.Memo))
        {
            Records.Clear();
            game.CountQuery();
            List<InstanceMemo> rows = [];
            if (game.Services.Queries.SelectWhere(ShardTableSlot.Memo, clause, rows))
            {
                Records.AddRange(rows);
                return true;
            }
            FreeRecords(rows);
        }
        Diagnostics.AssertFail("AQ_CharDataLoader::Execute: memo load");
        return false;
    }

    /// <summary>
    /// AQ_CharDataLoader::OnComplete (memo target): nothing without memos; the messenger of the JID
    /// takes them (<see cref="Messenger.TakeMemos"/>) and tells the player of the unread ones;
    /// without a messenger (or a null row) the rows go back to the memo table.
    /// </summary>
    public override bool OnComplete()
    {
        if (Records.Count == 0)
            return true;
        if (game.Messengers.FindMessenger(JID, false) is { } messenger && messenger.TakeMemos(Records))
        {
            messenger.NotifyUnreadMemos();
            return true;
        }
        FreeRecords(Records);
        return true;
    }

    /// <summary>
    /// AQ_CharDataLoader::OnFail (memo target): "Load Messenger Memo Loading Failed!! JID[%d]
    /// CHARID[%d]"; the player gets no answer.
    /// </summary>
    public override bool OnFail()
    {
        Diagnostics.Log(LogFlags.Warning, $"Load Messenger Memo Loading Failed!! JID[{unchecked((int)JID)}] CHARID[{unchecked((int)CharID)}]");
        return true;
    }

    // CDBObjectList_DetachAndClear on the memo table.
    private static void FreeRecords<T>(List<T> records) where T : DBRecord?
    {
        foreach (T record in records)
            record?.Owner?.FreeRecord(record);
        records.Clear();
    }
}
