using System.Runtime.InteropServices;

namespace OpenVSRO.BSLib.DB;

// The ODBC parts of the table layer (DBTable.cs): SQLColumns for DescribeColumns and the C types
// the columns are fetched with.
internal static unsafe partial class Odbc
{
    public const short SQL_BIT = -7;
    public const short SQL_C_UTINYINT = -28;
    public const short SQL_C_ULONG = -18;
    public const short SQL_C_TYPE_TIMESTAMP = 93;

    [LibraryImport(Lib)]
    public static partial short SQLColumns(nint stmt, byte* catalogName, short catalogLength, byte* schemaName,
                                           short schemaLength, byte* tableName, short tableLength,
                                           byte* columnName, short columnLength);
}
