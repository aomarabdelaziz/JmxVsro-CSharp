using System.Globalization;
using JmxVsro.GameServer.Util;
using JmxVsro.ServerCommon.Reference;

namespace JmxVsro.GameServer.Triggers;

/// <summary>
/// The text helpers of the triggers (GameTriggerCondition_2.cpp TriggerString_Equals, the C
/// runtime's atof / _atoi64 of the parameters).
/// </summary>
internal static class TriggerText
{
    /// <summary>
    /// TriggerString_Equals / TriggerScope_Equals / Util_StrCompareLocale:
    /// CompareStringA(LOCALE_USER_DEFAULT, 0, ...) == CSTR_EQUAL. Ordinal here (the texts are ASCII
    /// code names; the locale compare of the original differs only for non-ASCII text).
    /// </summary>
    public static bool Equals(string? a, string? b) => string.Equals(a ?? string.Empty, b ?? string.Empty, StringComparison.Ordinal);

    /// <summary>atol of the C runtime (32-bit): an out of range value gives LONG_MAX / LONG_MIN.</summary>
    public static int Atol(string? text)
    {
        TryAtoi64(text, out long n);
        return n > int.MaxValue ? int.MaxValue : n < int.MinValue ? int.MinValue : (int)n;
    }

    /// <summary>
    /// atof of the C runtime: the leading white space, then the longest prefix that reads as a
    /// decimal number (sign, digits, a point, an exponent); 0 without one.
    /// </summary>
    public static double Atof(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return 0.0;
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        int nStart = i;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
            ++i;
        int nDigits = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            ++i;
            ++nDigits;
        }
        if (i < text.Length && text[i] == '.')
        {
            ++i;
            while (i < text.Length && char.IsAsciiDigit(text[i]))
            {
                ++i;
                ++nDigits;
            }
        }
        if (nDigits == 0)
            return 0.0;
        int nEnd = i;
        if (i < text.Length && (text[i] == 'e' || text[i] == 'E'))
        {
            int j = i + 1;
            if (j < text.Length && (text[j] == '+' || text[j] == '-'))
                ++j;
            int nExpDigits = 0;
            while (j < text.Length && char.IsAsciiDigit(text[j]))
            {
                ++j;
                ++nExpDigits;
            }
            if (nExpDigits > 0)
                nEnd = j;
        }
        return double.TryParse(text.AsSpan(nStart, nEnd - nStart), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : 0.0;
    }

    /// <summary>
    /// _atoi64 with the errno test of CTriggerDataPrototype::GetParamInt64: false when the value
    /// is out of the 64-bit range (ERANGE). (The original does not clear errno before the call, so
    /// an earlier ERANGE of the thread could fail it too; the port tests only this call.)
    /// </summary>
    public static bool TryAtoi64(string? text, out long nValue)
    {
        nValue = 0;
        if (string.IsNullOrEmpty(text))
            return true;
        int i = 0;
        while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            ++i;
        bool bNegative = false;
        if (i < text.Length && (text[i] == '+' || text[i] == '-'))
        {
            bNegative = text[i] == '-';
            ++i;
        }
        Int128 value = 0;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            value = value * 10 + (text[i] - '0');
            if (value > (Int128)long.MaxValue + 1)
            {
                nValue = bNegative ? long.MinValue : long.MaxValue;
                return false;
            }
            ++i;
        }
        if (bNegative)
            value = -value;
        if (value > long.MaxValue || value < long.MinValue)
        {
            nValue = bNegative ? long.MinValue : long.MaxValue;
            return false;
        }
        nValue = (long)value;
        return true;
    }
}

/// <summary>
/// CGameTriggerParam (GameTriggerAction.cpp): one parameter of a condition or an action, a copy of
/// its _RefTriggerConditionParam / _RefTriggerActionParam row (sub_68FF30 / sub_6825B0).
/// </summary>
public sealed class GameTriggerParam
{
    /// <summary>The copy of a parameter row.</summary>
    public GameTriggerParam(RefKeyValueStrings row)
    {
        Name = row.ValueCodeName128;
        Value = row.Value;
        Type = row.Type;
    }

    /// <summary>The name (ValueCodeName128).</summary>
    public string Name { get; }
    /// <summary>The value text.</summary>
    public string Value { get; }
    /// <summary>The type: "INT32", "FLOAT32" or "STRING".</summary>
    public string Type { get; }

    /// <summary>sub_682670: atol of the value; false when the type is not "INT32".</summary>
    public bool GetInt(out int nValue)
    {
        nValue = 0;
        if (!TriggerText.Equals(Type, "INT32"))
            return false;
        nValue = TriggerText.Atol(Value);
        return true;
    }

    /// <summary>sub_6826E0: atof of the value as a float; false when the type is not "FLOAT32".</summary>
    public bool GetFloat(out float fValue)
    {
        fValue = 0f;
        if (!TriggerText.Equals(Type, "FLOAT32"))
            return false;
        fValue = (float)TriggerText.Atof(Value);
        return true;
    }

    /// <summary>sub_682750: the value; false when the type is not "STRING".</summary>
    public bool GetString(out string text)
    {
        text = string.Empty;
        if (!TriggerText.Equals(Type, "STRING"))
            return false;
        text = Value;
        return true;
    }

    /// <summary>
    /// sub_6922E0 / sub_685AE0 (LoadParams): the parameters of a group from the multimap of the
    /// reference data, by name; a second row of a name keeps the first one.
    /// </summary>
    internal static Dictionary<string, GameTriggerParam> Load(RefMultiMap<string, RefKeyValueStrings> rows, string group)
    {
        Dictionary<string, GameTriggerParam> map = new(StringComparer.Ordinal);
        foreach (RefKeyValueStrings row in rows[group])
            map.TryAdd(row.ValueCodeName128, new GameTriggerParam(row));
        return map;
    }
}

/// <summary>
/// CGameTriggerCommon (GameTriggerCommon.cpp): the common part of the events, conditions and
/// actions: the code and object names of the _RefTriggerCommon row and its four type bytes.
/// </summary>
public abstract class GameTriggerCommon
{
    /// <summary>+04 the code name of the common row.</summary>
    public string Name { get; private set; } = string.Empty;
    /// <summary>+20 the object name of the common row.</summary>
    public string ObjName { get; private set; } = string.Empty;
    /// <summary>+3C the four TID bytes read as a little-endian DWORD (the event type the event map is keyed by).</summary>
    public uint TypeKey { get; private set; }

    /// <summary>
    /// CGameTriggerCommon::vf02: the names and the type bytes of the row; null gives false, a TID
    /// above 0x100 asserts (false).
    /// </summary>
    protected bool SetFromRef(RefTriggerCommon? row)
    {
        if (row == null)
            return false;
        Name = row.CodeName128;
        ObjName = row.ObjName128;
        if ((ushort)row.TID1 <= 0x100 && (ushort)row.TID2 <= 0x100 && (ushort)row.TID3 <= 0x100 && (ushort)row.TID4 <= 0x100)
        {
            TypeKey = MakeType((byte)row.TID1, (byte)row.TID2, (byte)row.TID3, (byte)row.TID4);
            return true;
        }
        Diagnostics.AssertFail("CGameTriggerCommon::SetFromRef: TID above 0x100");
        return false;
    }

    /// <summary>The event type of four TID bytes (byte 0 the lowest).</summary>
    public static uint MakeType(byte tid1, byte tid2, byte tid3, byte tid4 = 0) =>
        (uint)(tid1 | (tid2 << 8) | (tid3 << 16) | (tid4 << 24));

    /// <summary>The first three type bytes of an event type are these.</summary>
    internal static bool IsType(uint dwType, byte tid1, byte tid2, byte tid3) =>
        (byte)dwType == tid1 && (byte)(dwType >> 8) == tid2 && (byte)(dwType >> 16) == tid3;
}

/// <summary>The event types of the triggers (the TID bytes 1-x-y of _RefTriggerCommon).</summary>
public static class GameTriggerEventTypes
{
    /// <summary>1-1-1 WORLD_CREATE: a layer was opened (the shard manager's 0x3C15 kind 1).</summary>
    public const uint WorldCreate = 0x10101;
    /// <summary>1-1-2 WORLD_ENTRANCE: a player entered the layer {world / layer, JID}.</summary>
    public const uint WorldEntrance = 0x20101;
    /// <summary>1-2-1 SELECT_TALK_WINDOW.</summary>
    public const uint SelectTalkWindow = 0x10201;
    /// <summary>1-3-1 POSITION_EVENTZONE {world / layer, DWORD, zone ID, BYTE in}.</summary>
    public const uint PositionEventZone = 0x10301;
    /// <summary>1-4-1 MONSTER_KILL {world / layer, killer JID, game ID, BYTE class}.</summary>
    public const uint MonsterKill = 0x10401;
    /// <summary>The type RunTriggerByCodeName runs the actions with (sub_5F9A20).</summary>
    public const uint RunByCodeName = 3;

    /// <summary>GameWorld_MakeKey: the world / layer DWORD (the world the low WORD).</summary>
    public static uint MakeWorldLayer(ushort wWorldID, ushort wLayerID) => (uint)(wWorldID | (wLayerID << 16));
}
