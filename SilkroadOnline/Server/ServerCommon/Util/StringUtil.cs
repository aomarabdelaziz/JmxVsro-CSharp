namespace OpenVSRO.ServerCommon.Util;

/// <summary>
/// String helpers of the server library (ServerCommon\StringUtil.cpp; 0x6c9300 .. 0x6c9580 in
/// SR_ShardManager). The white space is the set " \t\n" of the original (0x79a5b8): a carriage
/// return is not white space.
/// </summary>
public static class StringUtil
{
    private static readonly char[] s_whiteSpace = [' ', '\t', '\n'];

    /// <summary>String_TrimLeft (0x6c9300): the text without the leading spaces, tabs and line feeds.</summary>
    public static string TrimLeft(string text) => text.TrimStart(s_whiteSpace);

    /// <summary>String_TrimRight (0x6c93b0): the text without the trailing spaces, tabs and line feeds.</summary>
    public static string TrimRight(string text) => text.TrimEnd(s_whiteSpace);

    /// <summary>String_Trim (0x6c9460): both ends.</summary>
    public static string Trim(string text) => TrimRight(TrimLeft(text));

    /// <summary>
    /// String_Split (0x6c9580): appends the trimmed tokens of <paramref name="text"/> between the
    /// characters of <paramref name="delims"/> to <paramref name="tokens"/>. Runs of delimiters
    /// give no empty tokens; a token of white space only gives an empty string (it is trimmed
    /// after the split).
    /// </summary>
    public static void Split(string text, string delims, List<string> tokens)
    {
        char[] delimChars = delims.ToCharArray();
        int nBegin = FindFirstNotOf(text, delimChars, 0);
        int nEnd = nBegin < 0 ? -1 : text.IndexOfAny(delimChars, nBegin);
        while (nEnd >= 0 || nBegin >= 0)
        {
            string token = nEnd < 0 ? text[nBegin..] : text[nBegin..nEnd];
            tokens.Add(Trim(token));
            if (nEnd < 0)
                break;
            nBegin = FindFirstNotOf(text, delimChars, nEnd);
            nEnd = nBegin < 0 ? -1 : text.IndexOfAny(delimChars, nBegin);
        }
    }

    // std::string::find_first_not_of: -1 for none (npos).
    private static int FindFirstNotOf(string text, char[] set, int nStart)
    {
        for (int i = nStart; i < text.Length; ++i)
        {
            if (Array.IndexOf(set, text[i]) < 0)
                return i;
        }
        return -1;
    }
}
