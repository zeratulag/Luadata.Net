using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Luadata.Net
{
    /// <summary>按数据语法递归下降，所有偏移量均指向原始 UTF-16 文本。</summary>
    internal sealed class LuaParser
    {
        private readonly string _text;
        private int _position;

        internal LuaParser(string text)
        {
            _text = text;
        }

        private char Current => _position < _text.Length ? _text[_position] : '\0';

        internal object[] Parse()
        {
            SkipTrivia();
            if (StartsWith("return") && (_position + 6 == _text.Length ||
                                         !LuaSyntax.IsIdentifierPart(_text[_position + 6])))
                _position += 6;

            var values = new List<object>();
            do
            {
                values.Add(ReadValue(0));
                SkipTrivia();
            } while (Take(','));

            if (Take(';')) SkipTrivia();
            if (_position != _text.Length)
                throw Error("Expected a comma or the end of the document.");
            return values.ToArray();
        }

        private object ReadValue(int depth)
        {
            SkipTrivia();
            if (Current == '{')
            {
                if (depth >= LuaSyntax.MaxDepth)
                    throw Error("Maximum table depth exceeded.");
                return ReadTable(depth + 1);
            }
            if (Current == '"' || Current == '\'') return ReadString();
            if (IsDigit(Current) || Current == '.' || Current == '-') return ReadNumber();

            if (LuaSyntax.IsIdentifierStart(Current))
            {
                int start = _position;
                switch (ReadIdentifier())
                {
                    case "true": return true;
                    case "false": return false;
                    case "nil": return null;
                    default: throw Error("Expected a literal value.", start);
                }
            }
            throw Error("Expected a value.");
        }

        private object ReadTable(int depth)
        {
            _position++; // {
            SkipTrivia();
            if (Take('}')) return new List<object>();

            var fields = new Dictionary<object, object>();
            long next = 1;
            while (true)
            {
                object key = ReadOptionalKey() ?? next;
                fields[key] = ReadValue(depth);

                // 已分配的键不会删除，nil 也占位。补齐空缺后跳过后面的显式下标。
                if (key is long index && index == next)
                {
                    do { next++; } while (fields.ContainsKey(next));
                }

                SkipTrivia();
                if (Take('}')) break;
                if (!Take(',') && !Take(';'))
                    throw Error("Expected ',', ';' or '}' after a table field.");
                SkipTrivia();
                if (Take('}')) break;
            }

            // next 是最小未占用正整数，只有纯连续表恰有 next - 1 项。
            if (fields.Count != next - 1) return fields;
            var list = new List<object>(fields.Count);
            for (long i = 1; i < next; i++) list.Add(fields[i]);
            return list;
        }

        private object ReadOptionalKey()
        {
            object key;
            if (Take('['))
            {
                SkipTrivia();
                if (Current == '"' || Current == '\'') key = ReadString();
                else if (IsDigit(Current) || Current == '-' || Current == '.')
                    key = LuaSyntax.NormalizeKey(ReadNumber());
                else throw Error("Expected a string or numeric key.");

                SkipTrivia();
                if (!Take(']')) throw Error("Expected ']' after a table key.");
            }
            else if (LuaSyntax.IsIdentifierStart(Current))
            {
                int start = _position;
                string name = ReadIdentifier();
                if (LuaSyntax.IsKeyword(name))
                {
                    // true、false、nil 可能是匿名值，交给 ReadValue 处理关键字。
                    _position = start;
                    return null;
                }
                key = name;
            }
            else return null;

            SkipTrivia();
            if (!Take('=')) throw Error("Expected '=' after a table key.");
            return key;
        }

        private string ReadIdentifier()
        {
            int start = _position++;
            while (LuaSyntax.IsIdentifierPart(Current)) _position++;
            return _text.Substring(start, _position - start);
        }

        private object ReadNumber()
        {
            int start = _position;
            Take('-');
            bool digits = ReadDigits();
            bool hasPoint = Take('.');
            if (hasPoint) digits |= ReadDigits();
            if (!digits) throw Error("Expected a decimal digit.");

            bool hasExponent = Take('e') || Take('E');
            if (hasExponent)
            {
                if (!Take('+')) Take('-');
                if (!ReadDigits()) throw Error("Expected a digit in the exponent.");
            }

            string token = _text.Substring(start, _position - start);
            if (!hasPoint && !hasExponent)
            {
                if (long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long integer))
                    return integer;
                throw Error("Integer is outside the Int64 range.", start);
            }

            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)
                && !double.IsInfinity(real) && !double.IsNaN(real))
                return real;
            throw Error("Expected a finite Double.", start);
        }

        private static bool IsDigit(char c) => c >= '0' && c <= '9';

        private bool ReadDigits()
        {
            int start = _position;
            while (IsDigit(Current)) _position++;
            return _position != start;
        }

        private string ReadString()
        {
            char quote = _text[_position++];
            int start = _position;
            StringBuilder result = null;
            while (_position < _text.Length)
            {
                char c = Current;
                if (c == quote)
                {
                    int count = _position++ - start;
                    if (result == null) return _text.Substring(start, count);
                    return result.Append(_text, start, count).ToString();
                }
                if (c == '\r' || c == '\n') throw Error("Unescaped newline in a string.");
                if (c != '\\')
                {
                    _position++;
                    continue;
                }

                // 无转义时只截取一次，遇到首个转义才分配缓冲区。
                if (result == null) result = new StringBuilder();
                result.Append(_text, start, _position - start);
                _position++;
                switch (Current)
                {
                    case '\\':
                    case '\'':
                    case '"': result.Append(Current); break;
                    case 't': result.Append('\t'); break;
                    case 'r': result.Append('\r'); break;
                    case 'n':
                    case '\n': result.Append('\n'); break;
                    case '\r':
                        _position++;
                        if (Current != '\n') throw Error("Expected LF after escaped CR.");
                        result.Append('\n');
                        break;
                    default: throw Error("Expected a valid string escape.");
                }
                start = ++_position;
            }
            throw Error("Expected a closing quote.");
        }

        private void SkipTrivia()
        {
            while (true)
            {
                while (char.IsWhiteSpace(Current)) _position++;
                if (!StartsWith("--")) return;
                _position += 2;
                if (StartsWith("[["))
                {
                    int end = _text.IndexOf("]]", _position + 2, StringComparison.Ordinal);
                    if (end < 0) throw Error("Expected ']]' to close the block comment.", _text.Length);
                    _position = end + 2;
                }
                else
                {
                    if (StartsWith("[="))
                    {
                        int i = _position + 2;
                        while (i < _text.Length && _text[i] == '=') i++;
                        if (i < _text.Length && _text[i] == '[')
                            throw Error("Unsupported long comment delimiter.");
                    }
                    while (_position < _text.Length && Current != '\n' && Current != '\r') _position++;
                }
            }
        }

        private bool StartsWith(string token) =>
            _text.Length - _position >= token.Length &&
            string.CompareOrdinal(_text, _position, token, 0, token.Length) == 0;

        private bool Take(char expected)
        {
            if (Current != expected) return false;
            _position++;
            return true;
        }

        private LuaDataParseException Error(string message, int? offset = null) =>
            new LuaDataParseException(_text, offset ?? _position, message);
    }
}
