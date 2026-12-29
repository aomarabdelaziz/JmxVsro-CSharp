namespace JmxVsro.Lua.Bytecode;

/// <summary>A local variable's name and the instructions it is live for (<c>LocVar</c>).</summary>
internal readonly record struct LocalVariable(string Name, int StartPc, int EndPc);

/// <summary>
/// One compiled function (Lua 5.1 <c>Proto</c>): its code, constants, nested functions and the
/// debug information the error messages use. Immutable once loaded.
/// </summary>
internal sealed class LuaPrototype
{
    public required string Source { get; init; }
    public required int LineDefined { get; init; }
    public required int UpvalueCount { get; init; }
    public required int ParameterCount { get; init; }
    public required bool IsVararg { get; init; }
    public required int MaxStackSize { get; init; }
    public required uint[] Code { get; init; }
    public required LuaValue[] Constants { get; init; }
    public required LuaPrototype[] Functions { get; init; }
    public required int[] LineInfo { get; init; }
    public required LocalVariable[] Locals { get; init; }
    public required string[] UpvalueNames { get; init; }

    /// <summary>
    /// The global slots of the string constants, resolved on first use by GETGLOBAL / SETGLOBAL
    /// (index = constant index). A prototype belongs to the one state that loaded it.
    /// </summary>
    internal GlobalSlot?[]? GlobalSlots;

    /// <summary>The source line of an instruction; -1 without line information (stripped chunk).</summary>
    public int GetLine(int pc) => pc >= 0 && pc < LineInfo.Length ? LineInfo[pc] : -1;

    /// <summary>The name of the local in register <paramref name="register"/> at <paramref name="pc"/> (<c>luaF_getlocalname</c>).</summary>
    public string? GetLocalName(int register, int pc)
    {
        int n = register + 1;
        foreach (LocalVariable local in Locals)
        {
            if (local.StartPc > pc)
                break;
            if (pc < local.EndPc && --n == 0)
                return local.Name;
        }
        return null;
    }
}
