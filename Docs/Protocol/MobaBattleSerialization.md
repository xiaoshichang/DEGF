# MOBA 战斗载荷二进制编解码

本文约定单次 [Avatar RPC](RpcAndSystemCommand.md#moba-battle-messages) 中 `byte[] payload` 内部的基础编码。
客户端与服务端在 `Moba.Shared.Battle` 中[编译同一份源码](../Infrastructure.md#moba-战斗逻辑库)，命名空间为 `Moba.Battle.Serialization`。
修改任一编码规则时，请同步更新本文的字节示例、取值范围和错误行为。

## 从哪一层接入

| 层次 | 负责内容 |
| --- | --- |
| [实时业务消息入口](../MobaDemo.md#实时业务消息入口) | RPC 路由、会话、房间、`BattleId`、主控身份和单包大小 |
| 具体战斗消息 | 选择字段、顺序、单位、上限和可选位，输入入队前检查公共头，执行前检查业务参数 |
| [BattleWriter](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Serialization/BattleWriter.cs) | 顺序写入已有缓冲区，返回有效前缀 |
| [BattleReader](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Serialization/BattleReader.cs) | 从只读切片顺序读取，拒绝截断、越界和非法表示 |
| [BattleQuantization](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Serialization/BattleQuantization.cs) | 在逻辑定点数与协议整数之间转换 |

外层 RPC 已经编码 `BattleId` 和数组长度，载荷中无需重复。基础编码没有隐含的包头、版本、字段名、类型标签、对齐填充或校验和。
双方必须按相同顺序调用配对的读写方法。指令与快照字段分别见[移动与停止](MobaBattleInput.md#移动与停止)和[移动状态](MobaBattleFrameSnapshot.md#移动状态)。

## 缓冲区和所有权

`BattleWriter` 和 `BattleReader` 都是可变的 `ref struct`，在一次同步调用中使用。拆分子结构时传 `ref BattleWriter` 或 `ref BattleReader`。
按值传参会复制游标，底层内存仍然共享，调用者继续写入时可能覆盖刚写完的字段。

| API | 行为 |
| --- | --- |
| `new BattleWriter(Span<byte> buffer)` | 从偏移 0 开始，容量等于传入切片长度，不扩容 |
| `WrittenCount`、`Remaining` | 已写字节数与剩余可写字节数 |
| `WrittenSpan` | 已写前缀的只读视图，后续复用缓冲区会改写它指向的数据 |
| `new BattleReader(ReadOnlySpan<byte> payload)` | 只传入有效字节，不能包含缓冲区未使用的尾部 |
| `Remaining`、`End` | 剩余未读字节数与是否已经读完 |
| `RequireEnd()` | 完整消息读完后检查尾部。嵌套字段后还有其他字段时，由最外层调用一次 |

[BattleMessageLimits](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/BattleMessageLimits.cs) 限制输入数组为 3～1,024 字节（含指令头）、状态为 12～61,440 字节（含快照头）。
编码器只知道调用方传入的缓冲区大小。建议按消息最大长度提供切片，避免写完后才发现超出发送上限。较大的状态缓冲区由调用方复用，避免在循环里反复 `stackalloc`。

基础读写直接使用传入内存，无需 `Dispose`。客户端和服务端的发送 API 目前需要精确长度的 `byte[]`，可以在交付时调用 `WrittenSpan.ToArray()`。
此处会分配并复制一次，RPC 封包和解包也会涉及分配。接收事件的 `ReadOnlyMemory<byte>` 可以通过 `.Span` 直接读取。

## 字节格式

下文用两位十六进制表示一个字节，空格仅用于分隔。固定宽度整数采用大端序，最高有效字节在前。有符号整数使用二进制补码。

| 写入 / 读取 | C# 类型 | 字节数 | 示例 |
| --- | --- | ---: | --- |
| `WriteByte` / `ReadByte` | `byte` | 1 | 255 → `FF` |
| `WriteBool` / `ReadBool` | `bool` | 1 | `false` → `00`，`true` → `01`，拒绝其他值 |
| `WriteInt16` / `ReadInt16` | `short` | 2 | −2 → `FF FE` |
| `WriteUInt16` / `ReadUInt16` | `ushort` | 2 | 500 → `01 F4` |
| `WriteInt32` / `ReadInt32` | `int` | 4 | −128 → `FF FF FF 80` |
| `WriteUInt32` / `ReadUInt32` | `uint` | 4 | 65,536 → `00 01 00 00` |
| `WriteInt64` / `ReadInt64` | `long` | 8 | −1 → `FF FF FF FF FF FF FF FF` |
| `WriteUInt64` / `ReadUInt64` | `ulong` | 8 | 1 → `00 00 00 00 00 00 00 01` |
| `WriteBytes` / `ReadBytes(count)` | `ReadOnlySpan<byte>` | count | 直接复制或读取指定字节，无长度前缀 |

### VarUInt 和 ZigZag

`WriteVarUInt32` / `ReadVarUInt32` 与 `WriteVarUInt64` / `ReadVarUInt64` 采用无符号 LEB128。
每个字节的低 7 位保存一组数据，从最低有效组开始输出。最高位 1 表示后面还有一组，0 表示结束。必须使用最短表示。

| 无符号值 | 字节 | 说明 |
| ---: | --- | --- |
| 0 | `00` | 零占一字节 |
| 127 | `7F` | 单字节上限 |
| 128 | `80 01` | 低 7 位为零，第二组为一 |
| 300 | `AC 02` | 44 + 2 × 128 |
| 16,384 | `80 80 01` | 前两组均为零 |
| `uint.MaxValue` | `FF FF FF FF 0F` | 第 5 字节最多保留 4 位 |
| `ulong.MaxValue` | `FF FF FF FF FF FF FF FF FF 01` | 第 10 字节只剩 1 位 |

`WriteVarInt32` / `ReadVarInt32` 和 `WriteVarInt64` / `ReadVarInt64` 先做 ZigZag 映射，再按对应宽度的 VarUInt 编码。
非负数 n 映射到 2n，负数 n 映射到 −2n−1。实现以位运算覆盖最小负数，不对它取绝对值。

| 有符号值 | ZigZag 结果 | 字节 |
| ---: | ---: | --- |
| −1 | 1 | `01` |
| 1 | 2 | `02` |
| −64 | 127 | `7F` |
| 64 | 128 | `80 01` |
| `int.MinValue` | 4,294,967,295 | `FF FF FF FF 0F` |

VarUInt32 和 VarUInt64 最多分别占 5 和 10 字节。小编号、数量或较小的有符号差值适合紧凑编码。
取值经常占用高位或需要固定偏移的字段，优先考虑固定宽度。

## 定点数和二维向量

每个字段独立约定正整数 `unitsPerWorldUnit`，表示每单位的刻度数 U。长度字段统一以米计，U 表示每米的刻度数。**U 不写入载荷**。
例如 U = 100 表示最小间隔 0.01 米。编码使用[定点数学库](../Foundation/SharedMathematics.md#fixed-point-encapsulation)的公开接口。

1. `BattleQuantization.Quantize(value, U)` 将 `value × U` 舍入到最近的整数，中点远离零，返回 `int`。
   U = 100 时，1.235 编为 124，−1.235 编为 −124。先舍入再检查目标位宽，越界时失败。
2. `BattleQuantization.Dequantize(value, U)` 调用 `FixedPoint.FromRatio(value, U)` 还原逻辑值。
   若刻度无法用当前定点精度精确表示，比例构造会向零截断。例如 U = 3 时，整数 1 还原为 0.3333。
3. `FixedVector2` 的两个分量共用同一个 U，先写 X 再写 Y，无额外头部。

| 方法对 | 长度 | 示例 U | 可还原范围（每分量） |
| --- | ---: | ---: | --- |
| `WriteFixedInt16` / `ReadFixedInt16` | 2 B | 100 | −327.68 ～ 327.67 |
| `WriteFixedInt32` / `ReadFixedInt32` | 4 B | 10,000 | −214748.3648 ～ 214748.3647 |
| `WriteVector2Int16` / `ReadVector2Int16` | 4 B | 100 | 同 Int16 |
| `WriteVector2Int32` / `ReadVector2Int32` | 8 B | 10,000 | 同 Int32 |

当刻度可精确还原时，单分量量化误差最多为半个刻度。U = 100 时为 0.005。
选择 U 时同时核对地图边界、最大速度、允许偏差和定点数精度。过细的刻度可能导致多个网络整数还原为同一个逻辑值。
[本人预测](../MobaNetworkTiming.md#本人寻路与移动预测)从发送成功的指令参数中解码量化后的摇杆方向，保证双方使用相同输入。可续算的[移动状态](MobaBattleFrameSnapshot.md#移动状态)还需保留量化方向、方向移动积分余数、移速、移动限制和运动状态。

## 数组和变化掩码

### 数组

`WriteCount(count, maxCount)` 将 0 到 `maxCount` 之间的元素数量编码成 VarUInt32。上限由具体字段约定，不随包发送。
`ReadCount(maxCount, minElementBytes = 1)` 先检查数量上限，再要求数量不超过 `Remaining / minElementBytes`。
使用除法可以避免不可信数量与元素大小相乘溢出。

- 数量前缀表示元素个数。原始字节块使用 `WriteCount` 再调用 `WriteBytes`，读取时用 `ReadBytes(reader.ReadCount(maxBytes))`。
- 固定宽度的元素传入实际长度，例如 Int16 二维坐标传 4。变长元素传入最短合法长度，各字段仍会逐一检查边界。
- 在分配数组或开始循环之前读取数量。写到已有数组时还须保证容量足够。数量为 0 编为 `00`，不携带任何元素。
- `ReadBytes` 返回原内存的只读切片。需要跨帧保存时，在原内存复用前转成业务数据或复制到自己持有的缓冲区。

例如两个坐标采用 U = 100，依次为 (1, −1) 和 (0, 2.5)，共 9 字节。

```text
02   00 64 FF 9C   00 00 00 FA
数量  第一个坐标     第二个坐标
```

### 变化掩码

直接使用 `uint` 或 `ulong`，由字段协议确定按固定宽度或 VarUInt 编码。约定每一位对应哪个字段、出现顺序、已知位集合和缺省语义。
例如 bit 0 为坐标，bit 1 为朝向，bit 2 为血量。掩码为 `05` 时只发送坐标和血量，顺序按位号递增。

| 内容 | 字节 |
| --- | --- |
| 掩码 VarUInt32 | `05` |
| 坐标 (1, −1)，U = 100 | `00 64 FF 9C` |
| 血量 UInt16，500 | `01 F4` |

当前没有通用字段长度供未知位跳过。消息层应在解析条件字段前拒绝未知位，例如 `(mask & ~knownMask) != 0`。
变化检测、增量基准以及缺失字段是否沿用旧值，由状态协议负责。基础库不持有上一帧。

## 完整载荷示例

[移动和能力指令](MobaBattleInput.md#战斗指令与操作意图)由 `BattleInputCodec` 处理公共头，`BattleCommandCodec` 处理业务参数。
序号占 1～5 字节，建议执行帧占 1～10 字节，类型占 1 字节，方向占 2 字节。`MoveDirection` 长 5～18 字节，停止时方向参数为 `00 00`。

以序号 300、建议执行帧 200、方向 (90, −90) 为例，完整指令为 `AC 02 C8 01 03 5A A6`，共 7 字节。

| 字节偏移 | 字节 | 解释 |
| --- | --- | --- |
| 0～1 | `AC 02` | VarUInt32 序号 300 |
| 2～3 | `C8 01` | VarUInt64 建议执行帧 200 |
| 4 | `03` | MoveDirection |
| 5～6 | `5A A6` | SByte X、Y，由 `WriteDirection` 编码、`TryReadDirection` 解码 |

执行者由 `PlayerInputQueue` 的主控绑定提供。解析失败时直接拒绝该条指令，不能使用输出。
状态下行通过共享 `BattleFrameEncoder.PrepareFrame` 和 `BattleFrameStateCodec.TryDecode` 采集与重建。帧头、运动状态及定点积分示例见[逐帧快照格式](MobaBattleFrameSnapshot.md#移动状态)。

## 失败处理

一次失败可能发生在部分字段已经读写之后。**立即放弃本次消息，不继续使用当前游标，不发送部分字节，不把部分结果提交到模拟或历史缓存。**
失败不会自动回退游标或擦除底层缓冲区。

| 异常 | 原因 | 处理位置 |
| --- | --- | --- |
| `InvalidDataException` | 输入截断、读取长度为负、布尔值非法、VarUInt 格式错误、数量超限、存在尾部数据 | 完整消息解码入口拒绝本包 |
| `InvalidOperationException` | 编码缓冲区剩余容量不足 | 发送方终止编码，核对消息预算 |
| `OverflowException` | 量化计算或整数转换超出表示范围 | 发送方核对原始值、刻度和字段位宽 |
| `ArgumentOutOfRangeException` | 刻度非正、写入数量越界、读取上限为负或最小元素长度非正 | 修正调用参数或协议约定 |

例如下列字节在对应的读取方式下无效。

| 输入 | 读取方式 | 原因 |
| --- | --- | --- |
| `02` | `ReadBool()` | 只允许 0、1 |
| `80` | `ReadVarUInt32()` | 声明有下一组，但已读到末尾 |
| `81 00` | `ReadVarUInt32()` | 1 必须写成 `01` |
| `FF FF FF FF 10` | `ReadVarUInt32()` | 第 5 字节超出 4 个有效位 |
| `02 00 64 FF 9C` | `ReadCount(8, 4)` | 声明两个点，剩余字节仅够一个 |
| `01 80 00 02` | `BattleInputCodec.TryDecode` | 建议帧 0 使用了非最短编码，返回 `false` |
| `01 C8 01` | `BattleInputCodec.TryDecode` | 建议帧后缺少类型，返回 `false` |
| `AC 02 C8 01 01 00 00 4E 20 FF FF D8 F0 00` | 上述 `TryReadTarget` | 参数不是恰好 8 字节，返回 `false` |

## 开局数据

[BattleInitDataCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/InitData/BattleInitDataCodec.cs) 负责
`OnBattleStarted(roomId, battleId, data)` 的 `data`。外层负责房间、非空对局 ID 和数组长度。开局包不使用实时输入或状态帧的头。
固定长度为 593 字节（1 + 8 + 8 + 8 + 8 + 10 × 56）。双端部署相同的[英雄与技能配置](../MobaDemo.md#英雄配置与资源)，开局仅通过 ID 引用静态定义。
版本、布局摘要、配置摘要任一不一致都拒绝进入。旧版开局包不兼容。

| 包内偏移 | 字段 | 编码与约束 |
| ---: | --- | --- |
| 0 | Version | Byte，当前为 5 |
| 1 | SchemaHash | UInt64，双端由 Moba.BattlePropertySG 对同一份声明生成 |
| 9 | ConfigHash | UInt64，本局十席使用的战斗定义、导航算法版本和地图内容的共同摘要 |
| 17 | RandomSeed | UInt64，本局随机种子 |
| 25 | BattleStartTimeUs | Int64，必须为正。第 0 帧的 Game 单调时间，单位为微秒 |
| 33 | Heroes | 十条 56 字节席位记录 |

服务端创建本局时只采样一次开局时间。该时间与[网络校时](../Foundation/NetworkTime.md)同源，供服务端调度、[快照帧末校验](MobaBattleFrameSnapshot.md#服务端帧末)和[客户端战斗时间轴](../MobaNetworkTiming.md#三条时间轴)使用。

席位号依次为 1～10，前五席蓝队，后五席红队。下表偏移相对于单条记录起点。所有定点字段按每单位 10,000 刻度量化，向量先 X 后 Y。

| 偏移 | 字段 | 编码 | 约束 |
| ---: | --- | --- | --- |
| 0 | AvatarId | 16 字节，按 .NET `Guid.ToByteArray()` 原样写入 | 全零表示 AI，非零 ID 不重复 |
| 16 | HeroId | Int32 | 正数，允许多人选择相同英雄 |
| 20 | EntityId | UInt32 | 本局非零且唯一 |
| 24 | SpawnPosition | 2 × Int32 | 逻辑出生点，单位为米 |
| 32 | SpawnDirection | 2 × Int32 | 非零朝向，原型阵型使用 (1, 0) 或 (−1, 0) |
| 40 | AbilityIds | 4 × Int32 | 按 BasicAttack、Skill1、Skill2、Skill3 排列，与本地 HeroId 的槽位绑定逐一相符。当前英雄的普攻配置 ID 为 HeroId × 100 |

除 Guid 字节串外，固定宽度整数均采用大端。长度不符、空对局 ID、重复身份、未知英雄或槽位不匹配由 `TryDecode` 拒绝。
客户端按 HeroId 取得本地定义，按席位顺序对英雄 ID、11 项基础属性、静态寻路半径 `PathingRadius` 和四个槽位的定义计算 `ConfigHash`。每槽包含 ID、技能标签、能力类型、近战或远程类型（仅普攻）、激活策略、输入触发方式、目标类型、超距策略和数值参数。施法距离后按顺序加入 Shape 的半径、内圈半径、完整宽度、完整夹角、延伸距离，未使用的值为零。普攻射程、前摇和出手间隔取自英雄属性。普攻后摇和弹速分别计入该槽的技能定义和弹道节点。定点值使用量化后的整数。输入方式只比较 Instant、Hold、Charge 三种操作语义，名称、描述、指示器、资源路径和未上场英雄不参与摘要。
配置了[技能节点图](../MobaDemo.md#技能节点图)的槽位在充能时间后依次加入扣蓝时机、冷却起算时机（`WindupEnd` 为 0，`WindupStart` 为 1）、按声明顺序排列的局部变量表和输入表、六条回调序列和按 ID 升序排列的节点。变量表先写数量，再逐个写名称、类型和输入绑定文本（没有绑定时写零长度）。类型编码中，`Number` 为 0，`Vector` 为 1，`Target` 为 2。回调按初始化、前摇开始、前摇结束、后摇开始、后摇结束、中断的顺序分别写入长度和有序节点 ID，空序列只写零。每个节点包含类型、按连线顺序排列的子节点 ID、引用、表达式及行为参数。弹道参数依次为类型、射程、完整宽度、速度和命中上限。穿透值后依次加入发射、命中、销毁、冲锋开始、吸收和破盾事件的目标节点 ID，未连接时写零。随后加入护盾类型文本与动作绑定标志。`CreateBuff` 写入独立 Buff 的 ID、控制类型（无控制为 -1）、标签、同源合并标志 `mergeSameSource`、持续时间、周期间隔、最大层数和周期次数。随后递归写入该 Buff 的变量和输入声明（包含默认值）、十条事件序列和节点。事件顺序为 `OnCreate`、`OnApply`、`OnStackChanged`、`OnTick`、`OnRemove`、`OnBasicAttackRecoveryStart`、`OnWallHit`、`OnBasicAttackHit`、`OnAbilityCommit`、`OnDamageTaken`。`AddAbilityOverride` 依次加入 `abilityId` 和 `slot`，`RemoveAbilityOverride` 加入 `slot`。`AddModifier` 依次加入 `operation` 和 `key` 文本，匿名修正的键长度为零。`RemoveModifier` 只加入 `key` 文本。随后追加该节点的输入表和局部变量表。画布坐标、自定义卡片摘要、技能及节点的 presentation 引用和客户端 Cue 资源不参与配置摘要。
技能标签先写入显式标签数量，再按完整路径的序数顺序逐个加入路径长度和各字符值。内部 ID、推导出的父标签和中文描述不参与摘要。网络报文只传配置摘要，不传标签列表。

完成上述十席后，再按席位顺序追加[冲突规则](../MobaDemo.md#战斗冲突规则)。每席先加入空意图行，再按普攻、技能 1～3 加入激活组、合并后的意图行和各阶段动作。阶段按前摇、蓄力、按住、引导、位移、后摇顺序写入存在标志，有效阶段追加动作行和已有移动策略。每行按移动、普攻、技能、独立能力顺序计算。再按席位及槽位顺序递归访问 `AddAbilityOverride` 引用的技能，每个 ID 首次出现时追加完整技能定义和对应冲突规则。随后按 `BattleStatusKind` 顺序加入每种状态的类型、禁止移动、禁止普攻、禁止技能、禁止标签、受限意图策略、强制行为、优先级和打断表。禁止标签按技能标签同样的方式计算，打断表按能力类型再按阶段逐项加入。仅用于预览的净化标志不参与摘要，报文不携带规则内容。
继续依次加入全局普攻自动选敌半径、追击重规划间隔（秒）、追击重规划位移（米）的定点原值。版本 5 在末尾追加导航算法版本和地图内容摘要，开局前核对双方的静态导航数据。客户端还会核对当前房间与本人真人席位。只读开局数据不会随模拟修改，接管会话可取得原始开局包。
对局后续状态由[权威快照](MobaBattleFrameSnapshot.md)单独承载。

下例使用含调试属性的开发布局（2D71F7565510D839），发行版布局为 6D0A30EBAE4376F3。偏移 9 的八个字节仅示意配置摘要的位置，实际值随地图、阵容及技能图变化，须由编码器生成。第一席真人 ID 为 `00112233-4455-6677-8899-aabbccddeeff`，其余九席为 AI。
英雄 ID 从 1001 到 1010，实体 ID 从 1 到 10。第一行为版本与两项摘要，第二行为种子 42 和开局时间（1,000,000 微秒），随后每行表示一个席位。换行不占字节。

```text
05 2D 71 F7 56 55 10 D8 39 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 2A 00 00 00 00 00 0F 42 40
33 22 11 00 55 44 77 66 88 99 AA BB CC DD EE FF 00 00 03 E9 00 00 00 01 FF F6 14 F0 FF FF 63 C0 00 00 27 10 00 00 00 00 00 01 87 04 00 01 87 05 00 01 87 06 00 01 87 07
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 EA 00 00 00 02 FF F6 14 F0 FF FF B1 E0 00 00 27 10 00 00 00 00 00 01 87 68 00 01 87 69 00 01 87 6A 00 01 87 6B
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 EB 00 00 00 03 FF F6 14 F0 00 00 00 00 00 00 27 10 00 00 00 00 00 01 87 CC 00 01 87 CD 00 01 87 CE 00 01 87 CF
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 EC 00 00 00 04 FF F6 14 F0 00 00 4E 20 00 00 27 10 00 00 00 00 00 01 88 30 00 01 88 31 00 01 88 32 00 01 88 33
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 ED 00 00 00 05 FF F6 14 F0 00 00 9C 40 00 00 27 10 00 00 00 00 00 01 88 94 00 01 88 95 00 01 88 96 00 01 88 97
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 EE 00 00 00 06 00 09 EB 10 FF FF 63 C0 FF FF D8 F0 00 00 00 00 00 01 88 F8 00 01 88 F9 00 01 88 FA 00 01 88 FB
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 EF 00 00 00 07 00 09 EB 10 FF FF B1 E0 FF FF D8 F0 00 00 00 00 00 01 89 5C 00 01 89 5D 00 01 89 5E 00 01 89 5F
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 F0 00 00 00 08 00 09 EB 10 00 00 00 00 FF FF D8 F0 00 00 00 00 00 01 89 C0 00 01 89 C1 00 01 89 C2 00 01 89 C3
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 F1 00 00 00 09 00 09 EB 10 00 00 4E 20 FF FF D8 F0 00 00 00 00 00 01 8A 24 00 01 8A 25 00 01 8A 26 00 01 8A 27
00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 03 F2 00 00 00 0A 00 09 EB 10 00 00 9C 40 FF FF D8 F0 00 00 00 00 00 01 8A 88 00 01 8A 89 00 01 8A 8A 00 01 8A 8B
```

## 后续消息的维护约定

- 在具体消息文档中记录字段顺序、整数宽度、量化刻度、数组上限、掩码位及允许的总长度。至少给出一个完整字节示例。
- 固定宽度和紧凑整数不能互换。改变顺序、刻度、掩码含义，或直接在尾部增加字段，都会影响现有读端。需要兼容时由消息层显式区分版本。
- 基础编解码器不保存对局状态。移动快照的采集和应用绑定到本局，路径保留在服务端移动组件内。输入序号确认、增量合并和历史缓存见[开发计划](../MobaDevelopmentPlan.md#m2-实时联机与状态同步框架)。
