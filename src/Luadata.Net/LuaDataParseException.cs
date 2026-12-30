using System;

namespace Luadata.Net
{
    /// <summary>Lua 数据格式错误，位置按 UTF-16 码元计算。</summary>
    public sealed class LuaDataParseException : FormatException
    {
        /// <summary>从 0 开始的偏移量，输入结束时等于字符串长度。</summary>
        public int Offset { get; }

        /// <summary>从 1 开始的行号，CRLF 视作一次换行。</summary>
        public int Line { get; }

        /// <summary>从 1 开始的列号。</summary>
        public int Column { get; }

        internal LuaDataParseException(string text, int offset, string message)
            : base(message)
        {
            Offset = offset;
            int line = 1;
            int lineStart = 0;
            for (int i = 0; i < offset; i++)
            {
                if (text[i] == '\r')
                {
                    if (i + 1 < offset && text[i + 1] == '\n') i++;
                }
                else if (text[i] != '\n')
                {
                    continue;
                }
                line++;
                lineStart = i + 1;
            }
            Line = line;
            Column = offset - lineStart + 1;
        }
    }
}
