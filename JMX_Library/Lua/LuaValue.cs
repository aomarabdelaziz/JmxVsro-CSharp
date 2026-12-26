using System.Runtime.CompilerServices;

namespace JmxVsro.Lua;

/// <summary>The type of a <see cref="LuaValue"/> (Lua 5.1 <c>LUA_T*</c>, without userdata and threads).</summary>
public enum LuaType : byte
{
    Nil,
    Boolean,
    Number,
    String,
    Table,
    Function,
}

/// <summary>
/// One Lua value (Lua 5.1 <c>TValue</c>): nil, a boolean, a number (double), a string, a table or
/// a function. 16 bytes and no allocation for nil, booleans and numbers: the reference slot holds
/// a type marker for those and the object itself for the others.
/// </summary>
/// <remarks>
/// Lua strings are byte strings. Here each <see cref="char"/> of a string holds one byte of the
/// script (Latin-1, a lossless 1:1 mapping), so comparisons and lengths stay byte-wise. A host that
/// needs the text in a code page gets the bytes back with <c>Encoding.Latin1.GetBytes</c>.
/// </remarks>
public readonly struct LuaValue : IEquatable<LuaValue>
{
    private static readonly object NumberTag = new();
    private static readonly object TrueTag = new();
    private static readonly object FalseTag = new();

    private readonly object? _ref;
    private readonly double _number;

    private LuaValue(object? reference, double number)
    {
        _ref = reference;
        _number = number;
    }

    public static readonly LuaValue Nil = default;
    public static readonly LuaValue True = new(TrueTag, 0);
    public static readonly LuaValue False = new(FalseTag, 0);

    public static LuaValue FromNumber(double value) => new(NumberTag, value);
    public static LuaValue FromBoolean(bool value) => value ? True : False;
    public static LuaValue FromString(string value) => new(value ?? throw new ArgumentNullException(nameof(value)), 0);
    public static LuaValue FromTable(LuaTable value) => new(value ?? throw new ArgumentNullException(nameof(value)), 0);
    public static LuaValue FromFunction(LuaFunction value) => new(value ?? throw new ArgumentNullException(nameof(value)), 0);

    public static implicit operator LuaValue(double value) => FromNumber(value);
    public static implicit operator LuaValue(bool value) => FromBoolean(value);
    public static implicit operator LuaValue(string? value) => value is null ? Nil : FromString(value);

    public LuaType Type => _ref switch
    {
        null => LuaType.Nil,
        string => LuaType.String,
        LuaTable => LuaType.Table,
        LuaFunction => LuaType.Function,
        _ when ReferenceEquals(_ref, NumberTag) => LuaType.Number,
        _ => LuaType.Boolean,
    };

    public bool IsNil => _ref is null;
    public bool IsNumber
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => ReferenceEquals(_ref, NumberTag);
    }
    public bool IsString => _ref is string;
    public bool IsTable => _ref is LuaTable;
    public bool IsFunction => _ref is LuaFunction;

    /// <summary>false for nil and false, true for everything else (<c>l_isfalse</c> negated).</summary>
    public bool IsTruthy
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _ref is not null && !ReferenceEquals(_ref, FalseTag);
    }

    /// <summary>The number; 0 when the value is not a number (no string conversion).</summary>
    public double Number => _number;
    public string? String => _ref as string;
    public LuaTable? Table => _ref as LuaTable;
    public LuaFunction? Function => _ref as LuaFunction;

    /// <summary>The type name the error messages use (<c>luaT_typenames</c>).</summary>
    public string TypeName => TypeNameOf(Type);

    public static string TypeNameOf(LuaType type) => type switch
    {
        LuaType.Nil => "nil",
        LuaType.Boolean => "boolean",
        LuaType.Number => "number",
        LuaType.String => "string",
        LuaType.Table => "table",
        _ => "function",
    };

    /// <summary>
    /// The number of the value with Lua's string coercion (<c>luaV_tonumber</c>): a number, or a
    /// string that reads as one.
    /// </summary>
    public bool TryGetNumber(out double value)
    {
        if (IsNumber)
        {
            value = _number;
            return true;
        }
        if (_ref is string text)
            return LuaNumber.TryParse(text, out value);
        value = 0;
        return false;
    }

    /// <summary>Raw equality (<c>luaO_rawequalObj</c>): numbers by value, strings by content, the rest by identity.</summary>
    public bool Equals(LuaValue other)
    {
        if (IsNumber)
            return other.IsNumber && _number == other._number;
        if (_ref is string text)
            return other._ref is string otherText && string.Equals(text, otherText, StringComparison.Ordinal);
        return ReferenceEquals(_ref, other._ref);
    }

    public override bool Equals(object? obj) => obj is LuaValue other && Equals(other);

    public override int GetHashCode()
    {
        if (IsNumber)
            return _number == 0 ? 0 : _number.GetHashCode(); // -0 and +0 are the same key
        return _ref switch
        {
            null => 0,
            string text => text.GetHashCode(),
            _ => RuntimeHelpers.GetHashCode(_ref),
        };
    }

    public static bool operator ==(LuaValue left, LuaValue right) => left.Equals(right);
    public static bool operator !=(LuaValue left, LuaValue right) => !left.Equals(right);

    /// <summary>The text Lua's <c>tostring</c> gives for numbers and strings; the type name for the rest.</summary>
    public override string ToString() => _ref switch
    {
        null => "nil",
        string text => text,
        _ when IsNumber => LuaNumber.ToText(_number),
        _ when ReferenceEquals(_ref, TrueTag) => "true",
        _ when ReferenceEquals(_ref, FalseTag) => "false",
        _ => TypeName,
    };
}
