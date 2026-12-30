using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace Luadata.Net.Tests
{
    public class FileTests : IDisposable
    {
        // xUnit 为每条用例创建一个实例，避免并发测试共用文件。
        private readonly string _path = Path.GetTempFileName();

        public void Dispose()
        {
            File.Delete(_path);
        }

        [Fact]
        public void N07_DefaultFilesUseUtf8WithoutBomAndNoFinalNewline()
        {
            LuaData.Write(_path, new[] { 1, 2 });
            Assert.Equal(Encoding.UTF8.GetBytes("return {1,2}"), File.ReadAllBytes(_path));
            Assert.Equal(new object[] { 1L, 2L }, Assert.IsType<List<object>>(LuaData.Read(_path)));

            LuaData.WriteMany(_path, new object[] { 1, "二", null });
            Assert.Equal(Encoding.UTF8.GetBytes("return 1,\"二\",nil"), File.ReadAllBytes(_path));
            Assert.Equal(1L, LuaData.Read(_path));
            Assert.Equal(new object[] { 1L, "二", null }, LuaData.ReadMany(_path));
        }

        [Fact]
        public void N07_PreservesCustomPrefixesAndOriginalFileOnSerializationFailure()
        {
            LuaData.Write(_path, true, prefix: "");
            Assert.Equal("true", File.ReadAllText(_path, Encoding.UTF8));
            LuaData.WriteMany(_path, new object[] { 1, 2 }, prefix: "-- values\nreturn ");
            Assert.Equal("-- values\nreturn 1,2", File.ReadAllText(_path, Encoding.UTF8));
            Assert.Throws<NotSupportedException>(() => LuaData.Write(_path, new object()));
            Assert.Throws<NotSupportedException>(() => LuaData.WriteMany(_path, new object[] { 1, new object() }));
            Assert.Equal("-- values\nreturn 1,2", File.ReadAllText(_path, Encoding.UTF8));
        }

        [Fact]
        public void N10_DefaultReaderAllowsUtf8BomAndRejectsInvalidBytes()
        {
            File.WriteAllText(_path, "return '中文'", new UTF8Encoding(true));
            Assert.Equal("中文", LuaData.Read(_path));

            // 无效字节放在引号内，避免语法错误掩盖了解码器替换行为。
            File.WriteAllBytes(_path, new byte[] { 0x22, 0xff, 0x22 });
            Assert.Throws<DecoderFallbackException>(() => LuaData.Read(_path));
            Assert.Throws<DecoderFallbackException>(() => LuaData.ReadMany(_path));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void N10_RejectsTruncatedUtf8AfterAValidValue(bool withBom)
        {
            // 已有完整数字，若解码器在 EOF 丢弃残缺字节，语法检查无法发现。
            var bytes = new List<byte>();
            if (withBom) bytes.AddRange(new UTF8Encoding(true).GetPreamble());
            bytes.AddRange(new byte[] { 0x31, 0xe2, 0x80 });
            File.WriteAllBytes(_path, bytes.ToArray());
            Assert.Throws<DecoderFallbackException>(() => LuaData.Read(_path));
        }

        [Fact]
        public void N10_RespectsExplicitEncodingWithoutBom()
        {
            var encoding = new UnicodeEncoding(false, false, true);
            LuaData.Write(_path, "中文", encoding: encoding);
            Assert.Equal(encoding.GetBytes("return \"中文\""), File.ReadAllBytes(_path));
            Assert.Equal("中文", LuaData.Read(_path, encoding));

            var values = new object[] { "甲", "乙" };
            LuaData.WriteMany(_path, values, encoding: encoding);
            Assert.Equal(values, LuaData.ReadMany(_path, encoding));
        }

        [Fact]
        public void MissingFileKeepsOriginalExceptionType()
        {
            File.Delete(_path);
            Assert.Throws<FileNotFoundException>(() => LuaData.Read(_path));
        }
    }
}
