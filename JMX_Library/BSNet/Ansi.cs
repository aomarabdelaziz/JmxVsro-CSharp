using System.Globalization;
using System.Text;

namespace OpenVSRO.BSNet;

// The originals are ANSI programs: every string on the wire, in the packed records and in
// Server.cfg is in the system code page. This is that encoding.
public static class Ansi
{
    public static readonly Encoding Encoding = CreateEncoding();

    private static Encoding CreateEncoding()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int nCodePage = CultureInfo.CurrentCulture.TextInfo.ANSICodePage;
        try
        {
            return Encoding.GetEncoding(nCodePage);
        }
        catch (Exception)
        {
            return Encoding.Latin1;
        }
    }

    // A fixed char array of a packed record: the text up to the first NUL.
    public static string GetFixedString(ReadOnlySpan<byte> field)
    {
        int nEnd = field.IndexOf((byte)0);
        if (nEnd >= 0)
            field = field[..nEnd];
        return Encoding.GetString(field);
    }

    // Writes the text into a fixed char array, cut to leave room for the terminator; the rest
    // of the field is zeroed.
    public static void SetFixedString(Span<byte> field, string? text)
    {
        field.Clear();
        if (string.IsNullOrEmpty(text) || field.Length == 0)
            return;
        byte[] bytes = Encoding.GetBytes(text);
        int nCopy = Math.Min(bytes.Length, field.Length - 1);
        bytes.AsSpan(0, nCopy).CopyTo(field);
    }

    // StringToLowerMbcs (BSLib IFile.cpp): only 'A'..'Z' are lowered. The originals keep DBCS
    // bytes unchanged; on a decoded string that is every character outside ASCII.
    public static string ToLowerAscii(string text)
    {
        return string.Create(text.Length, text, static (span, src) =>
        {
            for (int i = 0; i < src.Length; ++i)
            {
                char c = src[i];
                span[i] = c >= 'A' && c <= 'Z' ? (char)(c + ('a' - 'A')) : c;
            }
        });
    }

    // CompareStringA(NORM_IGNORECASE) == CSTR_EQUAL, the comparison the framework inlines.
    public static bool EqualsNoCase(string? a, string? b)
    {
        return string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Keys equal after <see cref="ToLowerAscii"/> (only 'A'..'Z' fold): the lookups of the
    /// originals' lower-cased maps, without a lower-case copy per lookup.
    /// </summary>
    public static readonly IEqualityComparer<string> AsciiIgnoreCase = new AsciiIgnoreCaseComparer();

    private sealed class AsciiIgnoreCaseComparer : IEqualityComparer<string>
    {
        private static char Fold(char c) => c >= 'A' && c <= 'Z' ? (char)(c + ('a' - 'A')) : c;

        public bool Equals(string? x, string? y)
        {
            if (ReferenceEquals(x, y))
                return true;
            if (x == null || y == null || x.Length != y.Length)
                return false;
            for (int i = 0; i < x.Length; ++i)
            {
                if (Fold(x[i]) != Fold(y[i]))
                    return false;
            }
            return true;
        }

        public int GetHashCode(string text)
        {
            HashCode hash = new();
            foreach (char c in text)
                hash.Add(Fold(c));
            return hash.ToHashCode();
        }
    }
}
