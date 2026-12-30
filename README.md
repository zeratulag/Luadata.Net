# Luadata.Net

用 C# 读写 Lua 数据文件，在 Lua table 和 .NET 集合之间转换。灵感来自 Python 的 [luadata](https://github.com/leafvmaple/luadata)。

> **开发中 · 尚未发布到 NuGet**
>
> 已实现字符串和文件读写，以及 `Deserialize<T>` 和 `Read<T>` 强类型读取。发布前还需完成宿主集成验收。详见 [PRD.md](https://github.com/zeratulag/Luadata.Net/blob/main/docs/PRD.md)。

## 从源码使用

在仓库根目录用 .NET 10 或更高版本的 SDK 构建并运行测试。Windows 会同时测试 .NET Framework 4.8 和 .NET 10，其他系统运行 .NET 10 测试。

```shell
dotnet build Luadata.Net.sln -c Release
dotnet test Luadata.Net.sln -c Release --no-build
```

在应用项目中添加对 `src/Luadata.Net/Luadata.Net.csproj` 的项目引用即可使用。以下 C# 片段省略了外围类和入口方法。使用 C# 7.3 时，将 `using` 指令放在文件顶部，其余语句放入 `Main` 方法。

## 读写配置文件

假设你有一个 `scene.lua`，想在 .NET 工具里改掉其中一个配置项。

```lua
return {
  name = "meadow",
  levels = {1, 3, 5},
  enabled = true,
}
```

```csharp
using System;
using System.Collections.Generic;
using Luadata.Net;

var scene = (Dictionary<object, object>)LuaData.Read("scene.lua");
var levels = (List<object>)scene["levels"];

Console.WriteLine(levels[0]);  // 1
scene["enabled"] = false;
LuaData.Write("scene.local.lua", scene, indent: "  ");
```

库只解析数据字面量，无需安装 Lua 或 Python。遇到函数调用、变量引用和表达式会报告错误。重新写出时会生成新的文本，原注释和排版不会保留。

## 读写字符串

```csharp
using System;
using System.Collections.Generic;
using Luadata.Net;

string text = LuaData.Serialize(new[] { "red", "blue" });
Console.WriteLine(text);  // {"red","blue"}

var colors = (List<object>)LuaData.Deserialize("return " + text);
Console.WriteLine(colors[1]);  // blue
```

`Serialize` 默认生成紧凑文本。传入 `indent: "  "` 使用两个空格缩进。`Write` 默认添加 `return ` 前缀，传入 `prefix: ""` 可省略。文件默认使用 UTF-8，也可以显式指定 `Encoding`。

## 数组、稀疏表和混合键

一个 table 读成什么集合，由最终的键决定。混合显式键和匿名元素时，匿名项按 Python `luadata` 的规则使用当前最小的未占用正整数。例如 `{[1]=10,20}` 读为 `[10,20]`，这与执行同一段 Lua 脚本的结果可能不同。以下结果均指 `LuaData.Deserialize` 的返回值。

| Lua 输入 | C# 结果 |
| --- | --- |
| `42`、`0.5`、`true`、`"hi"`、`nil` | 分别为 `long`、`double`、`bool`、`string`、`null` |
| `{}` | 空的 `List<object>` |
| `{[2]="b",[1]="a"}` | `List<object>`，依次为 `"a"`、`"b"` |
| `{[1]=10,[3]=30}` | `Dictionary<object, object>`，保留下标 `1L` 和 `3L` |
| `{name="lake",tags={"east"}}` | 字典，键 `"tags"` 对应一个列表 |
| `{[1]="a",["1"]="b"}` | 字典，数字键和字符串键分别保留 |

**列表用从零开始的 C# 下标，字典保留 Lua 的原键。** 读取字典中的整数键时请用 `long`。装箱后的 `int` 和 `long` 是不同的字典键。

```csharp
using System;
using System.Collections.Generic;
using Luadata.Net;

var map = (Dictionary<object, object>)LuaData.Deserialize("{[1]='a',['1']='b'}");
Console.WriteLine(map[1L]);   // a
Console.WriteLine(map["1"]);  // b
```

写入时可传入一维零基数组、`IList`、`IDictionary` 及其嵌套组合。数值支持 `long` 范围内的整数及有限 `float`、`double`。空字典和空列表都会写成 `{}`，读回时统一得到空列表。表内的 `nil` 在本库中保留为 `null` 占位，交给 Lua 运行时执行时可能形成空洞。

## 单个表和多个返回值

`{1,2}` 是一个表，`1,2` 是两个值。默认读取方法校验整段输入后只返回第一个值。要保留所有顶层值，请使用 `Many` 方法。

```csharp
using System;
using Luadata.Net;

string text = LuaData.SerializeMany(new object[] { 7, "ok" });
Console.WriteLine(text);  // 7,"ok"

object first = LuaData.Deserialize(text);      // 7L
object[] both = LuaData.DeserializeMany(text); // 7L 和 "ok"
```

| 操作 | Python luadata | Luadata.Net |
| --- | --- | --- |
| 对象与字符串互转 | `serialize`、`unserialize` | `Serialize`、`Deserialize` |
| 文件读写 | `read`、`write` | `Read`、`Write` |
| 多个顶层值 | 元组、`multival=True` | `SerializeMany`、`DeserializeMany`、`ReadMany`、`WriteMany` |

## 格式错误

```csharp
using System;
using Luadata.Net;

try
{
    LuaData.Deserialize("return {1, 2");
}
catch (LuaDataParseException ex)
{
    Console.WriteLine($"第 {ex.Line} 行，第 {ex.Column} 列，{ex.Message}");
}
```

缺少右括号、缺少分隔符、字符串未结束或存在多余内容时，解析会失败。行号和列号从 1 开始。文件访问异常由调用方单独处理。

## 直接读取为 T

使用 `Deserialize<T>` 从字符串读取，或使用 `Read<T>` 从文件读取。下面的示例沿用开头的 `scene.lua`。

```csharp
using System;
using System.Collections.Generic;
using Luadata.Net;

public sealed class SceneConfig
{
    public string Name { get; set; }
    public List<int> Levels { get; set; }
    public bool Enabled { get; set; }
}

public static class Example
{
    public static void Main()
    {
        SceneConfig scene = LuaData.Read<SceneConfig>("scene.lua");
        Console.WriteLine(scene.Levels[0]);  // 1

        var preview = LuaData.Deserialize<SceneConfig>(
            "{name='lake',levels={2,4},enabled=false}");
        Console.WriteLine(preview.Name);  // lake

        var scores = LuaData.Deserialize<Dictionary<int, int>>("{[1]=120,[3]=450}");
        Console.WriteLine(scores[3]);  // 450
    }
}
```

泛型入口与普通读取方法使用相同的语法和文件编码规则，校验完整输入后绑定第一个顶层值。

- 支持标量、可空值类型、一维数组、`List<T>`、`Dictionary<TKey,TValue>` 和具有公共无参构造函数的类，可递归组合。类只绑定公共可写实例属性。属性名先精确匹配，再尝试忽略大小写的唯一匹配。未识别的字符串键会被忽略，缺失属性保留默认值。
- `{}` 根据目标类型创建空集合或默认对象。带空洞的表应使用字典接收。连续表绑定到整数键字典时，下标从 1 开始。数字键不会转换为字符串键。
- 显式 `nil` 只可赋给引用类型或可空值类型。数字转为整数时会检查小数部分和范围。字符串和布尔值不会自动转换为数字。
- 语法有效但类型不匹配时抛出 `LuaDataBindingException`。例如将 `{levels={1,"bad"}}` 读成 `SceneConfig` 时，`Path` 为 `$.levels[2]`，`TargetType` 为 `Int32`，`ActualType` 为 `String`。原始值为 `nil` 时 `ActualType` 为 `null`。
- 写出仍使用标量、列表和字典。直接序列化任意配置类暂未支持。

## 支持范围与来源

- 库面向 `netstandard2.0`，可在 .NET Framework 4.8 和现代 .NET 使用，无第三方运行时依赖。最多同时嵌套 128 层表，文件整体读入内存。
- 以 [Python luadata 1.0.5](https://pypi.org/project/luadata/1.0.5/) 的数据转换行为为基准，独立编写 C# 实现。兼容目标是数据含义，输出文本可能因转义、保留字或键顺序不同而有差异。
- 1.0 发布前须在现有 .NET Framework 4.8 配装计算器中替换旧 Lua table 解析器，验证配装码导入、数据库装分读取和数据回写，比较迁移前后的正确性与性能。
- 适用于配置、存档和工具导出的 Lua 数据。完整 Lua 脚本、压缩封装和业务对象映射由应用自行处理。
- 上游 [leafvmaple/luadata](https://github.com/leafvmaple/luadata) 使用 [BSD-3-Clause](https://github.com/leafvmaple/luadata/blob/master/LICENSE)。本项目使用 [BSD-3-Clause](https://github.com/zeratulag/Luadata.Net/blob/main/LICENSE)。
