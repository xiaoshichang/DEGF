# 固定逻辑帧时钟

[FixedTick](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick) 提供单线程使用的逻辑帧时钟、帧上下文和时间换算。
命名空间为 `FixedTick`，仅依赖标准类库，随 [Moba.Shared.Battle](../Infrastructure.md#moba-战斗逻辑库) 在两端编译。
调用方采集单调时间、决定消费多少帧并调用业务。时钟不读取系统时间，不创建线程或定时器。

## 逻辑帧命名

`FixedTick` 表示固定步长的推进动作及调度机制。例如 `FixedTickScheduler` 唤醒后，可能连续调用多次 `BattleInstance.FixedTick`。
每次调用处理一个 `Frame`。帧号用 `FrameID`，帧数用 `Frames`，帧率用 `FrameRate`。时间源计数按 `Frequency` 换算。

| 名称 | 含义 |
| --- | --- |
| `FixedFrameContext.FrameID` | 正在执行的逻辑帧号 |
| `BattleInstance.CurrentFrameID` | 本地模拟最近完成的帧号。当前帧提交前仍指向上一帧 |
| `BattleFrameSnapshot.ServerFrameID` | 服务端已完成的权威帧号，供客户端查询[帧历史](../Protocol/MobaBattleHistory.md) |
| `PendingFrames` | 已积累、尚未消费的逻辑帧数 |

## 累计与消费

构造 [FixedTickClock](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick/FixedTickClock.cs) 时指定每秒逻辑帧数 `FrameRate` 和时间源每秒计数 `Frequency`。
二者必须为正且在实例生命周期内固定。传入 `Stopwatch.GetTimestamp()` 的差值时使用 `Stopwatch.Frequency`，传入毫秒数时使用 1000。

```csharp
using FixedTick;

var clock = new FixedTickClock(frameRate: 30, frequency: 1000);
clock.Advance(300);
for (int i = 0; i < 4 && clock.TryConsumeFrame(out var frame); ++i)
{
    // 在这里按 frame.FrameID 和 frame.FrameRate 模拟一帧。
}
// 当前帧号为 4，仍有 5 帧可消费。下一次调度可直接继续消费。
```

| 接口 | 行为 |
| --- | --- |
| `Advance(elapsed)` | 只接受非负增量。将 `elapsed × FrameRate + 上次余数` 除以 `Frequency`，商加入待执行帧数，余数留到下次。 |
| `CurrentFrameID` | 最近消费的帧号。初始为 0，首次消费得到帧 1。 |
| `PendingFrames`、`HasPendingFrame` | 待执行的完整帧数及是否可消费。时钟不限制补帧或丢弃积压。 |
| `TryConsumeFrame(out context)` | 消费一帧并递增帧号。预算不足时返回 false 和默认上下文，时钟保持原状。 |
| `TimeUntilNextFrame` | 距下一帧需要的时间源计数，向上取整。已有完整待执行帧时为 0。 |
| `InterpolationAlpha` | 不足一帧的进度，范围为 [0, 1)，仅用于表现。即使有积压也只返回分数部分。 |
| `Reset(currentFrameID)` | 指定最近已完成的帧号，默认 0。清空积压和余量，保留帧率和时间源频率。 |

时间累计采用整数运算，中间乘积超出 64 位时扩宽计算。待执行帧数或消费后的帧号超出对应范围时抛出 `OverflowException`，
本次操作不会部分更新时钟。成功消费后，业务异常不会自动撤销该帧。

## 帧上下文与换算

[FixedFrameContext](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick/FixedFrameContext.cs) 只携带不可变的 `FrameID` 和 `FrameRate`。
重放可以单独构造上下文。单帧步长按 `1 / FrameRate` 表示，连续移动由模拟层保留积分余数。

[FixedFrameMath](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick/FixedFrameMath.cs) 提供毫秒与逻辑帧数的双向整数换算，调用方选择向下或向上取整。
例如 30 Hz 下，250 ms 对应 7.5 帧。允许提前结束时可用 `MillisecondsToFramesFloor` 得到 7 帧，
要求至少持续 250 ms 时用 `MillisecondsToFramesCeil` 得到 8 帧。反向换算使用 `FramesToMillisecondsFloor` 或 `FramesToMillisecondsCeil`。
负毫秒数或非正帧率会抛出 `ArgumentOutOfRangeException`，结果越界会抛出 `OverflowException`。

## 驱动层接入边界

[MOBA 双端](../MobaDemo.md#双端共享战斗逻辑)在开局时各自创建驱动和时钟。房间等待时间不计入战斗。

- M1-07 的 `ServerBattle` 用一次性定时器在 Game 线程唤醒本局的 `FixedTickScheduler`，每次最多执行 4 帧并保留积压。
- M1-08 的 `ClientBattle` 在渲染帧内执行 0～4 个逻辑步，随后由 `BattlePresentation` 插值一次。
- 双端通过 `Moba.Shared.Battle.dll` 调用 `BattleInstance.FixedTick` 推进单步。[网络校时](NetworkTime.md) 独立估算 Game 时间，不修改本地逻辑帧号。
