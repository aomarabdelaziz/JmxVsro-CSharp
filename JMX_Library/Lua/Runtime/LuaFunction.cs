using JmxVsro.Lua.Bytecode;

namespace JmxVsro.Lua;

/// <summary>
/// A host function the scripts call (Lua 5.1 <c>lua_CFunction</c>). It reads its arguments from
/// <paramref name="args"/>, pushes its results there and returns how many it pushed.
/// </summary>
public delegate int LuaHostFunction(LuaArgs args);

/// <summary>A Lua function value: a script closure or a host function.</summary>
public abstract class LuaFunction
{
    private protected LuaFunction()
    {
    }
}

/// <summary>A host function registered under a name (the name is the one error messages show).</summary>
public sealed class LuaHostFunctionValue : LuaFunction
{
    internal LuaHostFunctionValue(string name, LuaHostFunction body)
    {
        Name = name;
        Body = body;
    }

    public string Name { get; }
    internal LuaHostFunction Body { get; }
}

/// <summary>A script function with its upvalues (Lua 5.1 <c>LClosure</c>).</summary>
internal sealed class LuaClosure : LuaFunction
{
    public LuaClosure(LuaPrototype prototype, UpValue[] upvalues)
    {
        Prototype = prototype;
        UpValues = upvalues;
    }

    public LuaPrototype Prototype { get; }
    public UpValue[] UpValues { get; }
}

/// <summary>
/// A variable a closure captured (Lua 5.1 <c>UpVal</c>): open while the variable's register is
/// alive on the stack, closed (holding its own copy) after the register's function returned.
/// </summary>
internal sealed class UpValue
{
    private readonly LuaState _state;
    private LuaValue _closed;

    public UpValue(LuaState state, int index)
    {
        _state = state;
        Index = index;
    }

    /// <summary>The stack slot while open; -1 when closed.</summary>
    public int Index { get; private set; }
    public bool IsOpen => Index >= 0;

    public LuaValue Value
    {
        get => Index >= 0 ? _state.Stack[Index] : _closed;
        set
        {
            if (Index >= 0)
                _state.Stack[Index] = value;
            else
                _closed = value;
        }
    }

    public void Close()
    {
        _closed = _state.Stack[Index];
        Index = -1;
    }
}

/// <summary>
/// One global variable. The globals live in slots (not a script-visible table: without the
/// standard library the scripts have no <c>_G</c>), so each GETGLOBAL / SETGLOBAL constant
/// resolves its slot once and then reads it without a hash lookup.
/// </summary>
internal sealed class GlobalSlot
{
    public LuaValue Value;
}
