using System.Globalization;
using System.Text;

namespace WowLookup.Core.Lua;

/// <summary>
/// Reads Lua files that only hold data, like an addon's database files:
/// <code>
/// local _, ns = ...
/// ns.items = { [25] = "Worn Shortsword", [35] = { "Bent Staff", 2 } }
/// </code>
/// Every <c>name = value</c> or <c>ns.name = value</c> statement is collected; <c>local</c> lines are skipped.
/// It never runs code: anything that isn't plain data (functions, loops, maths) is reported as an error.
/// </summary>
public sealed class LuaDataReader
{
    private readonly string _text;
    private readonly string _source;
    private int _pos;

    private LuaDataReader(string text, string source)
    {
        _text = text;
        _source = source;
    }

    /// <summary>Read every assignment in a file. Keys are the assigned names without a leading "ns.", e.g. "items".</summary>
    public static Dictionary<string, object> ReadFile(string path) =>
        Parse(File.ReadAllText(path, Encoding.UTF8), Path.GetFileName(path));

    /// <summary>Read every assignment in Lua source text.</summary>
    public static Dictionary<string, object> Parse(string text, string source = "lua")
    {
        var reader = new LuaDataReader(text, source);
        return reader.ParseStatements();
    }

    /// <summary>Read a single Lua value, such as <c>{1, "a", x = true}</c>.</summary>
    public static object ParseValue(string text)
    {
        var reader = new LuaDataReader(text, "value");
        reader.SkipSpace();
        var value = reader.ReadValue() ?? throw reader.Error("expected a value");
        reader.SkipSpace();
        if (!reader.AtEnd) throw reader.Error("unexpected text after the value");
        return value;
    }

    private bool AtEnd => _pos >= _text.Length;
    private char Peek(int offset = 0) => _pos + offset < _text.Length ? _text[_pos + offset] : '\0';

    private Dictionary<string, object> ParseStatements()
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);

        // A UTF-8 byte order mark at the start is not part of the code.
        if (Peek() == '﻿') _pos++;

        while (true)
        {
            SkipSpace();
            if (AtEnd) break;
            if (Peek() == ';') { _pos++; continue; }

            var name = ReadName();
            if (name == "local")
            {
                // e.g. "local _, ns = ..." — set-up lines, not data.
                SkipToLineEnd();
                continue;
            }

            var path = new StringBuilder(name);
            SkipSpace();
            while (Peek() == '.')
            {
                _pos++;
                SkipSpace();
                path.Append('.').Append(ReadName());
                SkipSpace();
            }

            if (Peek() != '=' || Peek(1) == '=') throw Error($"expected '=' after '{path}'");
            _pos++;
            SkipSpace();

            var value = ReadValue();
            var key = path.ToString();
            if (key.StartsWith("ns.", StringComparison.Ordinal)) key = key[3..];
            if (value is null) result.Remove(key);
            else result[key] = value;
        }

        return result;
    }

    private object? ReadValue()
    {
        SkipSpace();
        var c = Peek();
        switch (c)
        {
            case '{':
                return ReadTable();
            case '"':
            case '\'':
                return ReadQuotedString();
            case '[' when Peek(1) == '[' || Peek(1) == '=':
                return ReadLongString();
            case '-' when Peek(1) != '-':
                _pos++;
                SkipSpace();
                // Cast each arm to object: otherwise C# picks double for the whole expression and -7 becomes -7.0.
                return ReadValue() switch
                {
                    long l => (object)(-l),
                    double d => (object)(-d),
                    _ => throw Error("'-' must be followed by a number"),
                };
        }

        if (char.IsDigit(c) || (c == '.' && char.IsDigit(Peek(1)))) return ReadNumber();

        if (IsNameStart(c))
        {
            var start = _pos;
            var word = ReadName();
            switch (word)
            {
                case "true": return true;
                case "false": return false;
                case "nil": return null;
            }
            _pos = start;
            throw Error($"'{word}' is code, not data");
        }

        throw Error(AtEnd ? "unexpected end of file" : $"unexpected '{c}'");
    }

    private LuaTable ReadTable()
    {
        _pos++; // {
        var table = new LuaTable();
        long nextIndex = 1;

        while (true)
        {
            SkipSpace();
            if (Peek() == '}') { _pos++; return table; }
            if (AtEnd) throw Error("table is missing its closing '}'");

            object key;
            object? value;

            if (Peek() == '[' && Peek(1) != '[' && Peek(1) != '=')
            {
                // [key] = value
                _pos++;
                SkipSpace();
                key = ReadValue() ?? throw Error("a table key can't be nil");
                SkipSpace();
                Expect(']');
                SkipSpace();
                Expect('=');
                value = ReadValue();
            }
            else if (IsNameStart(Peek()) && IsNamedField())
            {
                // name = value
                key = ReadName();
                SkipSpace();
                Expect('=');
                value = ReadValue();
            }
            else
            {
                // positional value
                key = nextIndex++;
                value = ReadValue();
            }

            table.Set(key, value);

            SkipSpace();
            if (Peek() == ',' || Peek() == ';') { _pos++; continue; }
            if (Peek() == '}') continue;
            throw Error("expected ',' or '}' in table");
        }
    }

    /// <summary>True when the name at the current position is followed by '=' (but not '==').</summary>
    private bool IsNamedField()
    {
        var save = _pos;
        ReadName();
        SkipSpace();
        var named = Peek() == '=' && Peek(1) != '=';
        _pos = save;
        return named;
    }

    private string ReadQuotedString()
    {
        var quote = _text[_pos++];
        var sb = new StringBuilder();
        while (true)
        {
            if (AtEnd) throw Error("string is missing its closing quote");
            var c = _text[_pos++];
            if (c == quote) return sb.ToString();
            if (c == '\n') throw Error("line break inside a quoted string");
            if (c != '\\') { sb.Append(c); continue; }

            if (AtEnd) throw Error("string ends after '\\'");
            var e = _text[_pos++];
            switch (e)
            {
                case 'n': sb.Append('\n'); break;
                case 't': sb.Append('\t'); break;
                case 'r': sb.Append('\r'); break;
                case 'a': sb.Append('\a'); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'v': sb.Append('\v'); break;
                case '\\': sb.Append('\\'); break;
                case '"': sb.Append('"'); break;
                case '\'': sb.Append('\''); break;
                case '\n': sb.Append('\n'); break;
                case 'z':
                    while (!AtEnd && char.IsWhiteSpace(Peek())) _pos++;
                    break;
                case 'x':
                {
                    var hex = Take(2);
                    sb.Append((char)int.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    break;
                }
                case 'u':
                {
                    Expect('{');
                    var start = _pos;
                    while (!AtEnd && Peek() != '}') _pos++;
                    var code = int.Parse(_text.AsSpan(start, _pos - start), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    Expect('}');
                    sb.Append(char.ConvertFromUtf32(code));
                    break;
                }
                default:
                    if (char.IsDigit(e))
                    {
                        // \ddd: a byte value. Collect consecutive escaped bytes and decode them as UTF-8.
                        var bytes = new List<byte>();
                        _pos--;
                        while (true)
                        {
                            var n = 0;
                            var digits = 0;
                            while (digits < 3 && char.IsDigit(Peek())) { n = n * 10 + (Peek() - '0'); _pos++; digits++; }
                            bytes.Add((byte)n);
                            if (Peek() == '\\' && char.IsDigit(Peek(1))) { _pos++; continue; }
                            break;
                        }
                        sb.Append(Encoding.UTF8.GetString(bytes.ToArray()));
                    }
                    else
                    {
                        throw Error($"unknown escape '\\{e}'");
                    }
                    break;
            }
        }
    }

    private string ReadLongString()
    {
        _pos++; // [
        var level = 0;
        while (Peek() == '=') { level++; _pos++; }
        Expect('[');
        if (Peek() == '\r') _pos++;
        if (Peek() == '\n') _pos++;

        var close = "]" + new string('=', level) + "]";
        var end = _text.IndexOf(close, _pos, StringComparison.Ordinal);
        if (end < 0) throw Error("long string is missing its closing bracket");
        var s = _text[_pos..end];
        _pos = end + close.Length;
        return s;
    }

    private object ReadNumber()
    {
        var start = _pos;
        if (Peek() == '0' && (Peek(1) == 'x' || Peek(1) == 'X'))
        {
            _pos += 2;
            while (Uri.IsHexDigit(Peek())) _pos++;
            return long.Parse(_text.AsSpan(start + 2, _pos - start - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        var isFloat = false;
        while (char.IsDigit(Peek())) _pos++;
        if (Peek() == '.') { isFloat = true; _pos++; while (char.IsDigit(Peek())) _pos++; }
        if (Peek() == 'e' || Peek() == 'E')
        {
            isFloat = true;
            _pos++;
            if (Peek() == '+' || Peek() == '-') _pos++;
            if (!char.IsDigit(Peek())) throw Error("bad number exponent");
            while (char.IsDigit(Peek())) _pos++;
        }

        var span = _text.AsSpan(start, _pos - start);
        if (!isFloat && long.TryParse(span, NumberStyles.None, CultureInfo.InvariantCulture, out var l)) return l;
        return double.Parse(span, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    private string ReadName()
    {
        if (!IsNameStart(Peek())) throw Error(AtEnd ? "unexpected end of file" : $"expected a name but found '{Peek()}'");
        var start = _pos;
        while (char.IsLetterOrDigit(Peek()) || Peek() == '_') _pos++;
        return _text[start.._pos];
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || c == '_';

    private void SkipSpace()
    {
        while (!AtEnd)
        {
            var c = Peek();
            if (char.IsWhiteSpace(c)) { _pos++; continue; }
            if (c == '-' && Peek(1) == '-')
            {
                _pos += 2;
                if (Peek() == '[')
                {
                    // Block comment --[[ ... ]] or --[==[ ... ]==]
                    var save = _pos;
                    _pos++;
                    var level = 0;
                    while (Peek() == '=') { level++; _pos++; }
                    if (Peek() == '[')
                    {
                        var close = "]" + new string('=', level) + "]";
                        var end = _text.IndexOf(close, _pos, StringComparison.Ordinal);
                        if (end < 0) throw Error("block comment is never closed");
                        _pos = end + close.Length;
                        continue;
                    }
                    _pos = save;
                }
                SkipToLineEnd();
                continue;
            }
            break;
        }
    }

    private void SkipToLineEnd()
    {
        while (!AtEnd && Peek() != '\n') _pos++;
    }

    private void Expect(char c)
    {
        if (Peek() != c) throw Error(AtEnd ? $"expected '{c}' but the file ended" : $"expected '{c}' but found '{Peek()}'");
        _pos++;
    }

    private string Take(int count)
    {
        if (_pos + count > _text.Length) throw Error("unexpected end of file");
        var s = _text.Substring(_pos, count);
        _pos += count;
        return s;
    }

    private FormatException Error(string message)
    {
        var line = 1;
        var column = 1;
        for (var i = 0; i < _pos && i < _text.Length; i++)
        {
            if (_text[i] == '\n') { line++; column = 1; }
            else column++;
        }
        return new FormatException($"{_source}, line {line}, column {column}: {message}");
    }
}
