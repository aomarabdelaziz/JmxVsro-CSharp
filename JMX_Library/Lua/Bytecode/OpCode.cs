using System.Runtime.CompilerServices;

namespace JmxVsro.Lua.Bytecode;

/// <summary>The Lua 5.1 instruction set (<c>lopcodes.h</c>), in its numbering.</summary>
internal enum OpCode : byte
{
    Move, LoadK, LoadBool, LoadNil, GetUpval, GetGlobal, GetTable, SetGlobal, SetUpval, SetTable,
    NewTable, Self, Add, Sub, Mul, Div, Mod, Pow, Unm, Not, Len, Concat, Jmp, Eq, Lt, Le, Test,
    TestSet, Call, TailCall, Return, ForLoop, ForPrep, TForLoop, SetList, Close, Closure, VarArg,
}

/// <summary>
/// The fields of a Lua 5.1 instruction: op 6 bits, A 8, C 9, B 9 (or Bx 18 = B:C, sBx = Bx - 131071).
/// </summary>
internal static class Instruction
{
    public const int FieldsPerFlush = 50; // LFIELDS_PER_FLUSH
    public const int ConstantBit = 0x100;  // BITRK

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static OpCode Op(uint i) => (OpCode)(i & 0x3F);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int A(uint i) => (int)((i >> 6) & 0xFF);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int B(uint i) => (int)(i >> 23);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int C(uint i) => (int)((i >> 14) & 0x1FF);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int Bx(uint i) => (int)(i >> 14);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int SBx(uint i) => (int)(i >> 14) - 131071;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsConstant(int rk) => (rk & ConstantBit) != 0;

    /// <summary>The number of a "floating point byte" (<c>luaO_fb2int</c>): eeeeexxx.</summary>
    public static int FloatingByteToInt(int x)
    {
        int e = (x >> 3) & 31;
        return e == 0 ? x : ((x & 7) + 8) << (e - 1);
    }
}
