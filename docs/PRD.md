# Luadata.Net 产品需求文档

**状态**　基础读写与泛型读取已实现，尚未完成计算器集成验收或公开发布。面向使用 C# 处理 Lua 数据的开发者。面向使用者的示例见 [README.md](../README.md)。

## 1. 产品目标与版本边界

开发者可以在没有 Lua 运行时的 .NET 程序里读取配置或导出数据，修改内容，再写回可读的 Lua 文本。项目独立开源，通过 NuGet 分发。用 C# 从零实现，既有应用中的解析器只用于收集失败样例和建立对照基线，不移植其代码或内部状态设计。

| 阶段 | 用户能完成的事 | 完成条件 |
| --- | --- | --- |
| 1.0 基础读写 | 像 Python `luadata` 一样在字符串、文件和原生数据之间转换，保留混合键与多值 | 第 6 节全部用例（含计算器替换验收）与第 8 节的包验证全部通过 |
| 强类型读取（已实现） | 像使用 JSON 库一样直接读成 `T`，无需手动拆字典 | 第 7 节的泛型用例通过，原有调用与返回类型保持兼容 |

首版只处理数据。排除执行 Lua、表达式求值、变量赋值、模块加载、保留注释的原位编辑、压缩与 Base64、数据库访问、特定业务模型、任意对象反射序列化。泛型读取不以支持任意对象写出为前提。

## 2. 基础读写 API

包名、程序集和命名空间使用 `Luadata.Net`，公开静态类为 `LuaData`。以下为签名清单，按 C# 7.3 展示。`object` 和集合元素均可表示 `null`，键不可为空。`Encoding` 来自 `System.Text`。

```csharp
string Serialize(object value, string indent = null, int indentLevel = 0);
object Deserialize(string text);
object Read(string path, Encoding encoding = null);
void Write(string path, object value, string indent = null,
           string prefix = "return ", Encoding encoding = null);

string SerializeMany(object[] values, string indent = null, int indentLevel = 0);
object[] DeserializeMany(string text);
object[] ReadMany(string path, Encoding encoding = null);
void WriteMany(string path, object[] values, string indent = null,
               string prefix = "return ", Encoding encoding = null);
```

- 单值方法读取第一个顶层值，校验其余全部输入。`Deserialize("{1}")` 返回一层列表。`DeserializeMany("{1}")` 返回只含该列表的数组。
- `Serialize(new object[] {1, 2})` 写成 `{1,2}`。`SerializeMany(new object[] {1, 2})` 写成 `1,2`。空的多值序列抛 `ArgumentException`，单个 `null` 可以作为一个值。
- 字符串 API 直接处理 .NET 字符，编码仅在文件边界使用。所有入口共享同一套语法和键规则。调用之间不共享可变解析状态。
- 解析层只识别数据，不推断业务类型。保留键类型、数值种类和显式空值。泛型绑定可以先消费同一棵数据树，无需再解析文本或中转 JSON。

## 3. 输入语言

```text
document = [ "return" ] value { "," value } [ ";" ] EOF
value    = "nil" | "true" | "false" | number | string | table
table    = "{" [ field { sep field } [ sep ] ] "}"
field    = identifier "=" value | "[" key "]" "=" value | value
key      = string | number
sep      = "," | ";"
```

- 词法单元之间允许空白、`--` 行注释和 `--[[...]]` 块注释。字符串内的注释标记按原文处理。`return` 只在文档开头作为完整关键字识别。空白、仅注释、只有 `return` 均报错。
- 裸键匹配 `[A-Za-z_][A-Za-z0-9_]*`，排除 [Lua 5.4 关键字](https://www.lua.org/manual/5.4/manual.html#3.1)。中文、带空格、保留字等键用方括号加引号。布尔值可作匿名元素，不作键。
- 支持单、双引号短字符串，识别 `\\`、`\"`、`\'`、`\n`、`\r`、`\t` 和反斜杠接实际换行（LF 或 CRLF 读为 LF）。拒绝未知转义、未转义换行和未闭合字符串。首版不支持长括号字符串和带等号的长注释。
- 支持带可选负号的十进制整数、小数和科学计数法，包括 `-.5`、`1.`、`1e-3`。整数使用 `Int64`，带小数点或指数使用有限 `Double`，解析和写出均使用不变区域性。拒绝整数溢出、无穷、NaN、十六进制和残缺数字。
- 拒绝函数、算术、变量引用、重复分隔符、缺失分隔符以及未消费的尾随文本。任何输入均不交给脚本解释器。

### 3.1 表与下标

1. 每个表独立记录键。显式键按实际值写入。匿名项使用当前最小的未占用正整数，从 `1` 开始。补齐空缺后跳过已经占用的下标。该混排约定跟随 Python `luadata`，与 [Lua 构造器按匿名字段顺序编号](https://www.lua.org/manual/5.4/manual.html#3.4.9) 的规则有差异。
2. 字符串键按序号区分大小写。数字键中，能精确表示为 `long` 的整数值统一为 `long`，其余为有限 `double`。`[1]` 和 `[1.0]` 同键，`["1"]` 独立。重复键按文本顺序以后值为准。
3. 表闭合后，若最终键集恰为 `1..N`，按键升序返回 `List<object>`，空表归入此类。其余返回 `Dictionary<object, object>`。禁止按最大下标分配稀疏数组。
4. `nil` 作为显式 `null` 保留并占据键位。缺失键与值为空的键可区分。Lua 运行时执行表构造器会丢掉值为 `nil` 的字段，本库仅承诺在自身数据模型内保留占位。

## 4. 写出规则与文件行为

| 输入 | 写出约定 |
| --- | --- |
| `null`、`bool` | `nil`、`true`、`false` |
| 8 至 64 位有符号或无符号整数 | 十进制，超过 `Int64.MaxValue` 拒绝 |
| 有限 `float`、`double` | 以 `double` 语义往返，整值浮点数保留小数点或指数 |
| `string` | 双引号，转义反斜杠、双引号、换行、回车、制表符，保留 Unicode 文本 |
| 一维零基数组、`System.Collections.IList` | 按顺序写出匿名元素，递归处理嵌套 |
| `System.Collections.IDictionary` | 键限字符串和上述数字。键规范化后冲突则拒绝，防止静默覆盖 |
| 其他对象、枚举、`decimal`、多维数组 | 抛 `NotSupportedException`，不调用 `ToString()` 猜测数据 |

- 字典按枚举顺序输出。起始的连续 `1..k` 省略键，遇到首个不连续键后，所有数字键均显式写出。合法裸键写作 `name=...`，其他键写作 `[key]=...`。不承诺不同字典实例有相同的枚举顺序。
- `indent == null` 时不加额外空白或尾逗号。否则按层缩进，每项独占一行，等号两侧留空格，末项保留逗号，统一使用 LF。空表始终输出 `{}`。`indentLevel` 指定初始缩进层级，首字符前不补空格。多值之间用逗号分隔，格式化时逗号后换行并恢复初始缩进。缩进串只允许空格和制表符，层级不可为负。
- 文件默认严格 UTF-8，读入允许 UTF-8 BOM，写出无 BOM。显式编码按调用方给定的 `Encoding` 处理。`Write` 和 `WriteMany` 在序列化成功后覆盖文件，原样添加 `prefix`，默认末尾无换行。自行传入赋值语句等前缀会超出本库的读取语法。
- 往返按规范化后的值比较，忽略字典顺序和文本排版。整数统一为 `long`，浮点数统一为 `double`。连续整数键字典会变为列表，空字典读回为空列表。

## 5. 错误与资源边界

- `LuaDataParseException : FormatException` 提供 `Offset`（从 0 开始的 UTF-16 偏移）、`Line`、`Column`（从 1 开始，列按 UTF-16 码元计，CRLF 算一次换行）。错误指向首个无法继续的位置，意外结束指向 EOF。消息说明期望内容，不回传整份文件。
- 解析失败不返回部分结果。空引用文本或路径抛 `ArgumentNullException`，非法选项抛 `ArgumentException` 或其子类。文件访问与编码异常保留原类型。
- 首版限制同时嵌套的表为 128 层，最外层表算 1 层。超限读取抛解析异常，超限写入或循环引用抛 `InvalidOperationException`。仅检测当前路径上的引用环，同一子对象可在不同字段重复写出。文件整体读入，应用负责限制外部输入大小。

## 6. 首版验收

以 [PyPI 1.0.5](https://pypi.org/project/luadata/1.0.5/) 为固定对照版本。兼容集与扩展集分开运行。对照测试以独立样例记录输入和期望结果，运行库和常规单元测试无需安装 Python。

### 6.1 兼容集

参考上游的 [serialize](https://github.com/leafvmaple/luadata/blob/master/luadata/serializer/serialize.py)、[unserialize](https://github.com/leafvmaple/luadata/blob/master/luadata/serializer/unserialize.py)、[read](https://github.com/leafvmaple/luadata/blob/master/luadata/io/read.py) 和 [write](https://github.com/leafvmaple/luadata/blob/master/luadata/io/write.py)。下表用 `L` 标记 C# 的 `long`，字符串中的 `\n` 表示换行。

| 编号 | 操作或输入 | 必须得到 |
| --- | --- | --- |
| C01 | `return {{name="a",levels={1,3}}}` | 一个元素的列表，元素为字典，`levels` 是列表，无额外根层 |
| C02 | `{[1]=123,[3]=456}` | 只有 `1L → 123L` 和 `3L → 456L`，不填洞 |
| C03 | `{[2]=456,[1]=123}` | 列表 `[123L,456L]` |
| C04 | `{10,[3]=30,[2]=20,40}` | 列表 `[10L,20L,30L,40L]` |
| C05 | `{["id"]=3,child={[1]=101,[2]=102}}` | `id` 为 `3L`，`child` 为列表 `[101L,102L]` |
| C06 | `{[1]="a",["1"]="b"}` | 两个独立键，分别可用 `1L` 和 `"1"` 读取 |
| C07 | `{--[[ok]]true,false,"--",}` | 列表 `[true,false,"--"]` |
| C08 | `return 7,"ok"` | 单值为 `7L`，多值为 `[7L,"ok"]`，多值紧凑写出为 `7,"ok"` |
| C09 | 写出列表 `["red","blue"]` | 紧凑为 `{"red","blue"}`，两空格缩进为 `{\n  "red",\n  "blue",\n}` |
| C10 | `{1,2`、`{1 2}`、`{1,,}`、未闭合的字符串或块注释 | 分别拒绝，不能返回空表或残缺值 |

### 6.2 明确差异与 .NET 验收

Python 1.0.5 可写出 `nil`，但读取单独的 `nil` 会失败。保留字键、数值范围、部分转义、文件多值读取和重复键也不以原版实际输出为唯一标准。以下用例以本项目约定验收。

| 编号 | 操作或输入 | 必须得到 |
| --- | --- | --- |
| N01 | `nil`、`{1,nil,3}`、`{x=nil}` | 依次为 `null`、保留中间空位的三项列表、含空值的字典 |
| N02 | `{[1]=1,[1.0]=2}`、`{[1000000000]=1}` | 前者归一为 `[2L]`，后者只有一个字典项 |
| N03 | 写出键 `end`、中文键、带引号与反斜杠的文本 | 键使用方括号和引号，读回原文 |
| N04 | `{x=1e-3;y=-.5;}`，切换到使用小数逗号的区域性 | 两个值为 `0.001`、`-0.5`，写出仍用小数点或指数 |
| N05 | `1,call()`、`returnValue`、`{v=1+2}`、`1e`、超范围整数 | 单值和多值方法均拒绝，绝不执行输入 |
| N06 | `{1,2`、`{\r\n  x = }` | 前者报 EOF，偏移 4、行 1、列 5。后者指向右括号，行 2、列 7 |
| N07 | 写出 `{1,2}` 对应的列表，再读回，同测多值文件 | 默认文件为 `return {1,2}`，单值与多值文件分别按各自 API 往返 |
| N08 | 空表、空字典、空文本、空多值参数 | 前两者读回空列表，后两者分别抛解析异常、参数异常 |
| N09 | 128 和 129 层表、循环引用、重复引用 | 边界内往返，超限与环报错，重复引用可写 |
| N10 | 非法 UTF-8、带 BOM 的 UTF-8、指定编码的中文文件 | 默认严格解码失败、正确读入、按指定编码往返 |

### 6.3 计算器集成验收（1.0 发布必过）

用同一个候选 NuGet 包替换现有计算器的 Lua table 读写实现，并验证迁移确实减少了重复处理、修复了已知错误。**必须在实际计算器中跑通两条导入路径。** 独立类库单测或演示控制台不能代替本项。无需等待第 7 节的泛型功能。

现有计算器的两处调用均为读取。用其真实数据验证写出与回读，无需给计算器新增导出界面。以下名称仅用于定位宿主代码，库不得引用宿主类型。

| 编号 | 操作 | 通过标准 |
| --- | --- | --- |
| A01 | 从本地 NuGet 源安装候选包，停用旧 `LuaTableParser.cs` 的编译引用 | .NET Framework 4.8、C# 7.3、x64 环境下 Debug 和 Release 构建通过。Release 程序按原分发方式启动，两个入口均使用包内实现，无旧解析器回退 |
| A02 | 用已知正确的真实茗伊配装码，经 `MingYiEquipPlanParser` 导入到配装面板 | 对比迁移前后装备数量、部位、物品 ID、精炼、大小附魔、五彩石与各孔五行石。正常样本逐项一致，显式键样本按实际字段核对，无漏件、错位或重复 |
| A03 | 用脱敏数据库样本及构造的 `OwnerScore` 记录，经 `MingYiOwnerInfoEntity.ParseScores` 读取 | `{123,456}` 和 `{[1]=123,[2]=456}` 均得到四套装分 `[123,456,0,0]`，`{[1]=123,[3]=456}` 得到 `[123,0,456,0]`。验证数据库界面切换套装后的结果 |
| A04 | 对两条路径的原始 Lua 文本执行 `Deserialize → Serialize → Deserialize`，再送入同一业务映射 | 规范化数据一致，装备字段和四套装分不变。额外验证第一项为方括号键、乱序下标和嵌套空表 |
| A05 | 输入截断的表、缺失分隔符、无效装备结构、空装备集合和损坏的装分记录 | 语法错误可定位，业务无效数据由宿主明确处理。不得误报导入成功、静默丢件、覆盖原配装或导致未处理异常。合法空表仍能由库正常读取 |
| A06 | 检查迁移差异，并以相同环境、相同样本对照迁移前后 | 去掉根列表拆包、旧解析逻辑和不必要的类型往返。记录 Release 预热后批量解析及完整导入的耗时、分配量和测试规模，解释可重复的性能回退并在发布前处理。没有实测数据不宣称提速 |

**迁移边界。** 宿主保留 Base64 解码、解压、数据库查询、装备校验、装分补零和 UI 更新。`LuaTools.ParseLuaTableString` 可直接换为 `LuaData.Deserialize`。`MingYiItemMapper` 直接消费顶层列表及其字典元素，按字符串键提取字段。`ParseScores` 直接消费列表或含 `long` 键的字典，删除固定取 `[0]` 的逻辑。稀疏数据按原键映射，不依赖字典值枚举顺序。禁止通过 JSON 或将所有键转成字符串来适配旧接口。

**验收记录。** 保存候选包版本、宿主提交号、样本编号、预期与实际结果、构建和性能记录。正常样本对比旧版，已知错误样本以人工核对的字段和上表为准。真实数据留在本地，公开回归集只使用合成或已获授权的脱敏样本。缺少实际集成结果时，本项标为未通过。

## 7. 强类型反序列化

目标是让调用者直接取得配置类或集合。沿用现有名称增加泛型重载，调用方无需先拿到 `object`，也无需安装 JSON 库。

```csharp
T Deserialize<T>(string text);
T Read<T>(string path, Encoding encoding = null);
```

### 7.1 绑定规则

- 单值语义、校验范围、文件编码和错误位置与非泛型入口一致。`Deserialize<object>` 与 `Deserialize` 等价。`T` 可以是标量、可空值类型、一维数组、`List<TItem>`、`Dictionary<TKey,TValue>` 或具有公共无参构造函数的普通类，允许递归组合。
- 类绑定公共可写实例属性，跳过静态成员、索引器和只读属性。对字符串键先用 `Ordinal` 精确匹配，再用 `OrdinalIgnoreCase` 唯一匹配。歧义或多个键指向同一属性时报错。忽略未识别的字符串键，缺失属性保留构造后的默认值。禁止静默丢弃数字键。
- `{}` 可按目标类型创建空集合或默认对象。列表和数组要求键连续。整数键字典可接收连续表或稀疏表，连续表按 `1..N` 恢复键。字符串键和数字键不相互强转，`Dictionary<object, object>` 可保留混合键。
- 整数转换检查范围，浮点转整数还必须没有小数部分。禁止截断、溢出回绕，以及把字符串或布尔值隐式转为数字。显式 `nil` 仅绑定到引用类型或 `Nullable<T>`。
- 输入语法错误仍抛 `LuaDataParseException`。有效数据无法绑定时抛 `LuaDataBindingException`，提供 `Path`、`TargetType` 和实际值类型或 `nil`。路径采用输入键名和从 1 开始的 Lua 下标。只使用调用者指定的类型，不从输入文本加载 CLR 类型。

### 7.2 泛型验收

| 编号 | 场景 | 期望 |
| --- | --- | --- |
| T01 | 通过 `Read<SceneConfig>` 读取 README 示例 | `Name == "meadow"`、`Levels[0] == 1`、`Enabled == true` |
| T02 | `Deserialize<List<SceneConfig>>` 读取两个嵌套配置 | 两个独立实例，整数列表正确转换为 `List<int>` |
| T03 | `Deserialize<Dictionary<int,int>>` 读取 `{[1]=120,[3]=450}` | 键 3 对应 450，键 2 不存在，绑定到 `int[]` 时拒绝 |
| T04 | `{levels={1,"bad"}}` 绑定到 `SceneConfig` | 报错路径 `$.levels[2]`，目标 `Int32`，实际 `String` |
| T05 | `2147483648` 绑定到 `int`，`nil` 分别绑定到 `int` 和 `int?` | 溢出失败、非可空失败、可空返回 `null` |
| T06 | 同时运行基础用例及旧版调用示例 | 原有非泛型 API 行为保持不变 |

这一阶段暂不承诺属性标注、自定义转换器、构造函数参数绑定、多态、源生成器或强类型写出。实现时单独评估这些需求。

## 8. 开源与 NuGet 发布条件

1. 采用独立 SDK 风格类库，首版仅打包 `netstandard2.0`，不引用宿主项目、WPF、Lua 虚拟机、Python 或第三方运行时包。目标选择参考 [Microsoft .NET Standard 兼容说明](https://learn.microsoft.com/en-us/dotnet/standard/net-standard)。
2. 运行第 6 节全部测试，附上 A01 至 A06 的计算器集成记录。分别在 Windows 的 .NET Framework 4.8 / C# 7.3 消费项目和现代 .NET 消费项目中，从本地源安装同一份 Release 包。验证所有首版 README 示例、UTF-8 文件读写和异常类型。同时验证第 7 节的泛型读取示例。
3. 按 [NuGet 包编写建议](https://learn.microsoft.com/en-us/nuget/create-packages/package-authoring-best-practices) 核对包 ID、版本、作者、描述、许可证、公开仓库地址、包内 README、程序集和 XML 文档。包内链接改用可访问的仓库地址，禁止包含私有数据、凭据或本地绝对路径。
4. 发布前确认 `Luadata.Net` 的实际发布权限、仓库归属及本项目开源许可证。保留上游来源说明，核对引用材料的 [BSD-3-Clause 许可](https://github.com/leafvmaple/luadata/blob/master/LICENSE)。本项目使用 [BSD-3-Clause](../LICENSE)。
5. 正式发布时更新 README 状态、可用版本和安装示例。发布后从公开源在干净项目安装验证。项目设计、生成本地包和对外发布分别记录结果。
