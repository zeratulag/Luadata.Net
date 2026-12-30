using System;

namespace Luadata.Net
{
    internal static class LuaSyntax
    {
        internal const int MaxDepth = 128;

        internal static bool IsIdentifierStart(char c) =>
            c == '_' || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');

        internal static bool IsIdentifierPart(char c) =>
            IsIdentifierStart(c) || (c >= '0' && c <= '9');

        internal static bool IsKeyword(string name)
        {
            switch (name)
            {
                case "and": case "break": case "do": case "else": case "elseif":
                case "end": case "false": case "for": case "function": case "goto":
                case "if": case "in": case "local": case "nil": case "not": case "or":
                case "repeat": case "return": case "then": case "true": case "until":
                case "while":
                    return true;
                default:
                    return false;
            }
        }

        internal static bool IsBareKey(string key)
        {
            if (key.Length == 0 || !IsIdentifierStart(key[0])) return false;
            for (int i = 1; i < key.Length; i++)
            {
                if (!IsIdentifierPart(key[i])) return false;
            }
            return !IsKeyword(key);
        }

        internal static object NormalizeKey(object key)
        {
            // long.MaxValue 转为 double 会舍入到 2^63，故使用开区间上界。
            if (key is double d && d >= long.MinValue && d < 9223372036854775808.0 &&
                d == Math.Truncate(d))
            {
                return (long)d;
            }
            return key;
        }
    }
}
