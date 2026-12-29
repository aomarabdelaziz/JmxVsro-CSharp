using System.Runtime.InteropServices;
using JmxVsro.Lua.Bytecode;

namespace JmxVsro.Lua;

/// <summary>
/// One script state (C++ <c>CScriptState</c>, BSLib\thread\ScriptState: the quest scripts' state
/// 0xD23718 and the event scripts' state 0xD67548): its globals, the host functions registered
/// into it, and the protected entry points that load and run scripts.
/// </summary>
/// <remarks>
/// <para>
/// A managed Lua 5.1 virtual machine for precompiled chunks (luac 5.1 bytecode, the .sct files).
/// It runs every Lua 5.1 instruction. Not included: source chunks (no compiler: a ".LUA" file is
/// reported as a load error), metatables, coroutines, and the standard library. The game's
/// scripts use none of them; the original opens the standard library, but no script calls it.
/// </para>
/// <para>
/// Not thread-safe: a state belongs to the thread that runs the scripts (the world's thread).
/// A host function may call back into its own state (<see cref="Call(string, ReadOnlySpan{LuaValue})"/>).
/// </para>
/// </remarks>
public sealed partial class LuaState
{
    /// <summary>The chunk name of <see cref="DoString"/> (sub_976B70 loads the text as "?").</summary>
    public const string StringChunkName = "?";

    private readonly Dictionary<string, GlobalSlot> _globals = new(StringComparer.Ordinal);

    /// <summary>
    /// The message of the last load or run that failed: the value the original leaves on the top
    /// of the stack (<c>CScriptState::CheckTopString</c>, sub_9769D0, read after a failed
    /// <c>DoString</c>). null until something fails.
    /// </summary>
    public string? LastError { get; private set; }

    /// <summary>
    /// Registers a host function under a global name (sub_976C20 <c>CScriptState::Register</c>:
    /// <c>lua_register</c>). A later registration of the name replaces the earlier one.
    /// </summary>
    public void Register(string name, LuaHostFunction function)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(function);
        GetSlot(name).Value = LuaValue.FromFunction(new LuaHostFunctionValue(name, function));
    }

    public LuaValue GetGlobal(string name) =>
        _globals.TryGetValue(name, out GlobalSlot? slot) ? slot.Value : LuaValue.Nil;

    public void SetGlobal(string name, LuaValue value) => GetSlot(name).Value = value;

    /// <summary>
    /// Loads and runs a script file (sub_976A30 <c>CScriptState::DoFile</c>): the file
    /// <see cref="ResolveScriptPath"/> picks is loaded (<c>luaL_loadfile</c>) and run with no
    /// arguments. false when either fails (<see cref="LastError"/> says why).
    /// </summary>
    public bool DoFile(string path)
    {
        string file = ResolveScriptPath(path);
        byte[] data;
        try
        {
            data = File.ReadAllBytes(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LastError = $"cannot open {file}";
            return false;
        }
        return DoBuffer(SkipCommentLine(data), "@" + file);
    }

    /// <summary>
    /// Loads and runs a chunk held in memory (<c>luaL_loadbuffer</c> + <c>lua_pcall</c>, no
    /// arguments, the results dropped). false when either fails.
    /// </summary>
    public bool DoBuffer(ReadOnlySpan<byte> chunk, string chunkName)
    {
        LuaPrototype main;
        try
        {
            main = Load(chunk, chunkName);
        }
        catch (LuaLoadException e)
        {
            LastError = e.Message;
            return false;
        }
        var closure = new LuaClosure(main, main.UpvalueCount == 0 ? [] : CreateClosedUpValues(main.UpvalueCount));
        return ProtectedCall(LuaValue.FromFunction(closure), [], null);
    }

    /// <summary>
    /// Runs a call written as text (sub_976B70 <c>CScriptState::DoString</c>), the form the game
    /// uses: <c>Name(argument, ...)</c> with number, string, nil and boolean literals, such as
    /// <c>QUEST_LIST()</c> or <c>HandlerOnEnterWorld_X(3)</c>. Other text is reported as a load
    /// error: this state has no Lua compiler. Prefer <see cref="Call(string, ReadOnlySpan{LuaValue})"/>,
    /// which needs no text.
    /// </summary>
    public bool DoString(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!LuaCallSyntax.TryParse(text, out string? function, out LuaValue[]? args, out string? error))
        {
            LastError = $"{ChunkId(StringChunkName)}:1: {error}";
            return false;
        }
        return Call(function, args);
    }

    /// <summary>
    /// Calls the global function <paramref name="function"/> with the arguments, protected, and
    /// drops its results: what <c>DoString("Name(args)")</c> does, without building the text.
    /// false when the call raised an error (<see cref="LastError"/>), including when the global
    /// is no function: then the message is the one the "?" chunk would raise.
    /// </summary>
    public bool Call(string function, params ReadOnlySpan<LuaValue> args)
    {
        ArgumentNullException.ThrowIfNull(function);
        LuaValue value = GetGlobal(function);
        return ProtectedCall(value, args, function);
    }

    /// <summary>
    /// The script file of a path (sub_976670 <c>ScriptState_ResolveFileName</c>): the path's
    /// extension replaced by ".LUA" when that file exists, else by ".sct" (returned whether it
    /// exists or not).
    /// </summary>
    public static string ResolveScriptPath(string path)
    {
        string stem = Path.ChangeExtension(path, null);
        string source = stem + ".LUA";
        return File.Exists(source) ? source : stem + ".sct";
    }

    /// <summary>
    /// The short name of a chunk the error messages start with (<c>luaO_chunkid</c>, LUA_IDSIZE 60):
    /// "=name" → name, "@file" → file (its last 52 characters behind "..."), else [string "text"].
    /// </summary>
    public static string ChunkId(string source)
    {
        const int IdSize = 60;
        if (source.StartsWith('='))
            return source.Length - 1 > IdSize - 1 ? source.Substring(1, IdSize - 1) : source[1..];
        if (source.StartsWith('@'))
        {
            int room = IdSize - 8; // sizeof(" '...' ")
            string file = source[1..];
            return file.Length > room ? "..." + file[^room..] : file;
        }
        int length = source.AsSpan().IndexOfAny('\n', '\r');
        if (length < 0)
            length = source.Length;
        int max = IdSize - 17; // sizeof(" [string \"...\"] ")
        if (length > max)
            length = max;
        return length < source.Length
            ? $"[string \"{source.AsSpan(0, length)}...\"]"
            : $"[string \"{source}\"]";
    }

    private static LuaPrototype Load(ReadOnlySpan<byte> chunk, string chunkName)
    {
        if (!LuaUndump.IsBinaryChunk(chunk))
            throw new LuaLoadException($"{ChunkId(chunkName)}: source chunks are not supported (compile the script with luac 5.1)");
        return LuaUndump.Load(chunk, chunkName);
    }

    // luaL_loadfile: a first line starting with '#' is skipped (Unix exec line).
    private static ReadOnlySpan<byte> SkipCommentLine(byte[] data)
    {
        if (data.Length == 0 || data[0] != (byte)'#')
            return data;
        int newline = Array.IndexOf(data, (byte)'\n');
        return newline < 0 ? [] : data.AsSpan(newline + 1);
    }

    private UpValue[] CreateClosedUpValues(int count)
    {
        var upvalues = new UpValue[count];
        for (int i = 0; i < count; i++)
            upvalues[i] = new UpValue(this, -1); // closed, nil (lua_load gives a main chunk no upvalues to fill)
        return upvalues;
    }

    private GlobalSlot GetSlot(string name)
    {
        ref GlobalSlot? slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_globals, name, out _);
        return slot ??= new GlobalSlot();
    }
}
