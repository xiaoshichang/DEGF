# 固定逻辑帧时钟

[FixedTick.dll](../../ShareLibrary/FixedTick/FixedTick.csproj) 提供单线程使用的逻辑帧时钟、帧上下文和时间换算。
命名空间为 `FixedTick`，仅依赖 .NET Standard 2.1，[可独立构建](../Infrastructure.md#独立固定逻辑帧时钟)。
调用方采集单调时间、决定消费多少帧并调用业务。时钟不读取系统时间，不创建线程或定时器。

## 累计与消费

构造 [FixedTickClock](../../ShareLibrary/FixedTick/FixedTickClock.cs) 时指定每秒逻辑帧数 `TickRate` 和时间源每秒计数 `Frequency`。
二者必须为正且在实例生命周期内固定。传入 `Stopwatch.GetTimestamp()` 的差值时使用 `Stopwatch.Frequency`，传入毫秒数时使用 1000。

```csharp
using FixedTick;

var clock = new FixedTickClock(tickRate: 30, frequency: 1000);
clock.Advance(300);
for (int i = 0; i < 4 && clock.TryConsumeTick(out var frame); ++i)
{
    // 在这里按 frame.Tick 和 frame.TickRate 模拟一帧。
}
// 当前帧号为 4，仍有 5 帧可消费。下一次调度可直接继续消费。
```

| 接口 | 行为 |
| --- | --- |
| `Advance(elapsed)` | 只接受非负增量。将 `elapsed × TickRate + 上次余数` 除以 `Frequency`，商加入待执行帧数，余数留到下次。 |
| `CurrentTick` | 最近消费的帧号。初始为 0，首次消费得到帧 1。 |
| `PendingTicks`、`HasPendingTick` | 待执行的完整帧数及是否可消费。时钟不限制补帧或丢弃积压。 |
| `TryConsumeTick(out context)` | 消费一帧并递增帧号。预算不足时返回 false 和默认上下文，时钟保持原状。 |
| `TimeUntilNextTick` | 距下一帧需要的时间源计数，向上取整。已有完整待执行帧时为 0。 |
| `InterpolationAlpha` | 不足一帧的进度，范围为 [0, 1)，仅用于表现。即使有积压也只返回分数部分。 |
| `Reset(currentTick)` | 指定最近已完成的帧号，默认 0。清空积压和余量，保留帧率和时间源频率。 |

时间累计采用整数运算，中间乘积超出 64 位时扩宽计算。待执行帧数或消费后的帧号超出对应范围时抛出 `OverflowException`，
本次操作不会部分更新时钟。成功消费后，业务异常不会自动撤销该帧。

## 帧上下文与换算

[FixedTickContext](../../ShareLibrary/FixedTick/FixedTickContext.cs) 只携带不可变的 `Tick` 和 `TickRate`。
重放可以单独构造上下文。单帧步长按 `1 / TickRate` 表示，连续移动由模拟层保留积分余数。

[FixedTickMath](../../ShareLibrary/FixedTick/FixedTickMath.cs) 提供毫秒与 Tick 的双向整数换算，调用方选择向下或向上取整。
例如 30 Hz 下，250 ms 对应 7.5 帧。允许提前结束时可用 `MillisecondsToTicksFloor` 得到 7 帧，
要求至少持续 250 ms 时用 `MillisecondsToTicksCeil` 得到 8 帧。反向换算使用 `TicksToMillisecondsFloor` 或 `TicksToMillisecondsCeil`。
负毫秒数或非正帧率会抛出 `ArgumentOutOfRangeException`，结果越界会抛出 `OverflowException`。

## 驱动层接入边界

以下接入由[开发计划](../MobaDevelopmentPlan.md)的后续工作完成。

- M1-07 为每个 Game 节点建立一个调度器，在同一逻辑线程按各空间的截止时间唤醒，控制补帧上限并保留积压。
- M2-01 由启用固定更新的 Space 分别持有时钟并注册。新建空间从自己的注册时刻累计，恢复暂停时重建采样基准，避免补回暂停时间。
- M1-08 由客户端驱动层采集时间、推进逻辑并更新表现。网络校时、预测重放和状态恢复的策略均留给调用方。
