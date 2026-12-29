using System.Diagnostics;
using System.Text;
using JmxVsro.Lua;

namespace JmxVsro.Tests;

/// <summary>
/// The managed Lua 5.1 host (JMX_Library\Lua): values, tables, the call syntax of DoString,
/// hand-assembled chunks for the instructions and error messages, and the game's compiled
/// scripts (read-only, local data).
/// </summary>
internal static class LuaTests
{
    private const string ScriptRoot = @"D:\Silkroad\VSRO_TestIn\Script\VIETNAM";

    public static void ValuesAndTables()
    {
        Check(LuaNumber.ToText(100) == "100", "100");
        Check(LuaNumber.ToText(0.1) == "0.1", "0.1");
        Check(LuaNumber.ToText(1e14) == "1e+14", "1e14: " + LuaNumber.ToText(1e14));
        Check(LuaNumber.ToText(123456789012.5) == "123456789012.5", "fraction");
        Check(LuaNumber.ToText(-0.0) == "-0", "-0");
        Check(LuaNumber.ToText(1.0 / 3) == "0.33333333333333", "1/3: " + LuaNumber.ToText(1.0 / 3));
        Check(LuaNumber.TryParse(" 0x10 ", out double hex) && hex == 16, "hex");
        Check(LuaNumber.TryParse("1e5", out double exp) && exp == 1e5, "exponent");
        Check(!LuaNumber.TryParse("inf", out _) && !LuaNumber.TryParse("abc", out _) && !LuaNumber.TryParse("", out _), "no number");

        Check(LuaValue.FromNumber(0) == LuaValue.FromNumber(-0.0), "zero keys");
        Check(LuaValue.FromString("a") == LuaValue.FromString(new string('a', 1)), "string equality");
        Check(!LuaValue.False.IsTruthy && !LuaValue.Nil.IsTruthy && LuaValue.FromNumber(0).IsTruthy, "truthiness");

        var table = new LuaTable();
        table[2] = "b";
        Check(table.Length == 0, "hole before 1");
        table[1] = "a";
        Check(table.Length == 2 && table[2].String == "b", "migrated from the hash part");
        table[2] = LuaValue.Nil;
        Check(table.Length == 1, "trailing nil trimmed");
        table["k"] = 5;
        table[1.5] = true;
        Check(table["k"].Number == 5 && table[1.5].IsTruthy && table[3].IsNil, "hash keys");
    }

    public static void CallSyntax()
    {
        var state = new LuaState();
        var seen = new List<string>();
        state.Register("F", args =>
        {
            var line = new StringBuilder();
            for (int n = 1; n <= args.Count; n++)
                line.Append(args[n].Type).Append(':').Append(args[n]).Append(' ');
            seen.Add(line.ToString().TrimEnd(' '));
            return 0;
        });

        Check(state.DoString("F(1,-2.5,\"a\\\"b\",'c',nil,true, 0x1F ,\"\\65\\n\")"), "call ran: " + state.LastError);
        Check(seen[^1] == "Number:1 Number:-2.5 String:a\"b String:c Nil:nil Boolean:true Number:31 String:A\n", "arguments: " + seen[^1]);
        Check(state.DoString("  F() ; "), "empty call");
        Check(!state.DoString("x = 1") && state.LastError!.StartsWith("[string \"?\"]:1: unsupported", StringComparison.Ordinal), "assignment refused");
        Check(!state.DoString("end()"), "keyword refused");
        Check(!state.DoString("F(1"), "unfinished call refused");
        Check(!state.DoString("NoSuch(1)") && state.LastError == "[string \"?\"]:1: attempt to call global 'NoSuch' (a nil value)",
            "missing global: " + state.LastError);
    }

    public static void Instructions()
    {
        // local t = {} for i = 1, 3 do t[i] = i * 2 end RESULT = #t .. ":" .. t[3]
        var loop = new ChunkBuilder("=loop", maxStack: 8)
            .K(1.0).K(3.0).K(2.0).K("RESULT").K(":")
            .Abc(Op.NewTable, 0, 0, 0)
            .ABx(Op.LoadK, 1, 0).ABx(Op.LoadK, 2, 1).ABx(Op.LoadK, 3, 0)
            .AsBx(Op.ForPrep, 1, 2)
            .Abc(Op.Mul, 5, 4, Rk(2))
            .Abc(Op.SetTable, 0, 4, 5)
            .AsBx(Op.ForLoop, 1, -3)
            .Abc(Op.Len, 1, 0, 0)
            .ABx(Op.LoadK, 2, 4)
            .Abc(Op.GetTable, 3, 0, Rk(1))
            .Abc(Op.Concat, 1, 1, 3)
            .ABx(Op.SetGlobal, 1, 3)
            .Abc(Op.Return, 0, 1, 0);
        var state = new LuaState();
        Check(state.DoBuffer(loop.Build(), "=loop"), "loop ran: " + state.LastError);
        Check(state.GetGlobal("RESULT").String == "3:6", "loop result: " + state.GetGlobal("RESULT"));

        // local n = 10 function inc(...) n = n + ...; LAST = n end
        var inc = new ChunkBuilder("=inc", maxStack: 3, isVararg: true, upvalues: 1)
            .K("LAST")
            .Abc(Op.GetUpval, 0, 0, 0)
            .Abc(Op.VarArg, 1, 2, 0)
            .Abc(Op.Add, 0, 0, 1)
            .Abc(Op.SetUpval, 0, 0, 0)
            .ABx(Op.SetGlobal, 0, 0)
            .Abc(Op.Return, 0, 1, 0);
        var counter = new ChunkBuilder("=counter", maxStack: 2)
            .K(10.0).K("inc")
            .ABx(Op.LoadK, 0, 0)
            .ABx(Op.Closure, 1, 0).Abc(Op.Move, 0, 0, 0)
            .ABx(Op.SetGlobal, 1, 1)
            .Abc(Op.Return, 0, 1, 0)
            .Function(inc);
        Check(state.DoBuffer(counter.Build(), "=counter"), "counter ran: " + state.LastError);
        Check(state.Call("inc", 5) && state.GetGlobal("LAST").Number == 15, "closed upvalue +5");
        Check(state.Call("inc", 1, 99) && state.GetGlobal("LAST").Number == 16, "closed upvalue +1 (extra vararg ignored)");

        // OUT = Host(7, "x")   with a host function reading both and returning one number
        state.Register("Host", args =>
        {
            double number = args.OptNumber(1, -1);
            string? text = args.OptString(2);
            args.Push(number * 10 + (text?.Length ?? 0));
            return 1;
        });
        var host = new ChunkBuilder("=host", maxStack: 4)
            .K("Host").K(7.0).K("xy").K("OUT")
            .ABx(Op.GetGlobal, 0, 0).ABx(Op.LoadK, 1, 1).ABx(Op.LoadK, 2, 2)
            .Abc(Op.Call, 0, 3, 2)
            .ABx(Op.SetGlobal, 0, 3)
            .Abc(Op.Return, 0, 1, 0);
        Check(state.DoBuffer(host.Build(), "=host") && state.GetGlobal("OUT").Number == 72, "host result: " + state.GetGlobal("OUT"));
        Check(state.DoString("Host()") && state.DoString("Host(\"3\")"), "optional and coerced arguments");

        // if a < b then R = "lt" else R = "ge" end  (EQ / LT / JMP / TEST)
        var compare = new ChunkBuilder("=cmp", maxStack: 2)
            .K(1.0).K(2.0).K("R").K("lt").K("ge")
            .Abc(Op.Lt, 0, Rk(0), Rk(1))
            .AsBx(Op.Jmp, 0, 2)
            .ABx(Op.LoadK, 0, 3)
            .AsBx(Op.Jmp, 0, 1)
            .ABx(Op.LoadK, 0, 4)
            .ABx(Op.SetGlobal, 0, 2)
            .Abc(Op.Return, 0, 1, 0);
        Check(state.DoBuffer(compare.Build(), "=cmp") && state.GetGlobal("R").String == "lt", "compare: " + state.GetGlobal("R"));
    }

    public static void ErrorMessages()
    {
        var state = new LuaState();

        var missing = new ChunkBuilder("@Quest.lua", maxStack: 2, lines: true)
            .K("Missing")
            .ABx(Op.GetGlobal, 0, 0)
            .Abc(Op.Call, 0, 1, 1)
            .Abc(Op.Return, 0, 1, 0);
        Check(!state.DoBuffer(missing.Build(), "=x"), "missing global fails");
        Check(state.LastError == "Quest.lua:2: attempt to call global 'Missing' (a nil value)", "call message: " + state.LastError);

        var arith = new ChunkBuilder("=arith", maxStack: 2)
            .K("Count").K(1.0)
            .ABx(Op.GetGlobal, 0, 0)
            .Abc(Op.Add, 0, 0, Rk(1))
            .Abc(Op.Return, 0, 1, 0);
        Check(!state.DoBuffer(arith.Build(), "=arith") && state.LastError == "arith:0: attempt to perform arithmetic on global 'Count' (a nil value)",
            "arith message: " + state.LastError);

        state.Register("Num", args => { args.CheckNumber(1); return 0; });
        var badArg = new ChunkBuilder("=arg", maxStack: 2)
            .K("Num")
            .ABx(Op.GetGlobal, 0, 0)
            .Abc(Op.NewTable, 1, 0, 0)
            .Abc(Op.Call, 0, 2, 1)
            .Abc(Op.Return, 0, 1, 0);
        Check(!state.DoBuffer(badArg.Build(), "=arg") && state.LastError == "bad argument #1 to 'Num' (number expected, got table)",
            "argument message: " + state.LastError);

        byte[] truncated = missing.Build()[..20];
        Check(!state.DoBuffer(truncated, "@cut.sct") && state.LastError == "cut.sct: unexpected end in precompiled chunk", "truncated: " + state.LastError);
        Check(!state.DoBuffer("print(1)"u8, "=src") && state.LastError!.Contains("source chunks are not supported", StringComparison.Ordinal), "source refused");
        Check(!state.DoFile(@"Z:\nowhere\none.sct") && state.LastError!.StartsWith("cannot open", StringComparison.Ordinal), "missing file");

        // A host function that calls back into its state; the state stays usable after errors.
        state.Register("Again", args => { args.Push(args.State.DoString("Num(1)") ? 1 : 0); return 1; });
        Check(state.DoString("Again()") && state.DoString("Num(2)"), "reentrant call");
    }

    /// <summary>
    /// Every compiled script of the local install, loaded as the game loads them into both
    /// states, then QUEST_LIST / EVENT_LIST and every function they list (host functions are
    /// stubs that return 0). Read-only; skipped when the data is not there.
    /// </summary>
    public static void GameScripts()
    {
        if (!Directory.Exists(ScriptRoot))
        {
            Console.WriteLine($"    (skipped: {ScriptRoot} not found)");
            return;
        }

        string[] files = Directory.GetFiles(ScriptRoot, "*.sct");
        Array.Sort(files, StringComparer.OrdinalIgnoreCase);
        var state = new LuaState();
        var stubs = new Dictionary<string, int>(StringComparer.Ordinal);
        var listed = new List<string>();

        var clock = Stopwatch.StartNew();
        foreach (string file in files)
            Check(state.DoFile(file), $"{Path.GetFileName(file)} loads: {state.LastError}");
        double loadMs = clock.Elapsed.TotalMilliseconds;

        // The list functions call host functions with the names of the quests / events.
        state.Register("LuaInsertQuest", args => { Collect(args); return 0; });
        clock.Restart();
        foreach (string list in new[] { "QUEST_LIST", "EVENT_LIST" })
        {
            if (state.GetGlobal(list).IsFunction)
                Check(CallWithStubs(state, list, stubs), $"{list}(): {state.LastError}");
        }

        int ran = 0;
        foreach (string name in listed.Distinct())
        {
            if (!state.GetGlobal(name).IsFunction)
                continue;
            Check(CallWithStubs(state, name, stubs), $"{name}(): {state.LastError}");
            ran++;
        }
        double runMs = clock.Elapsed.TotalMilliseconds;

        Console.WriteLine($"    {files.Length} files in {loadMs:F0} ms; {listed.Count} names listed, {ran} listed functions ran in {runMs:F0} ms");
        Console.WriteLine($"    {stubs.Count} host functions called, e.g. {string.Join(", ", stubs.OrderByDescending(s => s.Value).Take(6).Select(s => $"{s.Key}×{s.Value}"))}");

        void Collect(LuaArgs args)
        {
            for (int n = 1; n <= args.Count; n++)
            {
                if (args[n].String is string text)
                    listed.Add(text);
            }
        }
    }

    // Runs a script function; each host function it misses becomes a stub returning 0.
    private static bool CallWithStubs(LuaState state, string function, Dictionary<string, int> stubs)
    {
        const string Marker = "attempt to call global '";
        for (int attempt = 0; attempt < 200; attempt++)
        {
            if (state.Call(function))
                return true;
            string error = state.LastError ?? "";
            int at = error.IndexOf(Marker, StringComparison.Ordinal);
            if (at < 0)
                return false;
            int start = at + Marker.Length;
            string name = error[start..error.IndexOf('\'', start)];
            if (stubs.ContainsKey(name) || name == function)
                return false;
            stubs[name] = 0;
            state.Register(name, _ => { stubs[name]++; return 0; });
            if (name.StartsWith("LuaGet", StringComparison.Ordinal) || name.StartsWith("LuaIs", StringComparison.Ordinal))
                state.Register(name, args => { stubs[name]++; args.Push(0); return 1; });
        }
        return false;
    }

    private static int Rk(int constant) => constant | 0x100;

    private static void Check(bool condition, string what)
    {
        if (!condition)
            throw new Exception("Lua: " + what);
    }

    private enum Op
    {
        Move, LoadK, LoadBool, LoadNil, GetUpval, GetGlobal, GetTable, SetGlobal, SetUpval, SetTable,
        NewTable, Self, Add, Sub, Mul, Div, Mod, Pow, Unm, Not, Len, Concat, Jmp, Eq, Lt, Le, Test,
        TestSet, Call, TailCall, Return, ForLoop, ForPrep, TForLoop, SetList, Close, Closure, VarArg,
    }

    /// <summary>Writes a Lua 5.1 binary chunk (the luac 5.1 format, 4-byte size_t) for the tests.</summary>
    private sealed class ChunkBuilder(string source, int maxStack, bool isVararg = true, int upvalues = 0, bool lines = false)
    {
        private readonly List<uint> _code = [];
        private readonly List<object> _constants = [];
        private readonly List<ChunkBuilder> _functions = [];

        public ChunkBuilder K(object value)
        {
            _constants.Add(value);
            return this;
        }

        public ChunkBuilder Abc(Op op, int a, int b, int c) => Emit((uint)op | (uint)a << 6 | (uint)c << 14 | (uint)b << 23);
        public ChunkBuilder ABx(Op op, int a, int bx) => Emit((uint)op | (uint)a << 6 | (uint)bx << 14);
        public ChunkBuilder AsBx(Op op, int a, int sbx) => ABx(op, a, sbx + 131071);

        public ChunkBuilder Function(ChunkBuilder function)
        {
            _functions.Add(function);
            return this;
        }

        public byte[] Build()
        {
            var stream = new MemoryStream();
            var writer = new BinaryWriter(stream);
            writer.Write([0x1B, (byte)'L', (byte)'u', (byte)'a', 0x51, 0, 1, 4, 4, 4, 8, 0]);
            Write(writer, source);
            return stream.ToArray();
        }

        private ChunkBuilder Emit(uint instruction)
        {
            _code.Add(instruction);
            return this;
        }

        private void Write(BinaryWriter writer, string? functionSource)
        {
            WriteString(writer, functionSource);
            writer.Write(0); // linedefined
            writer.Write(0); // lastlinedefined
            writer.Write([(byte)upvalues, (byte)0, (byte)(isVararg ? 2 : 0), (byte)maxStack]);
            writer.Write(_code.Count);
            foreach (uint i in _code)
                writer.Write(i);
            writer.Write(_constants.Count);
            foreach (object constant in _constants)
            {
                switch (constant)
                {
                    case double number:
                        writer.Write((byte)3);
                        writer.Write(number);
                        break;
                    case string text:
                        writer.Write((byte)4);
                        WriteString(writer, text);
                        break;
                    case bool flag:
                        writer.Write((byte)1);
                        writer.Write((byte)(flag ? 1 : 0));
                        break;
                    default:
                        writer.Write((byte)0);
                        break;
                }
            }
            writer.Write(_functions.Count);
            foreach (ChunkBuilder function in _functions)
                function.Write(writer, null);
            writer.Write(lines ? _code.Count : 0);
            if (lines)
            {
                for (int pc = 0; pc < _code.Count; pc++)
                    writer.Write(pc + 1);
            }
            writer.Write(0); // locals
            writer.Write(0); // upvalue names
        }

        private static void WriteString(BinaryWriter writer, string? text)
        {
            if (text is null)
            {
                writer.Write(0);
                return;
            }
            byte[] bytes = Encoding.Latin1.GetBytes(text);
            writer.Write(bytes.Length + 1);
            writer.Write(bytes);
            writer.Write((byte)0);
        }
    }
}
