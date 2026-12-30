using System;
using System.Collections.Generic;
using System.Globalization;
using Xunit;

namespace Luadata.Net.Tests
{
    // PRD 6.2，文件读写用例 N07 和 N10 见 FileTests。
    public class DataTests
    {
        [Fact]
        public void N01_NilPreservesSlotsAndKeys()
        {
            Assert.Null(LuaData.Deserialize("nil"));
            var list = Assert.IsType<List<object>>(LuaData.Deserialize("{1,nil,3}"));
            Assert.Equal(new object[] { 1L, null, 3L }, list);
            Assert.Equal("{1,nil,3}", LuaData.Serialize(list));
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize("{x=nil}"));
            Assert.Null(map["x"]);
            Assert.Equal("{x=nil}", LuaData.Serialize(map));
            Assert.Equal(new object[] { null, 2L }, LuaData.DeserializeMany("nil,2"));
            Assert.Equal("nil", LuaData.SerializeMany(new object[] { null }));
        }

        [Fact]
        public void N02_NormalizesKeysBeforeDecidingTableShape()
        {
            var list = Assert.IsType<List<object>>(LuaData.Deserialize("{[1]=1,[1.0]=2}"));
            Assert.Equal(2L, Assert.Single(list));
            var sparse = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize("{[1000000000]=1}"));
            Assert.Single(sparse);
            Assert.Equal(1L, sparse[1000000000L]);
        }

        [Theory]
        [InlineData("end")]
        [InlineData("中文")]
        [InlineData("x y")]
        [InlineData("1")]
        public void N03_QuotesNonIdentifierKeysAndEscapesStrings(string key)
        {
            const string value = "字\"\\\t\r\n";
            var text = LuaData.Serialize(new Dictionary<string, string> { { key, value } });
            Assert.Equal("{[\"" + key + "\"]=\"字\\\"\\\\\\t\\r\\n\"}", text);
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize(text));
            Assert.Equal(value, map[key]);
        }

        [Fact]
        public void N04_UsesInvariantNumberFormat()
        {
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("fr-FR");
                var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize("{x=1e-3;y=-.5;}"));
                Assert.Equal(0.001, map["x"]);
                Assert.Equal(-0.5, map["y"]);
                Assert.Equal("-0.5", LuaData.Serialize(map["y"]));
                Assert.Equal(0.001, LuaData.Deserialize(LuaData.Serialize(map["x"])));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
            }
        }

        [Theory]
        [InlineData("1,call()")]
        [InlineData("returnValue")]
        [InlineData("{v=1+2}")]
        [InlineData("1e")]
        [InlineData("9223372036854775808")]
        [InlineData("-9223372036854775809")]
        [InlineData("1e999")]
        [InlineData("NaN")]
        [InlineData("0xff")]
        [InlineData("1,")]
        [InlineData("true false")]
        [InlineData("false1")]
        [InlineData("1;2")]
        [InlineData("{end=1}")]
        [InlineData("{中文=1}")]
        [InlineData("{[true]=2}")]
        [InlineData("{[nil]=2}")]
        [InlineData("{[{}]=2}")]
        [InlineData("{[1]2}")]
        [InlineData("{key=}")]
        [InlineData("'bad\\q'")]
        [InlineData("'bad\nline'")]
        [InlineData("return -- no value")]
        [InlineData(" -- comment only")]
        public void N05_RejectsInvalidDocumentsEvenInSingleValueMode(string text)
        {
            Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize(text));
            Assert.Throws<LuaDataParseException>(() => LuaData.DeserializeMany(text));
        }

        [Theory]
        [InlineData("{1,2", 4, 1, 5)]
        [InlineData("{\r\n  x = }", 9, 2, 7)]
        [InlineData("{'😀',x=}", 8, 1, 9)]
        public void N06_ReportsUtf16OffsetsAndOneBasedLocations(string text, int offset, int line, int column)
        {
            var error = Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize(text));
            Assert.Equal(offset, error.Offset);
            Assert.Equal(line, error.Line);
            Assert.Equal(column, error.Column);
        }

        [Fact]
        public void N08_DistinguishesEmptyTableFromMissingInput()
        {
            Assert.Empty(Assert.IsType<List<object>>(LuaData.Deserialize("{}")));
            var text = LuaData.Serialize(new Dictionary<string, int>(), indent: "\t");
            Assert.Equal("{}", text);
            Assert.Empty(Assert.IsType<List<object>>(LuaData.Deserialize(text)));
            Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize(""));
            Assert.Throws<ArgumentException>(() => LuaData.SerializeMany(Array.Empty<object>()));
        }

        [Fact]
        public void N09_EnforcesTableDepthOnBothPaths()
        {
            string text = new string('{', 128) + "1" + new string('}', 128);
            var tree = LuaData.Deserialize(text);
            Assert.Equal(text, LuaData.Serialize(tree));
            Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize("{" + text + "}"));
            Assert.Throws<InvalidOperationException>(() => LuaData.Serialize(new[] { tree }));
        }

        [Fact]
        public void N09_DetectsCyclesButAllowsSharedChildren()
        {
            var children = new List<object>();
            var parent = new Dictionary<string, object> { { "items", children } };
            children.Add(parent);
            Assert.Throws<InvalidOperationException>(() => LuaData.Serialize(parent));
            children.Clear();
            Assert.Equal("{{},{}}", LuaData.Serialize(new[] { children, children }));
        }
    }
}
