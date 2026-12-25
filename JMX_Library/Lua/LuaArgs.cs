namespace JmxVsro.Lua;

/// <summary>
/// The arguments of a host function call and the place its results go (the C API a
/// <c>lua_CFunction</c> uses: <c>luaL_opt*</c>, <c>luaL_check*</c>, <c>lua_push*</c>).
/// Arguments are numbered from 1. Valid only during the call.
/// </summary>
public readonly struct LuaArgs
{
    private readonly LuaState _state;
    private readonly int _base;

    internal LuaArgs(LuaState state, int @base, int count, string functionName)
    {
        _state = state;
        _base = @base;
        Count = count;
        FunctionName = functionName;
    }

    /// <summary>The number of arguments the script passed.</summary>
    public int Count { get; }

    /// <summary>The name the function was registered under (the one argument errors show).</summary>
    public string FunctionName { get; }

    /// <summary>The state the call runs in: a host function may call back into it.</summary>
    public LuaState State => _state;

    /// <summary>Argument <paramref name="n"/>; nil when the script passed fewer.</summary>
    public LuaValue this[int n] => n >= 1 && n <= Count ? _state.Stack[_base + n - 1] : LuaValue.Nil;

    /// <summary>
    /// The number argument, <paramref name="defaultValue"/> when it is missing or nil
    /// (<c>luaL_optnumber</c>; sub_976C90 <c>CScriptState::OptNumber</c>). A string that reads as a
    /// number is converted; anything else raises "number expected".
    /// </summary>
    public double OptNumber(int n, double defaultValue = 0)
    {
        LuaValue value = this[n];
        return value.IsNil ? defaultValue : CheckNumber(n);
    }

    /// <summary>The number argument; raises "number expected" otherwise (<c>luaL_checknumber</c>).</summary>
    public double CheckNumber(int n)
    {
        LuaValue value = this[n];
        if (value.IsNumber)
            return value.Number;
        if (value.TryGetNumber(out double number))
            return number;
        throw TypeError(n, "number");
    }

    /// <summary>
    /// The string argument, null when it is missing or nil (<c>luaL_optlstring</c> with a NULL
    /// default; sub_976C40 <c>CScriptState::OptString</c>). A number is converted (in place, as
    /// <c>lua_tolstring</c> does); anything else raises "string expected".
    /// </summary>
    public string? OptString(int n)
    {
        LuaValue value = this[n];
        return value.IsNil ? null : CheckString(n);
    }

    /// <summary>The string argument; raises "string expected" otherwise (<c>luaL_checklstring</c>).</summary>
    public string CheckString(int n)
    {
        LuaValue value = this[n];
        if (value.String is string text)
            return text;
        if (value.IsNumber)
        {
            text = value.ToString();
            _state.Stack[_base + n - 1] = text;
            return text;
        }
        throw TypeError(n, "string");
    }

    /// <summary>Pushes a result (<c>lua_pushnumber</c> etc.; sub_976CC0 <c>CScriptState::PushNumber</c>).</summary>
    public void Push(LuaValue value) => _state.Push(value);

    /// <summary>
    /// A script error raised by the host function (<c>luaL_error</c>): <c>throw args.Error(..)</c>.
    /// The message gets no position (the raising function is a host function).
    /// </summary>
    public LuaRuntimeException Error(string message) => new(message);

    // luaL_typerror → luaL_argerror: "bad argument #n to 'name' (number expected, got nil)".
    private LuaRuntimeException TypeError(int n, string expected)
    {
        string got = n > Count ? "no value" : this[n].TypeName;
        return new LuaRuntimeException($"bad argument #{n} to '{FunctionName}' ({expected} expected, got {got})");
    }
}
