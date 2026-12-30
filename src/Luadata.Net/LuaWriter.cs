using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Luadata.Net
{
    internal sealed class LuaWriter
    {
        private readonly string _indent;
        private readonly int _indentLevel;
        private readonly StringBuilder _text = new StringBuilder();
        private readonly List<object> _path = new List<object>();

        internal LuaWriter(string indent, int indentLevel)
        {
            if (indentLevel < 0)
                throw new ArgumentOutOfRangeException(nameof(indentLevel));

            if (indent != null)
            {
                foreach (char c in indent)
                {
                    if (c != ' ' && c != '\t')
                        throw new ArgumentException("Indentation may contain only spaces and tabs.", nameof(indent));
                }
            }

            _indent = indent;
            _indentLevel = indentLevel;
        }

        internal string Write(object value)
        {
            AppendValue(value);
            return _text.ToString();
        }

        internal string WriteMany(object[] values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                if (i > 0)
                {
                    _text.Append(',');
                    AppendLine();
                }

                AppendValue(values[i]);
            }

            return _text.ToString();
        }

        private void AppendValue(object value)
        {
            switch (value)
            {
                case null:
                    _text.Append("nil");
                    break;
                case bool flag:
                    _text.Append(flag ? "true" : "false");
                    break;
                case string text:
                    AppendString(text);
                    break;
                case Array array when array.Rank != 1 || array.GetLowerBound(0) != 0:
                    throw new NotSupportedException("Only one-dimensional zero-based arrays are supported.");
                case IDictionary dictionary:
                    AppendTable(dictionary);
                    break;
                case IList list:
                    AppendTable(list);
                    break;
                default:
                    AppendNumber(ToNumber(value));
                    break;
            }
        }

        private static object ToNumber(object value)
        {
            if (value is double || value is float)
            {
                double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (double.IsNaN(number) || double.IsInfinity(number))
                    throw new ArgumentOutOfRangeException(nameof(value), "Expected a finite number.");
                return number;
            }

            if (value is ulong unsigned && unsigned > long.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(value), "Integer exceeds Int64.MaxValue.");

            if (value is int || value is long || value is uint || value is ulong ||
                value is byte || value is sbyte || value is short || value is ushort)
                return Convert.ToInt64(value, CultureInfo.InvariantCulture);

            throw new NotSupportedException($"Unsupported Lua data type: {value?.GetType().FullName ?? "null"}.");
        }

        private void AppendNumber(object number)
        {
            if (number is long integer)
            {
                _text.Append(integer.ToString(CultureInfo.InvariantCulture));
                return;
            }

            // 使用 17 位有效数字以兼容 .NET Framework，避免整值浮点数读回时变为 long。
            string literal = ((double)number).ToString("G17", CultureInfo.InvariantCulture);
            _text.Append(literal);
            if (literal.IndexOf('.') < 0 && literal.IndexOf('E') < 0)
                _text.Append(".0");
        }

        private void AppendString(string value)
        {
            _text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '\\': _text.Append("\\\\"); break;
                    case '"': _text.Append("\\\""); break;
                    case '\n': _text.Append("\\n"); break;
                    case '\r': _text.Append("\\r"); break;
                    case '\t': _text.Append("\\t"); break;
                    default: _text.Append(c); break;
                }
            }
            _text.Append('"');
        }

        private void AppendTable(ICollection table)
        {
            if (_path.Count == LuaSyntax.MaxDepth)
                throw new InvalidOperationException($"Table nesting exceeds {LuaSyntax.MaxDepth} levels.");

            // 只检查当前祖先链，允许同一个子表出现在多个字段中。
            foreach (object ancestor in _path)
            {
                if (ReferenceEquals(ancestor, table))
                    throw new InvalidOperationException("Circular reference in Lua table.");
            }

            _path.Add(table);
            _text.Append('{');
            if (table is IDictionary dictionary)
            {
                AppendFields(dictionary);
            }
            else
            {
                int index = 0;
                foreach (object item in table)
                {
                    AppendSeparator(index++);
                    AppendValue(item);
                }
            }
            _path.RemoveAt(_path.Count - 1);

            if (_indent != null && table.Count > 0)
            {
                _text.Append(',');
                AppendLine();
            }
            _text.Append('}');
        }

        private void AppendFields(IDictionary dictionary)
        {
            var keys = new HashSet<object>();
            bool implicitKey = true;
            foreach (DictionaryEntry field in dictionary)
            {
                object key = field.Key is string ? field.Key : LuaSyntax.NormalizeKey(ToNumber(field.Key));
                if (!keys.Add(key))
                    throw new ArgumentException("Multiple dictionary keys map to the same Lua key.", nameof(dictionary));

                AppendSeparator(keys.Count - 1);
                // 只省略开头连续的 1..k，后续匿名字段可能改变原下标。
                implicitKey = implicitKey && key is long index && index == keys.Count;
                if (!implicitKey)
                {
                    if (key is string name && LuaSyntax.IsBareKey(name))
                    {
                        _text.Append(name);
                    }
                    else
                    {
                        _text.Append('[');
                        AppendValue(key);
                        _text.Append(']');
                    }
                    _text.Append(_indent == null ? "=" : " = ");
                }

                AppendValue(field.Value);
            }
        }

        private void AppendSeparator(int index)
        {
            if (index > 0)
                _text.Append(',');
            AppendLine();
        }

        private void AppendLine()
        {
            if (_indent == null)
                return;

            _text.Append('\n');
            if (_indent.Length == 0)
                return;

            int level = checked(_indentLevel + _path.Count);
            for (int i = 0; i < level; i++)
                _text.Append(_indent);
        }
    }
}
