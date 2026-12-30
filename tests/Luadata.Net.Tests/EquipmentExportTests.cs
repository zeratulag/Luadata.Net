using System.Collections.Generic;
using Xunit;

namespace Luadata.Net.Tests
{
    public class EquipmentExportTests
    {
        public sealed class Item
        {
            public int NPos { get; set; }
            public int? DwTabIndex { get; set; }
            public int? DwTabSubIndex { get; set; }
            public int? NStrengthLevel { get; set; }
            public int[] ADiamondEnchant { get; set; }
        }

        [Fact]
        public void PreservesMissingEmptyAndPopulatedEquipmentFields()
        {
            // 合成茗伊导出结构，覆盖只有位置的记录、空镶嵌列表和重复镶嵌值。
            const string text =
                "{{nStrengthLevel=4,dwTabSubIndex=-1,nPos=4,dwTabIndex=101,aDiamondEnchant={21,21,35}}," +
                "{nPos=1}," +
                "{nPos=23,nStrengthLevel=0,dwTabIndex=102,aDiamondEnchant={}}}";

            var raw = LuaData.Deserialize(text);
            Assert.Equal(text, LuaData.Serialize(raw));
            var items = LuaData.Deserialize<List<Item>>(text);
            Assert.Equal(3, items.Count);
            Assert.Equal(4, items[0].NPos);
            Assert.Equal(101, items[0].DwTabIndex);
            Assert.Equal(-1, items[0].DwTabSubIndex);
            Assert.Equal(new[] { 21, 21, 35 }, items[0].ADiamondEnchant);
            Assert.Equal(1, items[1].NPos);
            Assert.Null(items[1].DwTabIndex);
            Assert.Null(items[1].NStrengthLevel);
            Assert.Null(items[1].ADiamondEnchant);
            Assert.Equal(23, items[2].NPos);
            Assert.Equal(0, items[2].NStrengthLevel);
            Assert.Empty(items[2].ADiamondEnchant);
        }
    }
}
