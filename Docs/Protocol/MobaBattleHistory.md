# MOBA 权威帧历史与输入缓存

联机客户端每局保存待处理快照、已应用的权威帧和未确认输入。

| 数据 | 持有者 | 上限 | 满时处理 |
| --- | --- | --- | --- |
| 待应用的 `BattleFrameSnapshot` | `ClientBattleFrameStateSync` | 1 MiB 消息数据 | 超出上限时停止状态同步，防止跳过差异 |
| 已应用的 `BattleAuthoritativeFrame` | `ClientBattleFrameStateSync` | 64 帧 | 循环复用最早一帧的槽位 |
| 待确认的 `ClientBattleInputRecord` | `ClientBattleInput` | 128 条 | 拒绝新提交，保留原有指令 |
| 本人预测的 `BattleHeroState` | `ClientBattlePrediction` | 相邻 2 帧 | 恢复时两端取同一权威值，随后正向模拟和重模拟每步都更新两端 |

英雄组件持有当前模拟状态。同步层从快照独立重建 [BattleFrameState](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleFrameState.cs)，将十名英雄的权威状态、当步事件、帧末时间和输入确认保存在同一条历史记录中。
时间轴使用这份历史的帧号范围，表现层只读查询播放端点。两者都不维护额外的权威帧副本。

## 连续帧历史

共享库的 [FrameHistory<T>](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick/FrameHistory.cs)
采用固定容量的环形数组。构造时指定正容量，单线程读写。按帧号取模定位槽位，读写均为 O(1)。
首帧可从任意正帧号开始，此后严格递增 1。零帧号、重复、倒退或跳帧都会在修改槽位之前抛出异常。

| 接口 | 行为 |
| --- | --- |
| `Capacity`、`Count` | 容量与当前记录数 |
| `OldestFrameID`、`LatestFrameID` | 最早和最新帧号，空历史均为 0 |
| `FrameHistory(int capacity)` | 普通模式，调用 `Add(frameID, value)` 按值写入。引用类型由调用方保证内容稳定 |
| `FrameHistory(int capacity, Func<T> createSlot)` | 复用模式，仅支持引用类型。构造时每个槽位调用一次工厂，每次应创建一个独立的非空对象 |
| `T Add(ulong frameID)` | 复用模式追加帧并返回该槽位对象。新帧号立即生效，调用方须在读取前完整覆写内容 |
| `TryGet(ulong frameID, out T value)` | 核对槽位中的完整帧号。零、已覆盖或尚未写入的帧均返回 `false` 和默认值 |
| `Clear()` | 所有旧帧号失效，下一次写入可以从新帧号开始。普通模式清除值和引用，复用模式保留对象和其中的内容 |

例如第 100 帧首次收到全量，第 163 帧应用后历史刚好写满。应用第 164 帧后可查 101～164，查询 100 返回 `false`。
两种写入方式不能混用。同步层用复用模式预分配 64 个 [BattleAuthoritativeFrame](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync/BattleAuthoritativeFrame.cs) 和对应的英雄数组。
另有一份用于解码的暂存帧。第 164 帧复用第 100 帧的槽位，`Commit` 将校验通过的暂存帧与槽位里的旧帧交换，旧帧供下一次解码复用。

## 权威帧提交

[状态帧同步](MobaBattleFrameSnapshot.md)在收包时只推进 `LastReceivedServerFrameID`。
每次联机更新开始时按序应用最多 64 份待处理快照，剩余快照继续排队。一次处理多帧时，空差异和有变化的帧都各自留下记录。

1. 校验时间和确认号，调用 `BattleFrameStateCodec.TryDecode`。全量独立还原十个席位和世界快照，差异先复制前一权威帧，再覆盖变化席位并按 ID 合并动态集合。空差异沿用前一权威帧的英雄和世界状态并清空事件，整个过程不读取本地模拟结果。
2. 整帧校验通过后，`ApplyProxyState` 只更新代理实体。全量帧跨过旧历史的末尾时，从这份全量开始新的连续记录。缺少前序帧的差异无法应用。
3. 按有效累计确认清理输入，提交权威帧、帧末时间和累计确认。每个 [BattleHeroState](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleHeroState.cs) 包含定点位置、朝向、碰撞半径和可续算的[移动状态](MobaBattleFrameSnapshot.md#移动状态)。
   量化方向、方向移动积分余数、速度、移动限制和运动状态按值保存。AI 路径只由服务端模拟持有。历史不持有实体、组件或原始快照数组。

`OldestServerFrameID` 与 `LastAppliedServerFrameID` 标识可查区间。查询使用服务端帧号，客户端 `CurrentFrameID` 独立推进。
`TryGetFrame` 返回 [AuthoritativeFrameInfo](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync/AuthoritativeFrameInfo.cs) 只读视图，保留 `ServerFrameID`、`ServerTimeUs` 和 `LastProcessedCommandSeq`，并通过 `Heroes` 按席位访问状态。
快照头的 `InputArrivalMargin` 只在确认推进时参与[链路统计](../MobaNetworkTiming.md#网络抖动统计与自适应缓冲大小调节)。余量和发送时基线均不写入权威历史，重放不更新统计。

```csharp
if (battle.FrameStateSync.TryGetFrame(serverFrameID, out var frame))
{
    var hero = frame.Heroes[seatId - 1];
    var position = hero.Position;
    var animation = hero.CurrentAnimation.Type;
}
```

读取视图不会复制英雄数组。仅在对应帧有效时使用视图，槽位被覆盖、历史清空或对局结束后须重新查询。
[表现层](../MobaNetworkTiming.md#下行姿态缓冲与播放)按播放时间只读查询相邻帧。播放余量取决于最新已应用帧与播放位置的距离，与待处理队列长度和历史容量无直接对应关系。
[本人预测](../MobaNetworkTiming.md#本人寻路与移动预测)期间直接读取相邻的预测状态，代理继续读取权威历史。预测状态不能作为权威差异的解码基准。

## 事件交付

[权威帧视图](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync/AuthoritativeFrameInfo.cs) 的 `Events` 只描述该步。解码先清空暂存槽的旧事件，只继承前一帧的英雄数据。代理恢复和预测重放均不调用表现层。
[播放游标](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleEventCursor.cs) 在表现时按顺序交付上次消费帧之后至当前渲染帧的全部事件。开局第一帧正常播放，连续 Full 与 Delta 使用相同规则。中途加入、缺口或历史覆盖后，以最早可用帧建立基准，跳过基准及更早的反馈。跳转和重开规则见[战斗表现](../MobaPresentation.md#资源反馈与回放)。

## 未确认输入

[有序输入与确认](MobaBattleInput.md)按 `CommandSeq` 累计确认。`battle.Input.PendingCommands` 可按提交顺序遍历，通过 `Count` 读取数量。
编码时复制调用方的参数，缓存复用编码后的消息数组。发送失败或队满时 `SendCommand` 返回 `false`，输出序号为 0，不消耗序号。
缓存保留发送时的 `TargetFrameID`，校时变化不会改写它。即使已过建议帧，指令也可能仍在服务器队列中，只有累计确认才能移除它。
`record.Input` 是原始指令。`record.PredictedFrameID` 记录最近一次本地执行帧，0 表示尚未预测。恢复时保留该值，只将[本地消费进度](MobaBattleInput.md#预测与重放)重置到基准帧的累计确认。
同一条未确认指令每次恢复后都可以再次执行，但在同一轮模拟中最多执行一次。重放不需要复制队列或保存完整的预测历史。

假设已提交 1～5，当前没有确认。收到多帧后在同一轮客户端更新中依次应用，结果如下。

| ServerFrameID | 快照携带的确认 | 历史中的累计确认 | 剩余输入 |
| --- | --- | --- | --- |
| 100 | 2 | 2 | 3、4、5 |
| 101 | 0 | 2 | 3、4、5 |
| 102 | 2 | 2 | 3、4、5 |
| 103 | 4 | 4 | 5 |

即使第 3 条被玩法拒绝，确认到 4 时也一并移除。确认号为 0 表示本帧无新确认。
非零确认回退、超过已提交序号或应用失败时，状态同步停止，保留最后成功帧的历史与未确认输入。

## 生命周期

`ClientBattle.UnInit` 清空待应用快照、历史和未确认输入，重置收发进度。退出房间或重新入房会结束旧局。
同房再开创建新的 `ClientBattle`，旧局消息由 `BattleId` 隔离。服务端继续使用每位玩家独立的输入队列，无需保存客户端历史。
