using JmxVsro.Lua.Bytecode;
using static JmxVsro.Lua.Bytecode.Instruction;

namespace JmxVsro.Lua;

// The script error messages (ldebug.c): "chunk:line: attempt to call global 'X' (a nil value)".
// The text matters: the event scripts' loader logs it ("%s - Failed Run Script. Error:%s").
public sealed partial class LuaState
{
    // Lua 5.1 lopcodes.c: whether an instruction writes register A (testAMode).
    private static ReadOnlySpan<bool> WritesA =>
    [
        true, true, true, true, true, true, true, false, false, false,  // MOVE .. SETTABLE
        true, true, true, true, true, true, true, true, true, true,     // NEWTABLE .. NOT
        true, true, false, false, false, false, true, true, true, true, // LEN .. TAILCALL
        false, true, true, false, false, false, true, true,             // RETURN .. VARARG
    ];

    /// <summary>luaG_runerror: the message behind the chunk and line of the instruction (line 0 in a stripped chunk).</summary>
    private static LuaRuntimeException RuntimeError(LuaPrototype p, int pc, string message) =>
        new($"{ChunkId(p.Source)}:{Math.Max(0, p.GetLine(pc))}: {message}");

    /// <summary>
    /// luaG_typeerror: "attempt to {operation} {kind} '{name}' (a {type} value)" when the value
    /// is a register whose origin is known, else "attempt to {operation} a {type} value".
    /// </summary>
    private static LuaRuntimeException TypeError(LuaPrototype p, int pc, int register, LuaValue value, string operation)
    {
        string name = "?";
        string? kind = register >= 0 ? GetObjectName(p, pc, register, out name) : null;
        return RuntimeError(p, pc, kind is not null
            ? $"attempt to {operation} {kind} '{name}' (a {value.TypeName} value)"
            : $"attempt to {operation} a {value.TypeName} value");
    }

    /// <summary>luaG_aritherror: names the second operand when the first one is a number.</summary>
    private static LuaRuntimeException ArithError(LuaPrototype p, int pc, LuaValue x, int rkX, LuaValue y, int rkY)
    {
        bool firstIsNumber = x.TryGetNumber(out _);
        LuaValue bad = firstIsNumber ? y : x;
        int rk = firstIsNumber ? rkY : rkX;
        return TypeError(p, pc, IsConstant(rk) ? -1 : rk, bad, "perform arithmetic on");
    }

    /// <summary>luaG_ordererror.</summary>
    private static LuaRuntimeException OrderError(LuaPrototype p, int pc, LuaValue x, LuaValue y) =>
        RuntimeError(p, pc, x.Type == y.Type
            ? $"attempt to compare two {x.TypeName} values"
            : $"attempt to compare {x.TypeName} with {y.TypeName}");

    /// <summary>
    /// getobjname: what register <paramref name="register"/> holds at <paramref name="pc"/>:
    /// "local", "global", "field", "upvalue" or "method" with its name, or null.
    /// </summary>
    private static string? GetObjectName(LuaPrototype p, int pc, int register, out string name)
    {
        while (true)
        {
            string? local = p.GetLocalName(register, pc);
            if (local is not null)
            {
                name = local;
                return "local";
            }

            uint i = FindLastWriter(p, pc, register);
            switch (Op(i))
            {
                case OpCode.GetGlobal:
                    name = p.Constants[Bx(i)].String ?? "?";
                    return "global";
                case OpCode.Move when B(i) < A(i):
                    register = B(i); // the value came from a lower register: name that one
                    continue;
                case OpCode.GetTable:
                    name = ConstantName(p, C(i));
                    return "field";
                case OpCode.GetUpval:
                    name = B(i) < p.UpvalueNames.Length ? p.UpvalueNames[B(i)] : "?";
                    return "upvalue";
                case OpCode.Self:
                    name = ConstantName(p, C(i));
                    return "method";
                default:
                    name = "?";
                    return null;
            }
        }
    }

    private static string ConstantName(LuaPrototype p, int rk) =>
        IsConstant(rk) && p.Constants[rk & 0xFF].String is string text ? text : "?";

    /// <summary>
    /// symbexec: the last instruction before <paramref name="lastPc"/> that changed the register,
    /// following the forward jumps that stay before <paramref name="lastPc"/>; the final RETURN
    /// (a neutral instruction) when none did.
    /// </summary>
    private static uint FindLastWriter(LuaPrototype p, int lastPc, int register)
    {
        uint[] code = p.Code;
        int last = code.Length - 1;
        for (int pc = 0; pc < lastPc && pc < code.Length; pc++)
        {
            uint i = code[pc];
            OpCode op = Op(i);
            int a = A(i);
            if ((int)op < WritesA.Length && WritesA[(int)op] && a == register)
                last = pc;
            switch (op)
            {
                case OpCode.LoadNil:
                    if (a <= register && register <= B(i))
                        last = pc;
                    break;
                case OpCode.Self:
                    if (register == a + 1)
                        last = pc;
                    break;
                case OpCode.TForLoop:
                case OpCode.Call:
                case OpCode.TailCall:
                    if (register >= a)
                        last = pc;
                    break;
                case OpCode.ForLoop:
                case OpCode.ForPrep:
                case OpCode.Jmp:
                    {
                        int dest = pc + 1 + SBx(i);
                        if (pc < dest && dest <= lastPc)
                            pc += SBx(i);
                        break;
                    }
                case OpCode.SetList:
                    if (C(i) == 0)
                        pc++;
                    break;
                case OpCode.Closure:
                    if (Bx(i) < p.Functions.Length)
                        pc += p.Functions[Bx(i)].UpvalueCount;
                    break;
            }
        }
        return code[last];
    }
}
