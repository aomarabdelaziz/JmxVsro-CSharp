using System.Globalization;
using JmxVsro.BSLib.DB;
using JmxVsro.ServerCommon.Db;

namespace JmxVsro.GameServer.Logging;

/// <summary>
/// A row for the log database (the _Log* records of AsyncQuery_LogWriter.cpp): its kind, which is
/// also the connection of the log session it is written on, and its statement.
/// </summary>
public abstract class LogEntry
{
    /// <summary>The longest statement (the 0xC00-character buffer of every MakeQuery).</summary>
    public const int MaxQueryLength = 0xC00 - 1;

    /// <summary>m_nKind: the kind of log, the connection of the log session.</summary>
    public abstract int Kind { get; }

    /// <summary>MakeQuery: the statement (cut to <see cref="MaxQueryLength"/>, as the original's buffer cuts it).</summary>
    public abstract string MakeQuery();

    /// <summary>FormatLogQuery: the text, cut to the buffer (the original asserts and uses the cut text).</summary>
    protected static string Cut(string text)
    {
        if (text.Length <= MaxQueryLength)
            return text;
        Util.Diagnostics.AssertFail("FormatLogQuery: statement too long");
        return text[..MaxQueryLength];
    }
}

/// <summary>A character log row (_LogChar, kind 0): {CALL _ADDLOGCHAR (CharID, operation, data 1, data 2, 'pos', 'desc')}.</summary>
public sealed class CharLogEntry : LogEntry
{
    /// <inheritdoc/>
    public override int Kind => 0;
    /// <summary>m_dwCharID.</summary>
    public uint CharID { get; set; }
    /// <summary>m_byOperation (<see cref="CharLogOperation"/>).</summary>
    public byte Operation { get; set; }
    /// <summary>m_dwData1.</summary>
    public uint Data1 { get; set; }
    /// <summary>m_dwData2.</summary>
    public uint Data2 { get; set; }
    /// <summary>m_strPos: the place ("area(0xregion) (x, z)") of the operations that log one.</summary>
    public string Position { get; set; } = string.Empty;
    /// <summary>m_strDesc.</summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>_LogChar::MakeQuery: the values as the original's "%d,%u,%d,%d,'%s','%s'" print them (the texts as they are).</summary>
    public override string MakeQuery() => Cut(string.Create(CultureInfo.InvariantCulture,
        $"{{CALL _ADDLOGCHAR ({unchecked((int)CharID)},{Operation},{unchecked((int)Data1)},{unchecked((int)Data2)},'{Position}','{Description}')}}"));
}

/// <summary>
/// An item log row (_LogItem, kind 1, 0x80 bytes): {CALL _ADDLOGITEM (CharID, RefItemID, serial,
/// Data, storage, operation, from, to, 'pos', 'desc', gold)}. The fields after the statement's
/// values are the inputs CLogBuilder::FillItemLog reads.
/// </summary>
public sealed class ItemLogEntry : LogEntry
{
    /// <inheritdoc/>
    public override int Kind => 1;
    /// <summary>m_dwCharID (+08): 0 makes AQ_LogWriter::InitItem fail.</summary>
    public uint CharID { get; set; }
    /// <summary>m_dwRefItemID (+0C).</summary>
    public uint RefItemID { get; set; }
    /// <summary>m_dwSerialLow / m_dwSerialHigh (+10): the item serial.</summary>
    public long Serial { get; set; }
    /// <summary>m_dwData (+18).</summary>
    public uint Data { get; set; }
    /// <summary>m_abyStorageOpFromTo[0] (+1C): the storage of the slots (0 inventory, 2 COS, 3 chest, 4 guild chest, 5 avatar, 6 linked; 0xFF none).</summary>
    public byte Storage { get; set; }
    /// <summary>m_abyStorageOpFromTo[1] (+1D): the log operation.</summary>
    public byte Operation { get; set; }
    /// <summary>m_abyStorageOpFromTo[2] (+1E): the source slot.</summary>
    public byte From { get; set; }
    /// <summary>m_abyStorageOpFromTo[3] (+1F): the destination slot.</summary>
    public byte To { get; set; }
    /// <summary>m_dwGoldLow / m_dwGoldHigh (+20).</summary>
    public long Gold { get; set; }
    /// <summary>m_strPos (+28).</summary>
    public string Position { get; set; } = string.Empty;
    /// <summary>m_strDesc (+44).</summary>
    public string Description { get; set; } = string.Empty;
    /// <summary>m_dwOwnerCharID (+60).</summary>
    public uint OwnerCharID { get; set; }
    /// <summary>m_dw64 (+64): the count of the update (sign-extended).</summary>
    public int Dw64 { get; set; }
    /// <summary>m_n68 (+68): the first cost of the update.</summary>
    public long N68 { get; set; }
    /// <summary>m_n70 (+70): Params[4..5] of the update.</summary>
    public long N70 { get; set; }
    /// <summary>m_dw78 (+78): 0xFF after Reset; By08 of the update.</summary>
    public uint Dw78 { get; set; } = 0xFF;
    /// <summary>
    /// The storage operation of the update LogStorageUpdate logs (0xFF for LogItem): the original
    /// carries the update itself in m_dwData for FillItemLog (case 32 reads its operation); not written.
    /// </summary>
    public byte UpdateOperation { get; set; } = 0xFF;

    /// <summary>_LogItem::MakeQuery (0x43a590): "%d,%d,%I64d,%d, %u,%u,%u,%u, '%s','%s', %I64d".</summary>
    public override string MakeQuery() => Cut(string.Create(CultureInfo.InvariantCulture,
        $"{{CALL _ADDLOGITEM ({unchecked((int)CharID)},{unchecked((int)RefItemID)},{Serial},{unchecked((int)Data)}, {Storage},{Operation},{From},{To}, '{Position}','{Description}', {Gold})}}"));
}

/// <summary>The character log operations of the login (the other operations are constants of their features).</summary>
public static class CharLogOperation
{
    /// <summary>The player entered the world (CGame::EnterWorld): the gold as text and the place.</summary>
    public const byte EnterWorld = 9;
    /// <summary>The gold as text (no place).</summary>
    public const byte Gold = 11;
}

/// <summary>The statements of the log database (the log session of the shard DB); tests answer them from memory.</summary>
public interface ILogQueries
{
    /// <summary>CDatabase::ExecDirectWithReturnValue on the log session, connection <paramref name="nConnection"/>, with a return value: the ODBC result.</summary>
    int Execute(int nConnection, string sql);
}

/// <summary>The log session of the shard DB (m_pLogSession, 7 connections).</summary>
public sealed class LogDbQueries(ShardDb db) : ILogQueries
{
    /// <inheritdoc/>
    public int Execute(int nConnection, string sql) =>
        Database.ExecDirectWithReturnValue(db.LogSession, nConnection, sql, true, false, out _);
}
