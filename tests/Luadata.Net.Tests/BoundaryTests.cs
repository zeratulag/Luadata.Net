using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using Xunit;

namespace Luadata.Net.Tests
{
    public class BoundaryTests
    {
        [Fact]
        public void OmitsKeysOnlyForTheInitialDensePrefix()
        {
            // 显式固定枚举顺序，避免不同目标框架的字典顺序差异。
            var data = new OrderedDictionary
            {
                { 1, "a" }, { 2L, "b" }, { "_k2", 10 }, { 3, 30 }, { 4, 40 }
            };
            Assert.Equal("{\"a\",\"b\",_k2=10,[3]=30,[4]=40}", LuaData.Serialize(data));
        }

        [Fact]
        public void AcceptsCommentsBetweenTokensAndEscapedLineBreaks()
        {
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize(
                "-- header\r\nreturn { [ --[[x]] 'key' ] = 'a\\\r\nb\\\nc\\'d', Key = 1. }; -- end"));
            Assert.Equal("a\nb\nc'd", map["key"]);
            Assert.Equal(1.0, map["Key"]);
        }

        [Fact]
        public void PreservesNumericKeyTypesNearInt64Boundary()
        {
            var map = Assert.IsType<Dictionary<object, object>>(LuaData.Deserialize(
                "{[-1]=1,[0]=2,[1.5]=3,[9223372036854775807]=4,[9223372036854775808.0]=5}"));
            Assert.Equal(1L, map[-1L]);
            Assert.Equal(2L, map[0L]);
            Assert.Equal(3L, map[1.5]);
            Assert.Equal(4L, map[long.MaxValue]);
            Assert.Equal(5L, map[9223372036854775808.0]);
        }

        [Fact]
        public void NormalizesAllIntegerWidthsToInt64()
        {
            var values = new object[]
            {
                (sbyte)-2, (byte)2, (short)-3, (ushort)3, -4, uint.MaxValue, long.MinValue, (ulong)long.MaxValue
            };
            var expected = new object[] { -2L, 2L, -3L, 3L, -4L, 4294967295L, long.MinValue, long.MaxValue };
            Assert.Equal(expected, LuaData.DeserializeMany(LuaData.SerializeMany(values)));
        }

        [Fact]
        public void RetainsFloatingPointTypeAndPrecision()
        {
            foreach (object value in new object[] { 1.0, 1.0f, 0.1f, Math.PI, -1.25e-15, double.MaxValue })
            {
                var result = Assert.IsType<double>(LuaData.Deserialize(LuaData.Serialize(value)));
                Assert.Equal(Convert.ToDouble(value), result);
            }
        }

        [Fact]
        public void RejectsOutOfRangeNumbersAndUnsupportedValues()
        {
            foreach (var value in new object[] { ulong.MaxValue, double.NaN, double.PositiveInfinity, float.NegativeInfinity })
                Assert.Throws<ArgumentOutOfRangeException>(() => LuaData.Serialize(value));

            var nonZeroBased = Array.CreateInstance(typeof(int), new[] { 2 }, new[] { 1 });
            foreach (var value in new object[] { 1m, DayOfWeek.Monday, new int[1, 2], nonZeroBased, new object() })
                Assert.Throws<NotSupportedException>(() => LuaData.Serialize(value));
        }

        [Fact]
        public void RejectsUnsupportedAndDuplicateNormalizedKeys()
        {
            var invalid = new Dictionary<object, object> { { true, 1 } };
            Assert.Throws<NotSupportedException>(() => LuaData.Serialize(invalid));
            var duplicate = new Dictionary<object, object> { { 1, "a" }, { 1.0, "b" } };
            Assert.Throws<ArgumentException>(() => LuaData.Serialize(duplicate));
        }

        [Fact]
        public void UsesStartingIndentLevelAcrossMultipleValues()
        {
            var values = new object[] { new Dictionary<string, int> { { "x", 1 } }, false };
            Assert.Equal("{\n\t\tx = 1,\n\t},\n\tfalse", LuaData.SerializeMany(values, "\t", 1));
        }

        [Fact]
        public void RejectsInvalidArguments()
        {
            Assert.Throws<ArgumentNullException>(() => LuaData.Deserialize(null));
            Assert.Throws<ArgumentNullException>(() => LuaData.DeserializeMany(null));
            Assert.Throws<ArgumentNullException>(() => LuaData.SerializeMany(null));
            Assert.Throws<ArgumentNullException>(() => LuaData.Read(null));
            Assert.Throws<ArgumentNullException>(() => LuaData.Write(null, 1));
            Assert.ThrowsAny<ArgumentException>(() => LuaData.Serialize(1, indentLevel: -1));
            Assert.ThrowsAny<ArgumentException>(() => LuaData.Serialize(1, indent: "\n"));
        }
    }
}
