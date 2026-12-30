using System.Collections.Generic;
using Xunit;

namespace Luadata.Net.Tests
{
    // PRD 6.1，期望值取自固定兼容样例，不依赖本机 Python。
    public class CompatibilityTests
    {
        [Fact]
        public void C01_ReturnsOneTableWithoutAnExtraRoot()
        {
            var rows = Assert.IsType<List<object>>(LuaData.Deserialize("return {{name=\"a\",levels={1,3}}}"));
            var row = Assert.IsType<Dictionary<object, object>>(Assert.Single(rows));
            Assert.Equal("a", row["name"]);
            Assert.Equal(new object[] { 1L, 3L }, Assert.IsType<List<object>>(row["levels"]));
        }

        [Fact]
        public void C02_PreservesSparseKeys()
        {
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize("{[1]=123,[3]=456}"));
            Assert.Equal(123L, map[1L]);
            Assert.Equal(456L, map[3L]);
            Assert.DoesNotContain(2L, map.Keys);
        }

        [Fact]
        public void C03_OrdersDenseTablesByIndex()
        {
            var list = Assert.IsType<List<object>>(LuaData.Deserialize("{[2]=456,[1]=123}"));
            Assert.Equal(new object[] { 123L, 456L }, list);
        }

        [Fact]
        public void C04_AnonymousFieldSkipsPreviouslyFilledIndices()
        {
            var list = Assert.IsType<List<object>>(LuaData.Deserialize("{10,[3]=30,[2]=20,40}"));
            Assert.Equal(new object[] { 10L, 20L, 30L, 40L }, list);
        }

        [Fact]
        public void C05_ChildKeysAreIndependentOfParentKeys()
        {
            var map = Assert.IsType<Dictionary<object, object>>(
                LuaData.Deserialize("{[\"id\"]=3,child={[1]=101,[2]=102}}"));
            Assert.Equal(3L, map["id"]);
            Assert.Equal(new object[] { 101L, 102L }, Assert.IsType<List<object>>(map["child"]));
        }

        [Fact]
        public void C06_PreservesNumericAndTextKeysSeparately()
        {
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize("{[1]=\"a\",[\"1\"]=\"b\"}"));
            Assert.Equal("a", map[1L]);
            Assert.Equal("b", map["1"]);
        }

        [Fact]
        public void C07_AllowsCommentsAnonymousBooleansAndTrailingComma()
        {
            var list = Assert.IsType<List<object>>(LuaData.Deserialize("{--[[ok]]true,false,\"--\",}"));
            Assert.Equal(new object[] { true, false, "--" }, list);
        }

        [Fact]
        public void C08_DistinguishesMultipleReturnsFromOneTable()
        {
            const string text = "return 7,\"ok\"";
            var values = new object[] { 7L, "ok" };
            Assert.Equal(7L, LuaData.Deserialize(text));
            Assert.Equal(values, LuaData.DeserializeMany(text));
            Assert.Equal("7,\"ok\"", LuaData.SerializeMany(values));
            Assert.Equal("{7,\"ok\"}", LuaData.Serialize(values));
            Assert.Equal(values, Assert.IsType<List<object>>(Assert.Single(LuaData.DeserializeMany("{7,'ok'}"))));
        }

        [Fact]
        public void C09_EmitsCompactOrIndentedTable()
        {
            var colors = new[] { "red", "blue" };
            Assert.Equal("{\"red\",\"blue\"}", LuaData.Serialize(colors));
            Assert.Equal("{\n  \"red\",\n  \"blue\",\n}", LuaData.Serialize(colors, indent: "  "));
        }

        [Theory]
        [InlineData("{1,2")]
        [InlineData("{1 2}")]
        [InlineData("{1,,}")]
        [InlineData("{'unfinished}")]
        [InlineData("{1} --[[unfinished")]
        public void C10_RejectsIncompleteOrMalformedTables(string text)
        {
            Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize(text));
        }
    }
}
