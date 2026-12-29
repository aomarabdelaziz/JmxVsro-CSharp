using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace JmxVsro.Lua;

/// <summary>
/// Reads the one statement form the game hands to <c>DoString</c>: a call of a global function
/// with literal arguments, <c>Name(arg, ...)</c>, optionally followed by ';'. The literals are
/// read as the Lua 5.1 lexer reads them (llex.c): numbers (with an optional unary minus),
/// strings in ' or " with their escapes, nil, true and false.
/// </summary>
internal static class LuaCallSyntax
{
    private static readonly HashSet<string> Keywords =
    [
        "and", "break", "do", "else", "elseif", "end", "false", "for", "function", "if", "in",
        "local", "nil", "not", "or", "repeat", "return", "then", "true", "until", "while",
    ];

    public static bool TryParse(string text, [NotNullWhen(true)] out string? function,
        [NotNullWhen(true)] out LuaValue[]? args, [NotNullWhen(false)] out string? error)
    {
        function = null;
        args = null;
        var reader = new Reader(text);

        reader.SkipSpace();
        string? name = reader.ReadName();
        if (name is null || Keywords.Contains(name))
            return Fail(out error);
        reader.SkipSpace();
        if (!reader.Accept('('))
            return Fail(out error);

        var values = new List<LuaValue>();
        reader.SkipSpace();
        if (!reader.Accept(')'))
        {
            while (true)
            {
                reader.SkipSpace();
                if (!reader.TryReadLiteral(out LuaValue value))
                    return Fail(out error);
                values.Add(value);
                reader.SkipSpace();
                if (reader.Accept(')'))
                    break;
                if (!reader.Accept(','))
                    return Fail(out error);
            }
        }
        reader.SkipSpace();
        reader.Accept(';');
        reader.SkipSpace();
        if (!reader.AtEnd)
            return Fail(out error);

        function = name;
        args = [.. values];
        error = null;
        return true;
    }

    private static bool Fail(out string error)
    {
        error = "unsupported statement (only a call of a global function with literal arguments can run without a compiler)";
        return false;
    }

    private ref struct Reader(string text)
    {
        private readonly string _text = text;
        private int _position;

        public readonly bool AtEnd => _position >= _text.Length;

        private readonly char Peek(int offset = 0) =>
            _position + offset < _text.Length ? _text[_position + offset] : '\0';

        public void SkipSpace()
        {
            while (!AtEnd && Peek() is ' ' or '\t' or '\r' or '\n' or '\v' or '\f')
                _position++;
        }

        public bool Accept(char c)
        {
            if (Peek() != c || AtEnd)
                return false;
            _position++;
            return true;
        }

        public string? ReadName()
        {
            int start = _position;
            if (!(char.IsAsciiLetter(Peek()) || Peek() == '_'))
                return null;
            while (char.IsAsciiLetterOrDigit(Peek()) || Peek() == '_')
                _position++;
            return _text[start.._position];
        }

        public bool TryReadLiteral(out LuaValue value)
        {
            value = LuaValue.Nil;
            char c = Peek();
            if (c is '"' or '\'')
                return TryReadString(out value);
            if (c == '-')
            {
                _position++;
                SkipSpace();
                if (!TryReadNumber(out double negated))
                    return false;
                value = -negated;
                return true;
            }
            if (char.IsAsciiDigit(c) || (c == '.' && char.IsAsciiDigit(Peek(1))))
            {
                if (!TryReadNumber(out double number))
                    return false;
                value = number;
                return true;
            }
            switch (ReadName())
            {
                case "nil":
                    value = LuaValue.Nil;
                    return true;
                case "true":
                    value = LuaValue.True;
                    return true;
                case "false":
                    value = LuaValue.False;
                    return true;
                default:
                    return false;
            }
        }

        // read_numeral: digits and '.', an exponent with its sign, then any letters, digits or
        // '_', all handed to luaO_str2d.
        private bool TryReadNumber(out double number)
        {
            int start = _position;
            while (char.IsAsciiDigit(Peek()) || Peek() == '.')
                _position++;
            if ((Peek() | 0x20) == 'e')
            {
                _position++;
                if (Peek() is '+' or '-')
                    _position++;
            }
            while (char.IsAsciiLetterOrDigit(Peek()) || Peek() == '_')
                _position++;
            return LuaNumber.TryParse(_text[start.._position], out number);
        }

        // read_string: the escapes of llex.c (\a \b \f \n \r \t \v \\ \" \' \newline \ddd).
        private bool TryReadString(out LuaValue value)
        {
            value = LuaValue.Nil;
            char quote = _text[_position++];
            var builder = new StringBuilder();
            while (true)
            {
                if (AtEnd)
                    return false;
                char c = _text[_position++];
                if (c == quote)
                    break;
                if (c is '\n' or '\r')
                    return false; // unfinished string
                if (c != '\\')
                {
                    builder.Append(c);
                    continue;
                }
                if (AtEnd)
                    return false;
                char e = _text[_position++];
                switch (e)
                {
                    case 'a': builder.Append('\a'); break;
                    case 'b': builder.Append('\b'); break;
                    case 'f': builder.Append('\f'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'v': builder.Append('\v'); break;
                    case '\n':
                    case '\r':
                        builder.Append('\n');
                        break;
                    default:
                        if (!char.IsAsciiDigit(e))
                        {
                            builder.Append(e); // \\ \" \' and any other character stand for themselves
                            break;
                        }
                        int code = e - '0';
                        for (int digits = 1; digits < 3 && char.IsAsciiDigit(Peek()); digits++)
                            code = code * 10 + (_text[_position++] - '0');
                        if (code > byte.MaxValue)
                            return false; // escape sequence too large
                        builder.Append((char)code);
                        break;
                }
            }
            value = builder.ToString();
            return true;
        }
    }
}
