using System.Runtime.InteropServices;

namespace OpenVSRO.BSLib.DB;

// The ODBC 3 API of odbc32.dll (ANSI entry points, as the originals call them). Lengths are
// SQLLEN / SQLULEN, pointer-sized on 64-bit.
internal static unsafe partial class Odbc
{
    private const string Lib = "odbc32.dll";

    public const short SQL_SUCCESS = 0;
    public const short SQL_SUCCESS_WITH_INFO = 1;
    public const short SQL_NO_DATA = 100;
    public const short SQL_ERROR = -1;
    public const short SQL_INVALID_HANDLE = -2;

    public const short SQL_HANDLE_ENV = 1;
    public const short SQL_HANDLE_DBC = 2;
    public const short SQL_HANDLE_STMT = 3;

    public const int SQL_ATTR_ODBC_VERSION = 200;
    public const int SQL_OV_ODBC3 = 3;
    public const int SQL_IS_INTEGER = -6;
    public const int SQL_ATTR_AUTOCOMMIT = 102;
    public const int SQL_AUTOCOMMIT_OFF = 0;
    public const int SQL_AUTOCOMMIT_ON = 1;
    public const int SQL_NTS = -3;
    public const ushort SQL_DRIVER_NOPROMPT = 0;
    public const ushort SQL_CLOSE = 0;
    public const short SQL_COMMIT = 0;
    public const short SQL_ROLLBACK = 1;
    public const nint SQL_NULL_DATA = -1;
    public const short SQL_NULLABLE = 1;

    // SQL data types
    public const short SQL_CHAR = 1;
    public const short SQL_INTEGER = 4;
    public const short SQL_SMALLINT = 5;
    public const short SQL_FLOAT = 6;
    public const short SQL_REAL = 7;
    public const short SQL_DOUBLE = 8;
    public const short SQL_TIMESTAMP = 11;      // also SQL_C_TIMESTAMP
    public const short SQL_VARCHAR = 12;
    public const short SQL_TYPE_DATE = 91;
    public const short SQL_TYPE_TIME = 92;
    public const short SQL_TYPE_TIMESTAMP = 93;
    public const short SQL_LONGVARCHAR = -1;
    public const short SQL_BIGINT = -5;
    public const short SQL_TINYINT = -6;
    public const short SQL_WCHAR = -8;
    public const short SQL_WVARCHAR = -9;
    public const short SQL_WLONGVARCHAR = -10;

    // C data types
    public const short SQL_C_CHAR = 1;
    public const short SQL_C_FLOAT = 7;
    public const short SQL_C_DOUBLE = 8;
    public const short SQL_C_BINARY = -2;
    public const short SQL_C_TINYINT = -6;
    public const short SQL_C_SSHORT = -15;
    public const short SQL_C_SLONG = -16;
    public const short SQL_C_SBIGINT = -25;

    public static bool Succeeded(short nRet) => (nRet & ~1) == 0;

    [LibraryImport(Lib)]
    public static partial short SQLAllocHandle(short handleType, nint inputHandle, out nint outputHandle);

    [LibraryImport(Lib)]
    public static partial short SQLFreeHandle(short handleType, nint handle);

    [LibraryImport(Lib)]
    public static partial short SQLSetEnvAttr(nint env, int attribute, nint value, int stringLength);

    [LibraryImport(Lib)]
    public static partial short SQLSetConnectAttr(nint dbc, int attribute, nint value, int stringLength);

    [LibraryImport(Lib)]
    public static partial short SQLDriverConnect(nint dbc, nint hwnd, byte* inConnection, short cbIn,
                                                 byte* outConnection, short cbOutMax, out short cbOut,
                                                 ushort driverCompletion);

    [LibraryImport(Lib)]
    public static partial short SQLDisconnect(nint dbc);

    [LibraryImport(Lib)]
    public static partial short SQLEndTran(short handleType, nint handle, short completionType);

    [LibraryImport(Lib)]
    public static partial short SQLExecDirect(nint stmt, byte* text, int textLength);

    [LibraryImport(Lib)]
    public static partial short SQLFetch(nint stmt);

    [LibraryImport(Lib)]
    public static partial short SQLMoreResults(nint stmt);

    [LibraryImport(Lib)]
    public static partial short SQLNumResultCols(nint stmt, out short columnCount);

    [LibraryImport(Lib)]
    public static partial short SQLDescribeCol(nint stmt, ushort column, byte* name, short bufferLength,
                                               short* nameLength, out short dataType, out nuint columnSize,
                                               short* decimalDigits, out short nullable);

    [LibraryImport(Lib)]
    public static partial short SQLGetData(nint stmt, ushort column, short targetType, void* target,
                                           nint bufferLength, out nint strLenOrInd);

    [LibraryImport(Lib)]
    public static partial short SQLBindParameter(nint stmt, ushort parameter, short ioType, short valueType,
                                                 short parameterType, nuint columnSize, short decimalDigits,
                                                 void* parameterValue, nint bufferLength, nint* strLenOrInd);

    [LibraryImport(Lib)]
    public static partial short SQLFreeStmt(nint stmt, ushort option);

    [LibraryImport(Lib)]
    public static partial short SQLGetDiagRec(short handleType, nint handle, short record, byte* state,
                                              out int nativeError, byte* message, short bufferLength,
                                              out short textLength);
}
