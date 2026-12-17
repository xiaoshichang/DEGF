# MOBA 权威帧历史与输入缓存

客户端每局保存三类数据。接收、应用和确认发生在不同阶段，三者分别管理容量。

| 数据 | 持有者 | 上限 | 满时处理 |
| --- | --- | --- | --- |
| 已接收、待应用的 `BattleFrameSnapshot` | `ClientBattleFrameStateSync` | 1 MiB 消息数据 | 超出上限时停止状态同步，防止跳过差异 |
| 已应用的 `AuthoritativeFrameInfo` | `ClientBattleFrameStateSync` | 64 帧 | 覆盖最早一帧 |
| 已成功提交、待确认的 `BattleInput` | `ClientBattleInput` | 128 条 | 拒绝新提交，保留原有指令 |

当前[移动状态](MobaBattleFrameSnapshot.md#移动状态)由英雄组件持有。帧历史只保存帧号、时间和累计确认，不复制英雄姿态与路径。

## 连续帧历史

共享库的 [FrameHistory<T>](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/FixedTick/FrameHistory.cs)
采用固定容量的环形数组。构造时指定正容量，单线程读写。按帧号取模定位槽位，读写均为 O(1)。

| 接口 | 行为 |
| --- | --- |
| `Capacity`、`Count` | 容量与当前记录数 |
| `OldestFrameID`、`LatestFrameID` | 最早和最新帧号，空历史均为 0 |
| `Add(ulong frameID, T value)` | 首帧可从任意正帧号开始，此后严格递增 1。零帧号、重复、倒退或跳帧会抛出异常，原记录不变 |
| `TryGet(ulong frameID, out T value)` | 核对槽位中的完整帧号。零、已覆盖或尚未写入的帧均返回 `false` 和默认值 |
| `Clear()` | 清空槽位并释放保存的引用，保留已分配数组，下一次写入可从新帧号开始 |

例如第 100 帧首次收到全量，第 163 帧应用后历史刚好写满。应用第 164 帧后可查 101～164，查询 100 返回 `false`。
历史按值保存传入的 `T`，引用对象由调用方保证内容稳定，不做深拷贝。

## 权威帧提交

[状态帧同步](MobaBattleFrameSnapshot.md)在收包时只推进 `LastReceivedServerFrameID`。
每次本地 `FixedTick` 开始前按序应用最多 64 份待处理快照，剩余快照继续排队。一次处理多帧时，空差异和有变化的帧都各自留下记录。

1. 校验时间和确认号，调用 `ApplyState`。应用成功且本局仍在运行时，才能提交该帧。
2. 全量帧跨过旧历史的末尾时，从这份全量开始新的连续记录。缺少前序帧的差异无法应用。
3. 按有效累计确认清理输入。记录 [AuthoritativeFrameInfo](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/AuthoritativeFrameInfo.cs)，
   保存 `ServerFrameID`、`ServerTimeUs` 和截至该帧的 `LastProcessedCommandSeq`。

通过 `battle.FrameStateSync.TryGetFrame(serverFrameID, out var frame)` 查询。
`OldestServerFrameID` 与 `LastAppliedServerFrameID` 标识可查区间。查询使用服务端帧号，客户端 `CurrentFrameID` 独立推进。

差异载荷依赖上一帧，单独保存一份差异无法还原该帧。当前历史仅保存权威进度，不持有原始快照数组。
[M4-02](../MobaNetworkTiming.md#下行姿态缓冲与播放)计划在表现层另存逐帧还原的姿态，包括空差异对应的姿态。
播放余量取决于显示时刻与最新可用姿态的距离，不能从待处理队列的消息数或进度历史容量推算。
[M4-07](../MobaNetworkTiming.md#本人校正与重放)再将本人预测执行帧与未确认指令关联，用于权威校正后的输入重放。

## 未确认输入

[有序输入与确认](MobaBattleInput.md)按 `CommandSeq` 累计确认。`battle.Input.PendingCommands` 可按提交顺序遍历，通过 `Count` 读取数量。
编码时复制调用方的参数，缓存复用编码后的消息数组。发送失败或队满时 `SendCommand` 返回 `false`，输出序号为 0，不消耗序号。

假设已提交 1～5，当前没有确认。收到多帧后在同一次本地逻辑步前依次应用，结果如下。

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
