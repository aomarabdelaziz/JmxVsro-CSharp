using System.Globalization;
using System.Text;
using OpenVSRO.BSNet;

namespace OpenVSRO.BSLib.DB;

/// <summary>
/// The printf subset of the table layer's SQL templates: %d, %u, %I64d, %f, %s and %%. The
/// templates and their arguments are those of the C++ (the formats DBColType_GetSqlFormatSpec
/// gives the columns), so the text is the one StringCchPrintfA / _vsnprintf_s write.
/// </summary>
public static class SqlFormat
{
    /// <summary>DB_STATEMENT_SIZE: the SQL text buffers of the table code (3 KB).</summary>
    public const int StatementSize = 0xC00;

    /// <summary>
    /// Formats the template. Integer arguments may be any integer type (%d takes the low 32 bits
    /// signed, %u unsigned, %I64d all 64); %f takes a float or double; %s a string (null:
    /// "(null)"). A missing argument formats as 0 / "(null)".
    /// </summary>
    public static string Format(string template, IReadOnlyList<object?> args)
    {
        StringBuilder sb = new(template.Length + 32);
        int nArg = 0;
        for (int i = 0; i < template.Length; ++i)
        {
            char c = template[i];
            if (c != '%' || i + 1 >= template.Length)
            {
                sb.Append(c);
                continue;
            }
            char spec = template[i + 1];
            switch (spec)
            {
                case '%':
                    sb.Append('%');
                    ++i;
                    break;
                case 'd':
                    sb.Append(((int)ToInt64(Next(args, ref nArg))).ToString(CultureInfo.InvariantCulture));
                    ++i;
                    break;
                case 'u':
                    sb.Append(((uint)ToInt64(Next(args, ref nArg))).ToString(CultureInfo.InvariantCulture));
                    ++i;
                    break;
                case 'f':
                    sb.Append(ToDouble(Next(args, ref nArg)).ToString("F6", CultureInfo.InvariantCulture));
                    ++i;
                    break;
                case 's':
                    sb.Append(Next(args, ref nArg) is { } value ? Convert.ToString(value, CultureInfo.InvariantCulture) : "(null)");
                    ++i;
                    break;
                case 'I' when string.CompareOrdinal(template, i + 1, "I64d", 0, 4) == 0:
                    sb.Append(ToInt64(Next(args, ref nArg)).ToString(CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }

    /// <summary>
    /// Formats into a statement buffer of <see cref="StatementSize"/> bytes like StringCchPrintfA:
    /// false when the ANSI text does not fit with its terminator.
    /// </summary>
    public static bool TryFormatStatement(string template, IReadOnlyList<object?> args, out string text)
    {
        text = Format(template, args);
        if (Ansi.Encoding.GetByteCount(text) >= StatementSize)
        {
            text = string.Empty;
            return false;
        }
        return true;
    }

    private static object? Next(IReadOnlyList<object?> args, ref int nArg) => nArg < args.Count ? args[nArg++] : null;

    private static long ToInt64(object? value) => value switch
    {
        null => 0,
        byte b => b,
        sbyte sb => sb,
        short s => s,
        ushort us => us,
        int n => n,
        uint u => u,
        long l => l,
        ulong ul => (long)ul,
        bool f => f ? 1 : 0,
        float fl => (long)fl,
        double d => (long)d,
        Enum e => Convert.ToInt64(e, CultureInfo.InvariantCulture),
        _ => Convert.ToInt64(value, CultureInfo.InvariantCulture),
    };

    private static double ToDouble(object? value) => value switch
    {
        null => 0,
        float f => f,
        double d => d,
        _ => ToInt64(value),
    };

    /// <summary>
    /// Appends the printf arguments of one column value the way the original pushes them
    /// (CDBArgStack::PushColumn): integers by the described type, a float as double, a string,
    /// a timestamp as its six WORDs (year .. second).
    /// </summary>
    public static void AddColumnArgs(List<object?> args, DBColumnType type, in DBCell cell)
    {
        switch (type)
        {
            case DBColumnType.Byte:
                args.Add((uint)(byte)cell.Int);
                break;
            case DBColumnType.Short:
                args.Add((int)(short)cell.Int);
                break;
            case DBColumnType.Int:
                args.Add((int)cell.Int);
                break;
            case DBColumnType.Int64:
                args.Add(cell.Int);
                break;
            case DBColumnType.Float:
                args.Add((double)(float)cell.Real);
                break;
            case DBColumnType.String:
                args.Add(cell.Text ?? string.Empty);
                break;
            case DBColumnType.Timestamp:
                args.Add((int)(ushort)cell.Time.Year);
                args.Add((int)cell.Time.Month);
                args.Add((int)cell.Time.Day);
                args.Add((int)cell.Time.Hour);
                args.Add((int)cell.Time.Minute);
                args.Add((int)cell.Time.Second);
                break;
            default:
                // The original pushes the low DWORD of the member.
                args.Add((int)cell.Int);
                break;
        }
    }
}
