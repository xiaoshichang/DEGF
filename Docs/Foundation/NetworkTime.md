# 网络时间同步

[NetworkTimeSync](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/NetworkTimeSync.cs) 是按需注册的客户端 `GameplaySystem`。
它通过本人 Avatar 的 RPC 估算当前 Game 的单调时间。MOBA 在 `MobaGameInstance.Init` 注册，MMO 默认关闭。
Game 仅响应请求，Gate 使用已有路由和会话校验。原有心跳独立运行。

## 查询时间

在注册了校时系统的客户端，从 `GameInstance` 获取 [NetworkClock](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/NetworkClock.cs)。
所有时间量均以微秒表示。只有 `IsSynchronized` 为真时才使用估算值。

```csharp
var clock = game.GetGameSystem<NetworkTimeSync>()?.Clock;
if (clock?.IsSynchronized == true)
{
    long gameTimeUs = clock.EstimatedServerTime;
    long offsetUs = clock.ClockOffset;
    long rttUs = clock.RoundTripTime;
    long jitterUs = clock.Jitter;
}
```

估算值更新到最近一次收样或系统更新的时刻。它没有日历含义，不能跨 Game 直接比较。
Game 线程可能积压逻辑帧，权威战斗帧仍需由服务器单独提供。网络时钟不会调用 `FixedTickClock.Reset` 或修改战斗帧号。

[MOBA 战斗时间轴](../MobaNetworkTiming.md#三条时间轴)在 `ClientBattle` 内结合本局 `BattleStartTimeUs` 和权威历史，维护服务器估算进度、本人预测目标与远端播放位置。
公共校时系统继续提供 Game 时间和往返统计，`Jitter` 反映 RTT 的变化，无法单独描述上行输入或下行快照的抖动。

## 四时间戳与采样

双端使用 [MonotonicTime](../../Client/Shared/DEFramework/Scripts/DE.Share.Foundation/MonotonicTime.cs) 将 `Stopwatch` 计数转换为微秒。
沿用 Avatar RPC 支持的 `int` 序号、`ulong` 时间戳和 `Guid` 时间源标识。客户端用有符号的 `long` 计算偏移。

1. 客户端在 `IsClientWorldInitialized` 为真且登录有效后记录 T0，MOBA 大厅也可以采样。随后发送 `RequestTimeSync(sequence, T0)`。Gate 转到当前承载本人的 Game。
2. [服务端会话组件](../../Server/Framework/DE.Server/Entities/Avatar/ServerAvatarSessionComponent.cs) 在 RPC 入口记录 T1，回复前记录 T2。
   Game 立即回复 `OnTimeSync(sequence, T0, source, T1, T2)`，无需等待战斗帧。
3. [客户端本人](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Entities/Avatar/ClientPlayerAvatar.cs) 在 RPC 入口记录 T3。
   只接受当前在途请求的序号和 T0。重复、过期、时间顺序非法或算出负 RTT 的响应均不采纳。

```text
RTT    = (T3 - T0) - (T2 - T1)
Offset = (T1 - T0) - floor(RTT / 2)
```

RTT 包含 Gate 转发、传输和两端排队的时间。偏移估算假设上下行耗时接近，链路不对称时会有误差。

## 过滤与生命周期

- 启动阶段每 200 ms 尝试采样，收满 3 个有效样本后可以使用估算值。稳定期每 2 秒采样，抖动达到 20 ms 时缩短到 500 ms。
  同时只保留一个请求，2 秒超时后使用新序号。渲染卡顿时不会补发多条请求。
- 平滑 RTT 使用新样本权重 1/8。抖动取相邻有效 RTT 差的绝对值，新样本权重 1/4。
- 在最近 16 个有效样本中按 RTT 从小到大选取最多 5 个，同延迟优先新样本。取偏移中位数作为目标。
  初始同步后，每次调整偏移的幅度最多为本地经过时间的 2%，在同一有效时间基准内保持单调。
- 进房或换房时废弃在途请求，暂时停止发布有效估算。首个有效响应确认来源后，同一 Game 复用原窗口，来源变化则重新积累样本。
  时间源标识由 Game 进程生成，进程重启后也会变化。
- 连续 10 秒没有有效样本、会话结束或实例销毁时清空估算。只结束战斗并留在原房间时继续校时。
