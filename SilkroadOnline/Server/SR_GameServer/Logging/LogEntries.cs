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

/// <summary>The operations of the character log the port writes (the other ones come with their callers).</summary>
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
