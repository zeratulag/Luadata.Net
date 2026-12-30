using System;
using System.IO;
using System.Linq;
using System.Text;

namespace Luadata.Net
{
    /// <summary>在 Lua 数据文本与 .NET 标量、列表和字典之间转换，不执行脚本。</summary>
    public static class LuaData
    {
        // 读取时允许相同编码的前导标记，写出时默认省略 UTF-8 BOM。
        private static readonly Encoding DefaultReadEncoding = new UTF8Encoding(true, true);
        private static readonly Encoding DefaultWriteEncoding = new UTF8Encoding(false, true);

        /// <summary>将一个值写成 Lua 文本。数组作为单个表写出。</summary>
        /// <param name="value">要写出的值，null 写成 nil。</param>
        /// <param name="indent">每层的空格或制表符，null 表示紧凑格式。</param>
        /// <param name="indentLevel">初始缩进层级。</param>
        public static string Serialize(object value, string indent = null, int indentLevel = 0)
        {
            return new LuaWriter(indent, indentLevel).Write(value);
        }

        /// <summary>将至少一个顶层值写成以逗号分隔的 Lua 文本。</summary>
        public static string SerializeMany(object[] values, string indent = null, int indentLevel = 0)
        {
            if (values == null) throw new ArgumentNullException(nameof(values));
            if (values.Length == 0)
                throw new ArgumentException("Expected at least one top-level value.", nameof(values));

            return new LuaWriter(indent, indentLevel).WriteMany(values);
        }

        /// <summary>校验完整文档并返回第一个顶层值。nil 返回 null。</summary>
        /// <exception cref="LuaDataParseException">输入不符合支持的 Lua 数据语法。</exception>
        public static object Deserialize(string text)
        {
            return DeserializeMany(text)[0];
        }

        /// <summary>校验完整文档，将第一个顶层值绑定为指定类型。</summary>
        /// <exception cref="LuaDataParseException">Lua 数据语法错误。</exception>
        /// <exception cref="LuaDataBindingException">值无法绑定到目标类型。</exception>
        public static T Deserialize<T>(string text) => LuaBinder.Bind<T>(Deserialize(text));

        /// <summary>按出现顺序返回所有顶层值，保留 nil 的位置。</summary>
        /// <exception cref="LuaDataParseException">输入不符合支持的 Lua 数据语法。</exception>
        public static object[] DeserializeMany(string text)
        {
            if (text == null) throw new ArgumentNullException(nameof(text));
            return new LuaParser(text).Parse();
        }

        /// <summary>读取并校验整个文件，返回第一个顶层值。默认使用严格 UTF-8。</summary>
        public static object Read(string path, Encoding encoding = null)
        {
            return ReadMany(path, encoding)[0];
        }

        /// <summary>读取并校验整个文件，将第一个顶层值绑定为指定类型。默认使用严格 UTF-8。</summary>
        /// <exception cref="LuaDataParseException">Lua 数据语法错误。</exception>
        /// <exception cref="LuaDataBindingException">值无法绑定到目标类型。</exception>
        public static T Read<T>(string path, Encoding encoding = null) => LuaBinder.Bind<T>(Read(path, encoding));

        /// <summary>读取文件中的全部顶层值。默认使用严格 UTF-8。</summary>
        public static object[] ReadMany(string path, Encoding encoding = null)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));

            // .NET Framework 的 StreamReader 可能丢弃末尾的残缺字节。
            // 整段解码可强制检查 EOF，仅跳过当前编码的前导标记。
            encoding = encoding ?? DefaultReadEncoding;
            byte[] bytes = File.ReadAllBytes(path);
            byte[] preamble = encoding.GetPreamble();
            int start = bytes.Take(preamble.Length).SequenceEqual(preamble) ? preamble.Length : 0;
            return DeserializeMany(encoding.GetString(bytes, start, bytes.Length - start));
        }

        /// <summary>序列化一个值并覆盖文件。默认添加 return 前缀，使用无 BOM 的 UTF-8。</summary>
        public static void Write(string path, object value, string indent = null,
            string prefix = "return ", Encoding encoding = null)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (prefix == null) throw new ArgumentNullException(nameof(prefix));

            File.WriteAllText(path, prefix + Serialize(value, indent), encoding ?? DefaultWriteEncoding);
        }

        /// <summary>序列化多个顶层值并覆盖文件。默认添加 return 前缀，使用无 BOM 的 UTF-8。</summary>
        public static void WriteMany(string path, object[] values, string indent = null,
            string prefix = "return ", Encoding encoding = null)
        {
            if (path == null) throw new ArgumentNullException(nameof(path));
            if (prefix == null) throw new ArgumentNullException(nameof(prefix));

            File.WriteAllText(path, prefix + SerializeMany(values, indent), encoding ?? DefaultWriteEncoding);
        }
    }
}
