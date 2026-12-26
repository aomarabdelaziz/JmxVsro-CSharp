using System.Runtime.CompilerServices;
using JmxVsro.Lua.Bytecode;

namespace JmxVsro.Lua;

// The value stack, calls and upvalues (ldo.c / lfunc.c). Each script call is a recursive
// Execute; the registers of a call are a window of the one stack array, addressed by index
// (the array can grow during a call, so no reference into it is kept across a call).
public sealed partial class LuaState
{
    private const int MinHostStack = 20;        // LUA_MINSTACK: free slots a host function gets
    private const int MaxScriptCallDepth = 20000; // LUAI_MAXCALLS
    private const int MaxHostCallDepth = 200;     // LUAI_MAXCCALLS: nested protected calls
    private const int MaxStackSize = 1_000_000;

    internal LuaValue[] Stack = new LuaValue[256];

    /// <summary>The first free slot: the end of the arguments of a host call, or of a multi-result.</summary>
    private int _top;
    private int _used;          // high-water mark of the slots written since the outermost call began
    private int _scriptDepth;
    private int _hostDepth;
    private readonly List<UpValue> _openUpValues = [];

    private bool ProtectedCall(LuaValue function, ReadOnlySpan<LuaValue> args, string? globalName)
    {
        int func = _top;
        int scriptDepth = _scriptDepth;
        if (++_hostDepth > MaxHostCallDepth)
        {
            _hostDepth--;
            LastError = "C stack overflow";
            return false;
        }
        try
        {
            if (!function.IsFunction)
            {
                // What the chunk "Name()" raises (luaG_typeerror for OP_CALL on a global).
                LastError = globalName is null
                    ? $"attempt to call a {function.TypeName} value"
                    : $"{ChunkId(StringChunkName)}:1: attempt to call global '{globalName}' (a {function.TypeName} value)";
                return false;
            }
            EnsureStack(func + 1 + args.Length + MinHostStack);
            Stack[func] = function;
            args.CopyTo(Stack.AsSpan(func + 1));
            _top = func + 1 + args.Length;
            Call(func, args.Length, 0);
            return true;
        }
        catch (LuaRuntimeException e)
        {
            LastError = e.Message;
            return false;
        }
        catch (InsufficientExecutionStackException)
        {
            LastError = "stack overflow";
            return false;
        }
        finally
        {
            CloseUpValues(func);
            _hostDepth--;
            _scriptDepth = scriptDepth;
            // Drop the references the call left on the stack, so the GC can collect them. The
            // slots above `func` are free in a calling frame too (a call is always made from the
            // top of the caller's live registers); only the outermost call lowers the mark, as
            // a calling frame still writes up to its own end without asking again.
            if (_used > func)
                Array.Clear(Stack, func, _used - func);
            if (_hostDepth == 0)
                _used = 0;
            _top = func;
        }
    }

    /// <summary>
    /// Calls the function in <c>Stack[func]</c> with the <paramref name="argCount"/> values after
    /// it (<c>luaD_call</c>). Its results replace the function and the arguments from
    /// <c>Stack[func]</c> on; <paramref name="wanted"/> ≥ 0 pads or cuts them to that count, -1
    /// keeps them all. Returns the number of results placed. The caller made sure it is a function.
    /// </summary>
    private int Call(int func, int argCount, int wanted)
    {
        int count;
        LuaFunction? function = Stack[func].Function;
        if (function is LuaClosure closure)
        {
            if (++_scriptDepth > MaxScriptCallDepth)
                throw new LuaRuntimeException("stack overflow");
            RuntimeHelpers.EnsureSufficientExecutionStack();
            count = Execute(closure, func, argCount);
            _scriptDepth--;
        }
        else
        {
            var host = (LuaHostFunctionValue)function!;
            _top = func + 1 + argCount;
            EnsureStack(_top + MinHostStack);
            int pushed = host.Body(new LuaArgs(this, func + 1, argCount, host.Name));
            count = Math.Clamp(pushed, 0, _top - func - 1);
            Array.Copy(Stack, _top - count, Stack, func, count);
        }

        if (wanted >= 0)
        {
            if (count < wanted)
            {
                EnsureStack(func + wanted);
                Array.Fill(Stack, LuaValue.Nil, func + count, wanted - count);
            }
            count = wanted;
        }
        return count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void EnsureStack(int size)
    {
        if (size > _used)
        {
            _used = size;
            if (size > Stack.Length)
                GrowStack(size);
        }
    }

    private void GrowStack(int size)
    {
        if (size > MaxStackSize)
            throw new LuaRuntimeException("stack overflow");
        Array.Resize(ref Stack, Math.Min(MaxStackSize, Math.Max(size, Stack.Length * 2)));
    }

    /// <summary>The value a host function pushes as a result (<c>lua_push*</c>).</summary>
    internal void Push(LuaValue value)
    {
        EnsureStack(_top + 1);
        Stack[_top++] = value;
    }

    // luaF_findupval: the open upvalue of a stack slot, made when there is none.
    private UpValue FindUpValue(int index)
    {
        foreach (UpValue open in _openUpValues)
        {
            if (open.Index == index)
                return open;
        }
        var upvalue = new UpValue(this, index);
        _openUpValues.Add(upvalue);
        return upvalue;
    }

    // luaF_close: the upvalues of the slots from `level` on take their own copy of the value.
    private void CloseUpValues(int level)
    {
        for (int i = _openUpValues.Count - 1; i >= 0; i--)
        {
            UpValue upvalue = _openUpValues[i];
            if (upvalue.Index >= level)
            {
                upvalue.Close();
                _openUpValues.RemoveAt(i);
            }
        }
    }
}
