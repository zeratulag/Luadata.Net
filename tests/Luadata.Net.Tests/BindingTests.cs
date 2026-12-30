using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Xunit;

namespace Luadata.Net.Tests
{
    public class BindingTests
    {
        public class SceneConfig
        {
            public string Name { get; set; } = "untitled";
            public List<int> Levels { get; set; }
            public bool Enabled { get; set; }
            public string ReadOnly => Name;
            public int PrivateSetter { get; private set; }
            public static int Shared { get; set; }
            public string this[int index] { set => throw new InvalidOperationException(); }
        }

        public class Ambiguous
        {
            public int ID { get; set; }
            public int Id { get; set; }
        }

        public class HiddenProperty : SceneConfig
        {
            public new int Name { get; set; }
        }

        public class RejectValue
        {
            public int Value { set => throw new ArgumentException(); }
        }

        [Fact]
        public void T01_ReadsFileWithDefaultAndExplicitEncoding()
        {
            string path = Path.GetTempFileName();
            try
            {
                foreach (var encoding in new Encoding[] { null, Encoding.Unicode })
                {
                    File.WriteAllText(path, "return {name='meadow',levels={1,3,5},enabled=true}",
                        encoding ?? new UTF8Encoding(false));
                    var scene = LuaData.Read<SceneConfig>(path, encoding);
                    Assert.Equal("meadow", scene.Name);
                    Assert.Equal(new[] { 1, 3, 5 }, scene.Levels);
                    Assert.True(scene.Enabled);
                }
            }
            finally
            {
                File.Delete(path);
            }
        }

        [Fact]
        public void T02_CreatesIndependentNestedObjects()
        {
            var scenes = LuaData.Deserialize<List<SceneConfig>>("{{name='lake',levels={2,4}},{levels={1}}}");
            Assert.NotSame(scenes[0], scenes[1]);
            Assert.Equal("lake", scenes[0].Name);
            Assert.Equal(new[] { 2, 4 }, scenes[0].Levels);
            Assert.Equal("untitled", scenes[1].Name);
            Assert.Equal(1, Assert.Single(scenes[1].Levels));
            var nested = LuaData.Deserialize<Dictionary<string, SceneConfig[]>>("{items={{name=nil}}}");
            Assert.Null(Assert.Single(nested["items"]).Name);
        }

        [Fact]
        public void T03_PreservesSparseKeysAndRestoresDenseIndices()
        {
            const string sparse = "{[1]=120,[3]=450}";
            var scores = LuaData.Deserialize<Dictionary<int, int>>(sparse);
            Assert.Equal(450, scores[3]);
            Assert.False(scores.ContainsKey(2));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<int[]>(sparse));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<List<int>>(sparse));
            var dense = LuaData.Deserialize<Dictionary<int, int?>>("{nil,5}");
            Assert.Null(dense[1]);
            Assert.Equal(5, dense[2]);
            Assert.Equal(new int?[] { null, 5 }, LuaData.Deserialize<int?[]>("{nil,5}"));
        }

        [Fact]
        public void T04_PointsToOriginalKeyAndOneBasedIndex()
        {
            var error = Assert.Throws<LuaDataBindingException>(() =>
                LuaData.Deserialize<SceneConfig>("{levels={1,'bad'}}"));
            Assert.Equal("$.levels[2]", error.Path);
            Assert.Equal(typeof(int), error.TargetType);
            Assert.Equal(typeof(string), error.ActualType);
            var nested = Assert.Throws<LuaDataBindingException>(() =>
                LuaData.Deserialize<Dictionary<string, SceneConfig>>("{['a.b']={LEVELS={false}}}"));
            Assert.Equal("$[\"a.b\"].LEVELS[1]", nested.Path);
        }

        [Fact]
        public void T05_ChecksRangesAndNullability()
        {
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<int>("2147483648"));
            var error = Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<int>("nil"));
            Assert.Equal("$", error.Path);
            Assert.Null(error.ActualType);
            Assert.Contains("nil", error.Message);
            Assert.Null(LuaData.Deserialize<int?>("nil"));
            Assert.Equal(42, LuaData.Deserialize<int?>("42.0"));
            Assert.Equal(255, LuaData.Deserialize<byte>("255"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<byte>("256"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<uint>("-1"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<float>("1e200"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<long>("9223372036854775808.0"));
        }

        [Fact]
        public void T06_UsesOriginalSyntaxAndSingleValueRules()
        {
            Assert.Equal(2, LuaData.Deserialize<int>("return 2,3"));
            Assert.Throws<LuaDataParseException>(() => LuaData.Deserialize<int>("1,call()"));
            var original = LuaData.Deserialize("{1,nil,'x'}");
            Assert.Equal(original, LuaData.Deserialize<object>("{1,nil,'x'}"));
            Assert.IsType<long>(LuaData.Deserialize("1"));
        }

        [Theory]
        [InlineData("1.9")]
        [InlineData("true")]
        [InlineData("'42'")]
        [InlineData("{}")]
        public void RejectsInvalidIntegerConversions(string text)
        {
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<int>(text));
        }

        [Fact]
        public void BindsOnlyWritableInstancePropertiesAndHonorsDefaults()
        {
            var scene = LuaData.Deserialize<SceneConfig>(
                "{Unknown=1,ReadOnly='x',PrivateSetter=1,Shared=3,Item='ignored'}");
            Assert.Equal("untitled", scene.ReadOnly);
            Assert.Equal(0, scene.PrivateSetter);
            Assert.Equal(0, SceneConfig.Shared);
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<SceneConfig>("{1}"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<SceneConfig>("{name='a',[3]=2}"));
        }

        [Fact]
        public void PrefersExactNamesAndRejectsAmbiguity()
        {
            var result = LuaData.Deserialize<Ambiguous>("{ID=1,Id=2}");
            Assert.Equal(1, result.ID);
            Assert.Equal(2, result.Id);
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<Ambiguous>("{id=1}"));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<SceneConfig>("{Name='x',name='y'}"));
        }

        [Fact]
        public void RejectsHiddenPropertiesWithTheSameExactName()
        {
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<HiddenProperty>("{Name=1}"));
        }

        [Fact]
        public void SetterFailureKeepsTheOriginalCauseAndPath()
        {
            var error = Assert.Throws<LuaDataBindingException>(() =>
                LuaData.Deserialize<RejectValue>("{value=2}"));
            Assert.Equal("$.value", error.Path);
            Assert.IsType<ArgumentException>(error.InnerException);
        }

        [Fact]
        public void EmptyTableUsesTargetShape()
        {
            Assert.Empty(LuaData.Deserialize<List<int>>("{}"));
            Assert.Empty(LuaData.Deserialize<int[]>("{}"));
            Assert.Empty(LuaData.Deserialize<Dictionary<string, int>>("{}"));
            Assert.Equal("untitled", LuaData.Deserialize<SceneConfig>("{}").Name);
        }

        [Fact]
        public void NeverConvertsStringKeysToNumbersOrMergesDistinctKeys()
        {
            const string text = "{[1]='a',['1']='b'}";
            var map = LuaData.Deserialize<Dictionary<object, string>>(text);
            Assert.Equal("a", map[1L]);
            Assert.Equal("b", map["1"]);
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<Dictionary<string, string>>(text));
            Assert.Throws<LuaDataBindingException>(() => LuaData.Deserialize<Dictionary<int, string>>(text));
            Assert.Throws<LuaDataBindingException>(() =>
                LuaData.Deserialize<Dictionary<float, int>>("{[16777216]=1,[16777217]=2}"));
        }
    }
}
