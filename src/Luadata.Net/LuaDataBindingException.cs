using System;

namespace Luadata.Net
{
    /// <summary>Lua 数据语法有效，但指定位置的值无法绑定到目标类型。</summary>
    public sealed class LuaDataBindingException : InvalidCastException
    {
        /// <summary>从 $ 开始的输入路径，保留原始键名及从 1 开始的表下标。</summary>
        public string Path { get; }

        /// <summary>出错位置要求的 .NET 类型。</summary>
        public Type TargetType { get; }

        /// <summary>解析后值的类型，Lua nil 对应 null。</summary>
        public Type ActualType { get; }

        internal LuaDataBindingException(string path, Type targetType, object value,
            string reason = "Incompatible value.", Exception innerException = null)
            : base($"Cannot bind {value?.GetType().Name ?? "nil"} to {targetType} at {path}. {reason}",
                innerException)
        {
            Path = path;
            TargetType = targetType;
            ActualType = value?.GetType();
        }
    }
}
