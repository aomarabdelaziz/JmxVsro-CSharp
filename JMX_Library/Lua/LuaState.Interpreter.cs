using System.Text;
using JmxVsro.Lua.Bytecode;
using static JmxVsro.Lua.Bytecode.Instruction;

namespace JmxVsro.Lua;

// The interpreter (lvm.c luaV_execute, Lua 5.1 semantics without metatables).
public sealed partial class LuaState
{
    /// <summary>
    /// Runs a script function whose value is in <c>Stack[func]</c> with the arguments after it.
    /// Its results go to <c>Stack[func]</c> on; returns their count.
    /// </summary>
    private int Execute(LuaClosure closure, int func, int argCount)
    {
        LuaPrototype p = closure.Prototype;
        int fixedCount = p.ParameterCount;
        int @base;
        int varargStart = 0;
        int varargCount = 0;

        if (p.IsVararg)
        {
            // adjust_varargs: the fixed parameters move above the actual arguments; the extra
            // arguments stay below the new base as the "..." values.
            varargCount = Math.Max(0, argCount - fixedCount);
            varargStart = func + 1 + fixedCount;
            @base = func + 1 + argCount;
            EnsureStack(@base + p.MaxStackSize + MinHostStack);
            for (int i = 0; i < fixedCount; i++)
            {
                if (i < argCount)
                {
                    Stack[@base + i] = Stack[func + 1 + i];
                    Stack[func + 1 + i] = LuaValue.Nil;
                }
                else
                {
                    Stack[@base + i] = LuaValue.Nil;
                }
            }
            Array.Fill(Stack, LuaValue.Nil, @base + fixedCount, p.MaxStackSize - fixedCount);
        }
        else
        {
            @base = func + 1;
            EnsureStack(@base + p.MaxStackSize + MinHostStack);
            int filled = Math.Min(argCount, fixedCount);
            Array.Fill(Stack, LuaValue.Nil, @base + filled, p.MaxStackSize - filled);
        }

        uint[] code = p.Code;
        LuaValue[] k = p.Constants;
        int pc = 0;

        while (true)
        {
            uint i = code[pc++];
            int a = @base + A(i);
            switch (Op(i))
            {
                case OpCode.Move:
                    Stack[a] = Stack[@base + B(i)];
                    break;

                case OpCode.LoadK:
                    Stack[a] = k[Bx(i)];
                    break;

                case OpCode.LoadBool:
                    Stack[a] = LuaValue.FromBoolean(B(i) != 0);
                    if (C(i) != 0)
                        pc++;
                    break;

                case OpCode.LoadNil:
                    Array.Fill(Stack, LuaValue.Nil, a, B(i) - A(i) + 1);
                    break;

                case OpCode.GetUpval:
                    Stack[a] = closure.UpValues[B(i)].Value;
                    break;

                case OpCode.GetGlobal:
                    Stack[a] = GlobalSlotOf(p, Bx(i)).Value;
                    break;

                case OpCode.GetTable:
                    {
                        LuaValue table = Stack[@base + B(i)];
                        if (table.Table is not LuaTable t)
                            throw TypeError(p, pc - 1, B(i), table, "index");
                        Stack[a] = t[Rk(C(i))];
                        break;
                    }

                case OpCode.SetGlobal:
                    GlobalSlotOf(p, Bx(i)).Value = Stack[a];
                    break;

                case OpCode.SetUpval:
                    closure.UpValues[B(i)].Value = Stack[a];
                    break;

                case OpCode.SetTable:
                    {
                        LuaValue table = Stack[a];
                        if (table.Table is not LuaTable t)
                            throw TypeError(p, pc - 1, A(i), table, "index");
                        SetField(t, Rk(B(i)), Rk(C(i)), p, pc - 1);
                        break;
                    }

                case OpCode.NewTable:
                    Stack[a] = LuaValue.FromTable(new LuaTable(FloatingByteToInt(B(i)), FloatingByteToInt(C(i))));
                    break;

                case OpCode.Self:
                    {
                        LuaValue table = Stack[@base + B(i)];
                        Stack[a + 1] = table;
                        if (table.Table is not LuaTable t)
                            throw TypeError(p, pc - 1, B(i), table, "index");
                        Stack[a] = t[Rk(C(i))];
                        break;
                    }

                case OpCode.Add:
                case OpCode.Sub:
                case OpCode.Mul:
                case OpCode.Div:
                case OpCode.Mod:
                case OpCode.Pow:
                    {
                        int rb = B(i), rc = C(i);
                        LuaValue x = Rk(rb), y = Rk(rc);
                        if (x.IsNumber && y.IsNumber)
                            Stack[a] = Arith(Op(i), x.Number, y.Number);
                        else if (x.TryGetNumber(out double nx) && y.TryGetNumber(out double ny))
                            Stack[a] = Arith(Op(i), nx, ny);
                        else
                            throw ArithError(p, pc - 1, x, rb, y, rc);
                        break;
                    }

                case OpCode.Unm:
                    {
                        LuaValue x = Stack[@base + B(i)];
                        if (!x.TryGetNumber(out double n))
                            throw TypeError(p, pc - 1, B(i), x, "perform arithmetic on");
                        Stack[a] = -n;
                        break;
                    }

                case OpCode.Not:
                    Stack[a] = LuaValue.FromBoolean(!Stack[@base + B(i)].IsTruthy);
                    break;

                case OpCode.Len:
                    {
                        LuaValue x = Stack[@base + B(i)];
                        if (x.Table is LuaTable t)
                            Stack[a] = t.Length;
                        else if (x.String is string s)
                            Stack[a] = s.Length;
                        else
                            throw TypeError(p, pc - 1, B(i), x, "get length of");
                        break;
                    }

                case OpCode.Concat:
                    Stack[a] = Concat(@base, B(i), C(i), p, pc - 1);
                    break;

                case OpCode.Jmp:
                    pc += SBx(i);
                    break;

                case OpCode.Eq:
                    if (Rk(B(i)).Equals(Rk(C(i))) == (A(i) != 0))
                        pc += SBx(code[pc]);
                    pc++;
                    break;

                case OpCode.Lt:
                    if (LessThan(Rk(B(i)), Rk(C(i)), p, pc - 1) == (A(i) != 0))
                        pc += SBx(code[pc]);
                    pc++;
                    break;

                case OpCode.Le:
                    if (LessEqual(Rk(B(i)), Rk(C(i)), p, pc - 1) == (A(i) != 0))
                        pc += SBx(code[pc]);
                    pc++;
                    break;

                case OpCode.Test:
                    if (Stack[a].IsTruthy == (C(i) != 0))
                        pc += SBx(code[pc]);
                    pc++;
                    break;

                case OpCode.TestSet:
                    {
                        LuaValue value = Stack[@base + B(i)];
                        if (value.IsTruthy == (C(i) != 0))
                        {
                            Stack[a] = value;
                            pc += SBx(code[pc]);
                        }
                        pc++;
                        break;
                    }

                case OpCode.Call:
                    {
                        int b = B(i);
                        int wanted = C(i) - 1;
                        int args = b != 0 ? b - 1 : _top - a - 1;
                        if (!Stack[a].IsFunction)
                            throw TypeError(p, pc - 1, A(i), Stack[a], "call");
                        int count = Call(a, args, wanted);
                        if (wanted < 0)
                            _top = a + count;
                        break;
                    }

                case OpCode.TailCall:
                    {
                        int b = B(i);
                        int args = b != 0 ? b - 1 : _top - a - 1;
                        if (!Stack[a].IsFunction)
                            throw TypeError(p, pc - 1, A(i), Stack[a], "call");
                        CloseUpValues(@base);
                        int count = Call(a, args, -1);
                        Array.Copy(Stack, a, Stack, func, count);
                        return count;
                    }

                case OpCode.Return:
                    {
                        int b = B(i);
                        int count = b != 0 ? b - 1 : _top - a;
                        CloseUpValues(@base);
                        Array.Copy(Stack, a, Stack, func, count);
                        return count;
                    }

                case OpCode.ForLoop:
                    {
                        double step = Stack[a + 2].Number;
                        double index = Stack[a].Number + step;
                        double limit = Stack[a + 1].Number;
                        if (step > 0 ? index <= limit : limit <= index)
                        {
                            pc += SBx(i);
                            Stack[a] = index;
                            Stack[a + 3] = index;
                        }
                        break;
                    }

                case OpCode.ForPrep:
                    {
                        if (!Stack[a].TryGetNumber(out double init))
                            throw RuntimeError(p, pc - 1, "'for' initial value must be a number");
                        if (!Stack[a + 1].TryGetNumber(out double limit))
                            throw RuntimeError(p, pc - 1, "'for' limit must be a number");
                        if (!Stack[a + 2].TryGetNumber(out double step))
                            throw RuntimeError(p, pc - 1, "'for' step must be a number");
                        Stack[a + 1] = limit;
                        Stack[a + 2] = step;
                        Stack[a] = init - step;
                        pc += SBx(i);
                        break;
                    }

                case OpCode.TForLoop:
                    {
                        int callBase = a + 3;
                        Stack[callBase + 2] = Stack[a + 2];
                        Stack[callBase + 1] = Stack[a + 1];
                        Stack[callBase] = Stack[a];
                        if (!Stack[callBase].IsFunction)
                            throw TypeError(p, pc - 1, A(i) + 3, Stack[callBase], "call");
                        Call(callBase, 2, C(i));
                        if (!Stack[callBase].IsNil)
                        {
                            Stack[callBase - 1] = Stack[callBase];
                            pc += SBx(code[pc]);
                        }
                        pc++;
                        break;
                    }

                case OpCode.SetList:
                    {
                        int count = B(i);
                        int block = C(i);
                        if (count == 0)
                            count = _top - a - 1;
                        if (block == 0)
                            block = (int)code[pc++];
                        var t = (LuaTable)Stack[a].Table!;
                        int last = (block - 1) * FieldsPerFlush + count;
                        for (; count > 0; count--)
                            t[last--] = Stack[a + count];
                        break;
                    }

                case OpCode.Close:
                    CloseUpValues(a);
                    break;

                case OpCode.Closure:
                    {
                        LuaPrototype inner = p.Functions[Bx(i)];
                        var upvalues = inner.UpvalueCount == 0 ? [] : new UpValue[inner.UpvalueCount];
                        for (int u = 0; u < upvalues.Length; u++)
                        {
                            uint pseudo = code[pc++];
                            upvalues[u] = Op(pseudo) == OpCode.GetUpval
                                ? closure.UpValues[B(pseudo)]
                                : FindUpValue(@base + B(pseudo));
                        }
                        Stack[a] = LuaValue.FromFunction(new LuaClosure(inner, upvalues));
                        break;
                    }

                case OpCode.VarArg:
                    {
                        int count = B(i) - 1;
                        if (count < 0)
                        {
                            count = varargCount;
                            EnsureStack(a + count + MinHostStack);
                            _top = a + count;
                        }
                        for (int v = 0; v < count; v++)
                            Stack[a + v] = v < varargCount ? Stack[varargStart + v] : LuaValue.Nil;
                        break;
                    }

                default:
                    throw RuntimeError(p, pc - 1, "bad opcode");
            }
        }

        // RK(x): a constant when the constant bit is set, else a register of this call.
        LuaValue Rk(int rk) => IsConstant(rk) ? k[rk & 0xFF] : Stack[@base + rk];
    }

    private GlobalSlot GlobalSlotOf(LuaPrototype p, int constant)
    {
        GlobalSlot?[] slots = p.GlobalSlots ??= new GlobalSlot?[p.Constants.Length];
        return slots[constant] ??= GetSlot(p.Constants[constant].String!);
    }

    private static LuaValue Arith(OpCode op, double x, double y) => op switch
    {
        OpCode.Add => x + y,
        OpCode.Sub => x - y,
        OpCode.Mul => x * y,
        OpCode.Div => x / y,
        OpCode.Mod => x - Math.Floor(x / y) * y, // luai_nummod
        _ => Math.Pow(x, y),
    };

    private void SetField(LuaTable table, LuaValue key, LuaValue value, LuaPrototype p, int pc)
    {
        if (key.IsNil)
            throw RuntimeError(p, pc, "table index is nil");
        if (key.IsNumber && double.IsNaN(key.Number))
            throw RuntimeError(p, pc, "table index is NaN");
        table.Set(key, value);
    }

    private bool LessThan(LuaValue x, LuaValue y, LuaPrototype p, int pc)
    {
        if (x.IsNumber && y.IsNumber)
            return x.Number < y.Number;
        if (x.String is string sx && y.String is string sy)
            return string.CompareOrdinal(sx, sy) < 0;
        throw OrderError(p, pc, x, y);
    }

    private bool LessEqual(LuaValue x, LuaValue y, LuaPrototype p, int pc)
    {
        if (x.IsNumber && y.IsNumber)
            return x.Number <= y.Number;
        if (x.String is string sx && y.String is string sy)
            return string.CompareOrdinal(sx, sy) <= 0;
        throw OrderError(p, pc, x, y);
    }

    // luaV_concat: registers b..c, numbers written as "%.14g". The error names the rightmost
    // operand that is neither a string nor a number (the pair walk of the original ends there).
    private LuaValue Concat(int @base, int b, int c, LuaPrototype p, int pc)
    {
        for (int r = c; r >= b; r--)
        {
            LuaValue value = Stack[@base + r];
            if (!value.IsString && !value.IsNumber)
                throw TypeError(p, pc, r, value, "concatenate");
        }
        if (c - b == 1)
            return string.Concat(Stack[@base + b].ToString(), Stack[@base + c].ToString());
        var text = new StringBuilder();
        for (int r = b; r <= c; r++)
            text.Append(Stack[@base + r].ToString());
        return text.ToString();
    }
}
