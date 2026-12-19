using System.Diagnostics;
using System.Runtime.InteropServices;

namespace OpenVSRO.BSLib.DB;

/// <summary>
/// Column type of the table layer (DBColumnInfo::nType, DBTYPE_* of Database.h). The value
/// decides the C type a column is fetched with and the printf format of its value in the
/// generated SQL text.
/// </summary>
public enum DBColumnType
{
    /// <summary>Not described (a declared column the table does not have): -1.</summary>
    Unknown = -1,
    /// <summary>SQL_BIT, SQL_TINYINT: "%u".</summary>
    Byte = 0,
    /// <summary>SQL_SMALLINT: "%d".</summary>
    Short = 1,
    /// <summary>SQL_INTEGER: "%d".</summary>
    Int = 2,
    /// <summary>SQL_BIGINT: "%I64d".</summary>
    Int64 = 3,
    /// <summary>SQL_REAL: "%f".</summary>
    Float = 4,
    /// <summary>SQL_FLOAT: no format and no C type (DescribeColumns rejects it).</summary>
    Double = 5,
    /// <summary>SQL_CHAR, SQL_VARCHAR, SQL_WVARCHAR: "'%s'".</summary>
    String = 6,
    /// <summary>SQL_TYPE_TIMESTAMP: "convert(datetime, '%d-%d-%d %d:%d:%d')".</summary>
    Timestamp = 7,
}

/// <summary>The type helpers of Database.cpp (DB_SqlTypeToColumnType and the others).</summary>
public static class DBColumnTypes
{
    /// <summary>DB_SqlTypeToColumnType (0x47b580): the column type of an ODBC SQL type, Unknown otherwise.</summary>
    public static DBColumnType FromSqlType(short nSqlType) => nSqlType switch
    {
        Odbc.SQL_WVARCHAR or Odbc.SQL_CHAR or Odbc.SQL_VARCHAR => DBColumnType.String,
        Odbc.SQL_BIT or Odbc.SQL_TINYINT => DBColumnType.Byte,
        Odbc.SQL_BIGINT => DBColumnType.Int64,
        Odbc.SQL_INTEGER => DBColumnType.Int,
        Odbc.SQL_SMALLINT => DBColumnType.Short,
        Odbc.SQL_FLOAT => DBColumnType.Double,
        Odbc.SQL_REAL => DBColumnType.Float,
        Odbc.SQL_TYPE_TIMESTAMP => DBColumnType.Timestamp,
        _ => DBColumnType.Unknown,
    };

    /// <summary>DBColType_GetSqlFormatSpec (0x4766f0): the printf format of a value, null for none.</summary>
    public static string? Format(DBColumnType type) => type switch
    {
        DBColumnType.Byte => "%u",
        DBColumnType.Short or DBColumnType.Int => "%d",
        DBColumnType.Int64 => "%I64d",
        DBColumnType.Float => "%f",
        DBColumnType.String => "'%s'",
        DBColumnType.Timestamp => "convert(datetime, '%d-%d-%d %d:%d:%d')",
        _ => null,
    };

    /// <summary>DBColType_GetAlignment (0x476750): the natural alignment of the C++ member.</summary>
    public static int Alignment(DBColumnType type) => type switch
    {
        DBColumnType.Byte => 1,
        DBColumnType.Short or DBColumnType.Timestamp => 2,
        DBColumnType.Int or DBColumnType.Float or DBColumnType.String => 4,
        DBColumnType.Int64 => 8,
        _ => -1,
    };

    /// <summary>DBColType_GetNativeSize (0x4767a0): the size of the C++ member (std::string: 28).</summary>
    public static int NativeSize(DBColumnType type) => type switch
    {
        DBColumnType.Byte => 1,
        DBColumnType.Short => 2,
        DBColumnType.Int or DBColumnType.Float => 4,
        DBColumnType.Int64 => 8,
        DBColumnType.String => 28,
        DBColumnType.Timestamp => 16,
        _ => -1,
    };

    /// <summary>DBType_ToSqlCType (0x47b520): the ODBC C type a column is fetched as; -1 for none.</summary>
    internal static short CType(DBColumnType type) => type switch
    {
        DBColumnType.Byte => Odbc.SQL_C_UTINYINT,
        DBColumnType.Short => Odbc.SQL_C_SSHORT,
        DBColumnType.Int => Odbc.SQL_C_SLONG,
        DBColumnType.Int64 => Odbc.SQL_C_SBIGINT,
        DBColumnType.Float => Odbc.SQL_C_FLOAT,
        DBColumnType.String => Odbc.SQL_C_CHAR,
        DBColumnType.Timestamp => Odbc.SQL_C_TYPE_TIMESTAMP,
        _ => -1,
    };
}

/// <summary>CDBTableInfo::m_dwFlags (DBTABLE_*): which statements are prepared and whether columns may change.</summary>
[Flags]
public enum DBTableFlags : uint
{
    /// <summary>No statement but SELECT / COUNT; the column setters assert.</summary>
    None = 0,
    /// <summary>DBTABLE_UPDATE: per-group "UPDATE ... SET" and the all-groups update; the setters store.</summary>
    Update = 0x01,
    /// <summary>DBTABLE_INSERT: the INSERT template.</summary>
    Insert = 0x02,
    /// <summary>DBTABLE_04: set by the reference tables (and many instance tables); no statement depends on it.</summary>
    Flag04 = 0x04,
    /// <summary>DBTABLE_DELETE: the DELETE template and <see cref="DBTable.DeleteByKey"/>.</summary>
    Delete = 0x10,
}

/// <summary>The fixed field groups of a table (keys of the group map); 2..63 are update groups.</summary>
public static class DBGroup
{
    /// <summary>DBGROUP_KEY: the key columns (WHERE clause, COUNT).</summary>
    public const int Key = 0;
    /// <summary>DBGROUP_ALL: the read-only group, and the target of the automatic description.</summary>
    public const int All = 1;
    /// <summary>The first update group (one dirty bit each, up to 63).</summary>
    public const int FirstUpdate = 2;
}

/// <summary>Helpers of <see cref="DBTimestamp"/> (TIMESTAMP_STRUCT) for the table layer.</summary>
public static class DBTimestamps
{
    /// <summary>A timestamp of the given parts, fraction 0.</summary>
    public static DBTimestamp Of(int nYear, int nMonth, int nDay, int nHour = 0, int nMinute = 0, int nSecond = 0) =>
        new((short)nYear, (ushort)nMonth, (ushort)nDay, (ushort)nHour, (ushort)nMinute, (ushort)nSecond, 0);

    /// <summary>The parts of a local time, fraction 0 (OpenMarket_ToTimestamp).</summary>
    public static DBTimestamp OfLocal(DateTime time) =>
        Of(time.Year, time.Month, time.Day, time.Hour, time.Minute, time.Second);

    /// <summary>
    /// Year .. second are equal (the inverse of InstanceRecord_TimeDiffers, sub_862DF0; the fraction
    /// is not compared). The column setters use it.
    /// </summary>
    public static bool SameSecond(this in DBTimestamp a, in DBTimestamp b) =>
        a.Year == b.Year && a.Month == b.Month && a.Day == b.Day && a.Hour == b.Hour && a.Minute == b.Minute &&
        a.Second == b.Second;
}

/// <summary>
/// One column value of a record. Integer columns of every width keep their value in
/// <see cref="Int"/> (byte zero-extended, the others sign-extended), floats in <see cref="Real"/>,
/// strings in <see cref="Text"/> and timestamps in <see cref="Time"/>.
/// </summary>
public struct DBCell
{
    /// <summary>The value of a Byte / Short / Int / Int64 column.</summary>
    public long Int;
    /// <summary>The value of a Float / Double column.</summary>
    public double Real;
    /// <summary>The value of a String column (null: empty).</summary>
    public string? Text;
    /// <summary>The value of a Timestamp column.</summary>
    public DBTimestamp Time;
}

/// <summary>
/// A declared column of a record description (DBRecordColumnDef of RecordT.h): name, field group,
/// the C++ member type and the size the original stores with the column (0: none).
/// </summary>
public sealed record DBColumnDef(string Name, int Group, DBColumnType Type, int Size = 0)
{
    /// <summary>A BYTE member.</summary>
    public static DBColumnDef Byte(string name, int group) => new(name, group, DBColumnType.Byte);
    /// <summary>A short / WORD member.</summary>
    public static DBColumnDef Short(string name, int group) => new(name, group, DBColumnType.Short);
    /// <summary>An int / DWORD member.</summary>
    public static DBColumnDef Int(string name, int group) => new(name, group, DBColumnType.Int);
    /// <summary>An __int64 member.</summary>
    public static DBColumnDef Int64(string name, int group) => new(name, group, DBColumnType.Int64);
    /// <summary>A float member.</summary>
    public static DBColumnDef Float(string name, int group) => new(name, group, DBColumnType.Float);
    /// <summary>A std::string member; nSize is the size the original declares (e.g. _Memo Message 1000).</summary>
    public static DBColumnDef String(string name, int group, int nSize = 0) => new(name, group, DBColumnType.String, nSize);
    /// <summary>A TIMESTAMP_STRUCT member.</summary>
    public static DBColumnDef Time(string name, int group) => new(name, group, DBColumnType.Timestamp);

    /// <summary>The name with the decimal index appended ("MagParam", 1 -> "MagParam1"), as the initializer builds it.</summary>
    public static string Indexed(string name, int nIndex) => nIndex > 0 ? name + nIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) : name;
}

/// <summary>
/// A column of a table description after <see cref="DBTableInfo.ApplyDescription"/> (DBColumnInfo,
/// 84 bytes in the original): the declared part plus what SQLColumns reported.
/// </summary>
public sealed class DBColumnInfo
{
    /// <summary>The column name.</summary>
    public string Name { get; internal set; } = string.Empty;
    /// <summary>The described column type (Unknown until described).</summary>
    public DBColumnType Type { get; internal set; } = DBColumnType.Unknown;
    /// <summary>The member type of the record (the declared type; the described one for automatic columns).</summary>
    public DBColumnType DeclaredType { get; internal set; } = DBColumnType.Unknown;
    /// <summary>The index of the value in the record (<see cref="DBRecord"/> cells).</summary>
    public int Index { get; internal set; }
    /// <summary>The field group of the column.</summary>
    public int Group { get; internal set; }
    /// <summary>BUFFER_LENGTH of SQLColumns: the fetch size; before the description the declared size.</summary>
    public int Size { get; internal set; }
    /// <summary>The sum of the sizes of the previous result columns.</summary>
    public int BufOffset { get; internal set; }
    /// <summary>NULLABLE.</summary>
    public bool Nullable { get; internal set; }
    /// <summary>ORDINAL_POSITION, 1-based; -1 until described.</summary>
    public int Ordinal { get; internal set; } = -1;
    /// <summary>TYPE_NAME contains "identity".</summary>
    public bool Identity { get; internal set; }
    /// <summary>The printf format of a value in SQL text ("" until described).</summary>
    public string Format { get; internal set; } = string.Empty;

    internal DBColumnInfo Clone() => (DBColumnInfo)MemberwiseClone();
}

/// <summary>One field group (DB_FIELD_GROUP): its columns and, for update groups, the prepared statement parts.</summary>
public sealed class DBFieldGroup
{
    /// <summary>"UPDATE t SET a=%d,b='%s' WHERE k=%d" (update groups only).</summary>
    public string Update { get; internal set; } = string.Empty;
    /// <summary>"a=%d,b='%s'" (update groups only).</summary>
    public string Set { get; internal set; } = string.Empty;
    /// <summary>The columns in declaration order.</summary>
    public List<DBColumnInfo> Columns { get; } = [];
}

/// <summary>One row of SQLColumns, the input of <see cref="DBTableInfo.ApplyDescription"/>.</summary>
/// <param name="Name">COLUMN_NAME.</param>
/// <param name="SqlType">DATA_TYPE (SQL_* type).</param>
/// <param name="TypeName">TYPE_NAME ("int identity", ...).</param>
/// <param name="BufferLength">BUFFER_LENGTH.</param>
/// <param name="Nullable">NULLABLE.</param>
/// <param name="Ordinal">ORDINAL_POSITION.</param>
public readonly record struct DBDescribedColumn(string Name, short SqlType, string TypeName, int BufferLength, bool Nullable, int Ordinal)
{
    /// <summary>
    /// The description a column of the given type would get from SQL Server (for tests and tools):
    /// BUFFER_LENGTH 1 / 2 / 4 / 8 / 4 / 16 and nSize for strings (17 when 0).
    /// </summary>
    public static DBDescribedColumn Of(string name, DBColumnType type, int nOrdinal, int nStringSize = 0, bool bIdentity = false)
    {
        (short nSql, string typeName, int nLength) = type switch
        {
            DBColumnType.Byte => (Odbc.SQL_TINYINT, "tinyint", 1),
            DBColumnType.Short => (Odbc.SQL_SMALLINT, "smallint", 2),
            DBColumnType.Int => (Odbc.SQL_INTEGER, "int", 4),
            DBColumnType.Int64 => (Odbc.SQL_BIGINT, "bigint", 8),
            DBColumnType.Float => (Odbc.SQL_REAL, "real", 4),
            DBColumnType.Double => (Odbc.SQL_FLOAT, "float", 8),
            DBColumnType.String => (Odbc.SQL_VARCHAR, "varchar", nStringSize > 0 ? nStringSize : 17),
            DBColumnType.Timestamp => (Odbc.SQL_TYPE_TIMESTAMP, "datetime", 16),
            _ => ((short)0, "unknown", 0),
        };
        return new DBDescribedColumn(name, nSql, bIdentity ? typeName + " identity" : typeName, nLength, false, nOrdinal);
    }
}

/// <summary>
/// The assert dialogs of the table layer (BSAssertDialog in Database.cpp). The text goes to
/// <see cref="Handler"/> when set, to the debugger output otherwise.
/// </summary>
public static class DBAssert
{
    /// <summary>Receives the text of a failed table layer assert.</summary>
    public static Action<string>? Handler { get; set; }

    /// <summary>Reports a failed assert.</summary>
    public static void Fail(string text)
    {
        Action<string>? handler = Handler;
        if (handler != null)
            handler(text);
        else
            Debug.WriteLine("BSLib DB assert: " + text);
    }
}
