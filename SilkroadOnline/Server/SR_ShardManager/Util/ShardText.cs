using OpenVSRO.BSNet;

namespace OpenVSRO.ShardManager.Util;

/// <summary>The string helpers of the shard manager (MainProcess.cpp, ShardData.cpp).</summary>
public static class ShardText
{
    /// <summary>
    /// Util_StrContainsAtSign (0x40bed0): the name contains '@' (the mark of a shard integration
    /// rename). The original walks the MBCS string with CharNextA, so a trail byte 0x40 does not
    /// count; the decoded string has no such bytes.
    /// </summary>
    public static bool ContainsAtSign(string text) => text.Contains('@');

    /// <summary>CompareNoCase / Util_StrCmpNoCase (0x41c0b0): equal ignoring the case.</summary>
    public static bool EqualsNoCase(string? a, string? b) => Ansi.EqualsNoCase(a, b);

    /// <summary>The length of the text in ANSI bytes (lstrlenA).</summary>
    public static int AnsiLength(string? text) => string.IsNullOrEmpty(text) ? 0 : Ansi.Encoding.GetByteCount(text);

    /// <summary>
    /// CompareStringA(0x400, 0, ...) == CSTR_EQUAL of CUser::FindCharacterByName: an exact
    /// (case-sensitive) comparison.
    /// </summary>
    public static bool NamesEqual(string a, string b) => string.Equals(a, b, StringComparison.Ordinal);
}
