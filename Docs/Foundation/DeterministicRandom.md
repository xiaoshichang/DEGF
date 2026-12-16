# 确定性随机数

[DeterministicRandom](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/DeterministicRandom) 提供单线程使用的独立伪随机序列。
保留 `ShareLibrary.Randomness` 命名空间，仅依赖标准类库，随 [Moba.Shared.Battle](../Infrastructure.md#moba-战斗逻辑库) 在两端编译。

每局由业务持有自己的生成器。相同的算法版本、种子、随机流、调用顺序和参数产生相同结果。
不要用表现层的随机调用推进权威战斗序列。需要隔离 AI 和战斗时，为它们分配不同的稳定流编号。
生成器是引用类型，多处持有同一个引用会共同推进序列。该库不负责种子分配、网络同步或录像管理。

```csharp
using ShareLibrary.Randomness;

var combat = new DeterministicRandom(seed: 12345, stream: 1);
var saved = combat.CaptureState();
bool critical = combat.Chance(3, 10);
int damage = combat.NextInt(90, 111);

combat.RestoreState(saved);
// 后续从同一判定之前继续。恢复不会重新播种或额外采样。
```

## 序列与采样规则

采用 [PCG-XSH-RR 64/32](https://www.pcg-random.org/using-pcg-c-basic.html)，
具体算法封装在 [Pcg32](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/DeterministicRandom/Pcg32.cs) 中。
构造和 `Reset(seed, stream)` 接受完整的 64 位无符号种子。流编号范围为 0 到 2⁶³ − 1，超出范围抛出异常，省略时使用流 0。
增量为 `2 × stream + 1`。初始状态从零推进一次，加上种子，再推进一次。推进和加法按模 2⁶⁴ 计算。

| [公开接口](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/DeterministicRandom/DeterministicRandom.cs) | 结果及原始输出消耗 |
| --- | --- |
| `NextUInt()` | 一次 32 位输出。 |
| `NextULong()` | 连续两次输出，先高 32 位、后低 32 位。 |
| `NextBool()` | 一次输出，最低位为 1 时返回 true。 |
| `NextInt(max)`、`NextInt(min, max)` | 左闭右开，省略下界时从 0 开始。仅有一个可选值时直接返回，不消耗序列。 |
| `Chance(n, d)` | 要求 `d > 0` 且 `0 ≤ n ≤ d`。两端概率不消耗序列，其余按区间 [0, d) 采样，结果小于 n 时返回 true。 |

对宽度为 w 的区间，丢弃小于 `2³² mod w` 的原始输出，再对 w 取余并加下界。一次区间采样可能推进多次。
非法区间、概率参数或流编号抛出 `ArgumentOutOfRangeException`，不改变已有序列。

## 状态快照

[RandomState](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/DeterministicRandom/RandomState.cs) 保存序列位置和流增量。快照可以按值复制，恢复会覆盖接收实例原有的随机流。
跨进程存储使用 `WriteTo(Span<byte>)` 和 `RandomState.ReadFrom(ReadOnlySpan<byte>)`，不依赖结构体内存布局。

| 字节偏移 | 编码 |
| --- | --- |
| 0～2 | ASCII `P32` |
| 3 | 版本 1 |
| 4～11 | 当前状态，UInt64 小端 |
| 12～19 | 流增量，UInt64 小端，必须为奇数 |

原始状态占 16 字节，带头部编码共 `RandomState.EncodedSize`（20）字节。写入只占目标缓冲区的前 20 字节，读取需要传入恰好一条记录。
错误长度、未知标识或版本、偶数增量均拒绝解码。默认快照不能写入或恢复。改变算法、初始化或采样消耗规则时需要重新评估版本兼容性。
