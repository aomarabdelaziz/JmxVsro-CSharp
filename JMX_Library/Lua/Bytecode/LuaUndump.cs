using System.Buffers.Binary;
using System.Text;

namespace JmxVsro.Lua.Bytecode;

/// <summary>
/// Reads a precompiled Lua 5.1 chunk (<c>lundump.c</c>): the 12-byte header, then the main
/// function. Accepts little-endian chunks with 4-byte ints and instructions, 8-byte doubles
/// and a 4- or 8-byte size_t (the game's scripts use 4: they were compiled by a 32-bit luac).
/// </summary>
internal ref struct LuaUndump
{
    public static ReadOnlySpan<byte> Signature => "\x1bLua"u8;

    private readonly ReadOnlySpan<byte> _data;
    private readonly string _chunkName;
    private int _position;
    private int _sizeTSize;

    private LuaUndump(ReadOnlySpan<byte> data, string chunkName)
    {
        _data = data;
        _chunkName = chunkName;
    }

    public static bool IsBinaryChunk(ReadOnlySpan<byte> data) => data.StartsWith(Signature);

    /// <summary>The main function of the chunk; <see cref="LuaLoadException"/> when it is malformed.</summary>
    /// <param name="chunkName">The name the load was given ("@file" or a string's name): the source of functions without one.</param>
    public static LuaPrototype Load(ReadOnlySpan<byte> data, string chunkName)
    {
        var reader = new LuaUndump(data, chunkName);
        reader.ReadHeader();
        return reader.ReadFunction(chunkName);
    }

    private void ReadHeader()
    {
        ReadOnlySpan<byte> header = Take(12);
        // signature, version 5.1, official format, little endian, int 4, size_t, Instruction 4, lua_Number 8, floating
        if (!header[..4].SequenceEqual(Signature) || header[4] != 0x51 || header[5] != 0)
            throw Bad("bad header");
        if (header[6] != 1 || header[7] != 4 || (header[8] != 4 && header[8] != 8) || header[9] != 4 || header[10] != 8 || header[11] != 0)
            throw Bad("bad header");
        _sizeTSize = header[8];
    }

    private LuaPrototype ReadFunction(string parentSource)
    {
        string source = ReadString() ?? parentSource;
        int lineDefined = ReadInt();
        ReadInt(); // lastlinedefined
        ReadOnlySpan<byte> sizes = Take(4);

        uint[] code = new uint[ReadCount()];
        for (int i = 0; i < code.Length; i++)
            code[i] = BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

        var constants = new LuaValue[ReadCount()];
        for (int i = 0; i < constants.Length; i++)
            constants[i] = ReadConstant();

        var functions = new LuaPrototype[ReadCount()];
        for (int i = 0; i < functions.Length; i++)
            functions[i] = ReadFunction(source);

        int[] lineInfo = new int[ReadCount()];
        for (int i = 0; i < lineInfo.Length; i++)
            lineInfo[i] = ReadInt();

        var locals = new LocalVariable[ReadCount()];
        for (int i = 0; i < locals.Length; i++)
            locals[i] = new LocalVariable(ReadString() ?? "?", ReadInt(), ReadInt());

        string[] upvalueNames = new string[ReadCount()];
        for (int i = 0; i < upvalueNames.Length; i++)
            upvalueNames[i] = ReadString() ?? "?";

        var prototype = new LuaPrototype
        {
            Source = source,
            LineDefined = lineDefined,
            UpvalueCount = sizes[0],
            ParameterCount = sizes[1],
            IsVararg = sizes[2] != 0,
            MaxStackSize = sizes[3],
            Code = code,
            Constants = constants,
            Functions = functions,
            LineInfo = lineInfo,
            Locals = locals,
            UpvalueNames = upvalueNames,
        };
        Verify(prototype);
        return prototype;
    }

    private LuaValue ReadConstant()
    {
        byte type = Take(1)[0];
        return type switch
        {
            0 => LuaValue.Nil,
            1 => LuaValue.FromBoolean(Take(1)[0] != 0),
            3 => LuaValue.FromNumber(BinaryPrimitives.ReadDoubleLittleEndian(Take(8))),
            4 => LuaValue.FromString(ReadString() ?? ""),
            _ => throw Bad("bad constant"),
        };
    }

    // size_t length including the terminating zero; 0 for no string.
    private string? ReadString()
    {
        ulong length = _sizeTSize == 4
            ? BinaryPrimitives.ReadUInt32LittleEndian(Take(4))
            : BinaryPrimitives.ReadUInt64LittleEndian(Take(8));
        if (length == 0)
            return null;
        if (length > int.MaxValue)
            throw Bad("bad string");
        ReadOnlySpan<byte> bytes = Take((int)length);
        return Encoding.Latin1.GetString(bytes[..^1]);
    }

    private int ReadInt() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    private int ReadCount()
    {
        int count = ReadInt();
        if (count < 0 || count > _data.Length - _position)
            throw Bad("bad count");
        return count;
    }

    private ReadOnlySpan<byte> Take(int count)
    {
        if (count > _data.Length - _position)
            throw Bad("unexpected end");
        ReadOnlySpan<byte> span = _data.Slice(_position, count);
        _position += count;
        return span;
    }

    // The checks the interpreter relies on, so a malformed chunk cannot index out of its arrays
    // (the role of Lua 5.1's luaG_checkcode, reduced to the bounds that matter here).
    private readonly void Verify(LuaPrototype p)
    {
        if (p.Code.Length == 0 || Instruction.Op(p.Code[^1]) != OpCode.Return)
            throw Bad("bad code");
        if (p.ParameterCount > p.MaxStackSize || (p.LineInfo.Length != 0 && p.LineInfo.Length != p.Code.Length))
            throw Bad("bad code");

        for (int pc = 0; pc < p.Code.Length; pc++)
        {
            uint i = p.Code[pc];
            OpCode op = Instruction.Op(i);
            int a = Instruction.A(i), b = Instruction.B(i), c = Instruction.C(i);
            if (op > OpCode.VarArg || (a >= p.MaxStackSize && op != OpCode.Jmp))
                throw Bad("bad code");
            switch (op)
            {
                case OpCode.LoadK:
                case OpCode.GetGlobal:
                case OpCode.SetGlobal:
                    if (Instruction.Bx(i) >= p.Constants.Length)
                        throw Bad("bad code");
                    if (op != OpCode.LoadK && !p.Constants[Instruction.Bx(i)].IsString)
                        throw Bad("bad code");
                    break;
                case OpCode.Closure:
                    {
                        int index = Instruction.Bx(i);
                        if (index >= p.Functions.Length || pc + p.Functions[index].UpvalueCount >= p.Code.Length)
                            throw Bad("bad code");
                        for (int k = 1; k <= p.Functions[index].UpvalueCount; k++)
                        {
                            uint pseudo = p.Code[pc + k];
                            OpCode pseudoOp = Instruction.Op(pseudo);
                            if (pseudoOp == OpCode.GetUpval ? Instruction.B(pseudo) >= p.UpvalueCount
                                : pseudoOp != OpCode.Move || Instruction.B(pseudo) >= p.MaxStackSize)
                                throw Bad("bad code");
                        }
                        break;
                    }
                case OpCode.Jmp:
                case OpCode.ForLoop:
                case OpCode.ForPrep:
                    {
                        int target = pc + 1 + Instruction.SBx(i);
                        if (target < 0 || target >= p.Code.Length)
                            throw Bad("bad code");
                        if (op != OpCode.Jmp && a + 3 >= p.MaxStackSize)
                            throw Bad("bad code");
                        break;
                    }
                case OpCode.Eq:
                case OpCode.Lt:
                case OpCode.Le:
                case OpCode.Test:
                case OpCode.TestSet:
                case OpCode.TForLoop:
                case OpCode.LoadBool when c != 0:
                    if (pc + 2 > p.Code.Length || (op != OpCode.LoadBool && Instruction.Op(p.Code[pc + 1]) != OpCode.Jmp))
                        throw Bad("bad code");
                    break;
                case OpCode.GetUpval:
                case OpCode.SetUpval:
                    if (b >= p.UpvalueCount)
                        throw Bad("bad code");
                    break;
                case OpCode.SetList when c == 0:
                    if (pc + 1 >= p.Code.Length)
                        throw Bad("bad code");
                    pc++; // the next word is the block number, not an instruction
                    break;
            }
            CheckRk(p, op, b, c);
        }
    }

    private readonly void CheckRk(LuaPrototype p, OpCode op, int b, int c)
    {
        bool rkB = op is OpCode.SetTable or >= OpCode.Add and <= OpCode.Pow or OpCode.Eq or OpCode.Lt or OpCode.Le;
        bool rkC = op is OpCode.GetTable or OpCode.SetTable or OpCode.Self or >= OpCode.Add and <= OpCode.Pow or OpCode.Eq or OpCode.Lt or OpCode.Le;
        if ((rkB && !ValidRk(p, b)) || (rkC && !ValidRk(p, c)))
            throw Bad("bad code");
        bool regB = op is OpCode.Move or OpCode.LoadNil or OpCode.GetTable or OpCode.Self or OpCode.Unm or OpCode.Not or OpCode.Len or OpCode.Concat or OpCode.TestSet;
        if (regB && b >= p.MaxStackSize)
            throw Bad("bad code");
        if (op == OpCode.Concat && (c >= p.MaxStackSize || b >= c))
            throw Bad("bad code");
    }

    private static bool ValidRk(LuaPrototype p, int rk) =>
        Instruction.IsConstant(rk) ? (rk & 0xFF) < p.Constants.Length : rk < p.MaxStackSize;

    private readonly LuaLoadException Bad(string why) =>
        new($"{LuaState.ChunkId(_chunkName)}: {why} in precompiled chunk");
}
