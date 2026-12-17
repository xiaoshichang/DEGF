# MOBA 有序输入与确认

每条主动指令经一次 [Avatar RPC](RpcAndSystemCommand.md#moba-battle-messages) 上行。客户端为本局本人的所有操作分配统一序号，
服务端为每位绑定玩家维护独立 FIFO。正常连接沿用框架可靠有序的投递，业务层不重排、不等待缺号、不重传。

## 一条指令的路径

1. 客户端调用 `battle.Input.SendCommand(type, arguments, out seq)`。只传业务参数，序号和类型由共享编码器写入。
2. `ServerMOBAAvatar.SubmitBattleInput` 使用当前会话和房间定位本局，校验 `BattleId` 和主控关系。Game 在收到该 RPC 时确定最早执行帧。
3. `ServerBattleInput` 解码公共头。对应玩家的队列过滤旧序号，将合法输入排到队尾。此时还没有执行玩法。
4. 每个服务端逻辑帧先按主控单位编号升序访问各队列，再调用 `BattleInstance.FixedTick`，下发权威快照后进入帧末回调。
5. [权威快照](MobaBattleFrameSnapshot.md)携带接收者本人的累计输入确认。客户端成功应用后可读取 `battle.FrameStateSync.LastProcessedCommandSeq`，没有独立 ACK 消息。

客户端发送成功、服务端入队、逻辑帧已处理是三个不同的时刻。客户端应用携带处理结果的权威帧后，才清理[已确认的输入](MobaBattleHistory.md)。

## 共享指令格式

下表描述 M3 线上格式。[M4-04 上行目标帧与稀疏输入](../MobaNetworkTiming.md#上行目标帧与稀疏输入)计划增加 `TargetFrameID`，
由服务器结合收包时刻裁定执行帧。当前消息没有该字段，右键改点和停止均按现有规则发送。

[BattleInputCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Input/BattleInputCodec.cs) 和
[BattleInput](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Input/BattleInput.cs) 位于 `Moba.Shared.Battle`，命名空间 `Moba.Battle`。

| 顺序 | 字段 | 编码 | 含义 |
| --- | --- | --- | --- |
| 1 | `CommandSeq` | VarUInt32，1～5 字节 | 非零序号，移动、停止、攻击和技能共用 |
| 2 | `CommandType` | Byte | 操作类型。具体取值由玩法定义 |
| 3 | `Payload` | 剩余所有字节 | 业务参数，可为空，无第二个长度前缀 |

`BattleId` 在外层 RPC 中。客户端不能通过公共头指定玩家、会话、执行单位或执行帧。
指令总长为 2～1,024 字节。序号 1～127 时参数最多 1,022 字节，使用 5 字节序号时最多 1,018 字节。
例如 `AC 02 01 00 00 4E 20 FF FF D8 F0` 的序号是 300，类型是 1，业务参数为最后 8 字节。
详见[编解码示例](MobaBattleSerialization.md#完整载荷示例)。

`TryDecode` 拒绝空包、超长、序号为零、非最短或越界的 VarUInt32，以及缺少类型的指令。这些消息不推进输入进度。
解码成功时 `Payload` 引用 RPC 分配的本条消息数组，排队期间不复制或改写。具体指令处理函数负责类型、参数长度、值域和游戏规则校验。

## 移动与停止

[BattleMovementCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementCodec.cs) 约定以下两种指令。
它们共用本人的 `CommandSeq`，均由 `BattleMovementSystem.ProcessCommand` 在逻辑帧开始前处理。

| 类型 | 参数格式 | 完整示例 |
| --- | --- | --- |
| `Move = 1` | 大端 Int32 X、Y，各为米数乘 10,000，分量在 [−100, 100] 米内 | `01 01 00 00 4E 20 FF FF D8 F0`，序号 1，目标 (2, −1) |
| `Stop = 2` | 无参数 | `02 02`，序号 2，停在当前权威位置 |

服务器以主控英雄的实际位置和半径调用[导航系统](../MobaNavigation.md)，以新路径覆盖旧路径。客户端不提交当前位置、速度或拐点。
点击障碍会修正终点。目标等于当前位置时清空路径。同帧多条有效指令按序替换路径，随后只推进一次移动。
未知类型、参数长度不符、越界或结果超过 128 个拐点时保留原路径，按业务拒绝确认。

## 客户端发送

[ClientBattleInput](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/ClientBattleInput.cs) 由 `ClientBattle.Input` 持有。
客户端要求本人已完整入房、当前对局仍然有效且 `Players.TryGetLocalEntityId` 成功。

- 每个新对局从序号 1 开始。`LastSentCommandSeq` 初始为零，只在本地 RPC 提交成功后推进。
- `BattleInputCodec.TryEncode` 的缓存重载同时返回消息数组和引用其参数区的 `BattleInput`。提交成功后将指令加入 `PendingCommands`。
- 未确认指令达到 128 条时暂停提交，待确认腾出空间后可继续提交。已提交的指令不会被覆盖或重发。
- 返回 `false` 时输出序号为零，不占用候选序号。序号到达 `uint.MaxValue` 后继续提交会抛出 `OverflowException`，不回绕。
- 在当前客户端生命周期中，离房或更换本人会结束旧对局。旧 `ClientBattle` 引用无法在新对局发送指令。

## 服务端调度

[FixedTickScheduler](../../Server/MOBA/Moba.Server/Timing/FixedTickScheduler.cs) 以[开局数据](MobaBattleSerialization.md#开局数据)的 `BattleStartTimeUs` 为起点。
对同一局使用和固定帧时钟一致的计数频率，按整数计算，避免将 30 Hz 近似为 33 毫秒。

```text
elapsedFrames = floor((receivedTimeUs - BattleStartTimeUs) × frameRate / 1,000,000)
earliestFrameID = max(currentFrameID, elapsedFrames) + 1
```

这里的接收时刻取 Game 处理输入 RPC 的时刻。恰在帧边界收到的输入归入下一帧。队列只保存换算后的 `earliestFrameID`。
例如开局 105 ms 时已经过 3 个完整帧周期，即使服务端只完成了第 1 帧，第 2、3 帧补帧也不能使用该输入，最早在第 4 帧处理。
若前面仍有积压，实际处理可以更晚。

[ServerBattleInput](../../Server/MOBA/Moba.Server/Battle/ServerBattleInput.cs) 按玩家绑定维护
[PlayerInputQueue](../../Server/MOBA/Moba.Server/Battle/PlayerInputQueue.cs)。同一玩家按到达顺序处理，不合并指令。
每个队列最多保存 64 条，每帧最多消费 8 条。队首尚未到期时停止该队列的消费，其他玩家仍继续处理。

### 玩法处理入口

`battle.Input.CommandHandler` 是服务端单一的同步处理入口。参数依次为 `FixedFrameContext`、权威 `BattleEntityId` 和 `BattleInput`。
其中 `context.FrameID` 是本次执行帧，进入共享模拟前 `Battle.CurrentFrameID` 仍是上一帧号。

- 处理函数正常返回，表示本条指令已作出最终处理。执行成功和业务拒绝都会推进确认，未安装处理函数时按拒绝处理。
- 未知指令、非法参数或玩法规则不允许时，应在修改状态前拒绝。解析不可信参数时应在具体消息入口处理解码失败。
- 意外异常继续传给调度器，由原有失败流程结束本局。队列不重试。

### 累计确认

帧末调用 `battle.Input.TryGetLastProcessedCommandSeq(avatarId, sessionId, out seq)`。
仅当前已绑定且就绪的会话可以查询，未处理任何指令时返回 `true` 和零。查询失效时返回 `false`，不能沿用旧会话的结果。

| 情况 | 处理及确认规则 |
| --- | --- |
| 输入已入队，尚未到期 | 不确认 |
| 已执行或明确拒绝 | 处理返回后推进到该序号 |
| 序号重复或小于已接收的最大序号 | 丢弃，不重复执行 |
| 序号向前跳过 | 缺号视为放弃，后续迟到也不执行 |
| 队列已满 | 保留旧指令，拒绝新指令，仅记最新接收序号和最早执行帧 |

确认号 N 保证该会话中序号不大于 N 的指令不会再执行，不保证每条都成功。
例如 1～64 均已入队，65 因队满被拒绝。第一帧若只处理了 1～8，确认号只能到 8。
待队列排空且已到 65 的最早执行帧时，确认号可以到 65。若期间已接纳 66，处理 66 时也能一并覆盖 65。

## 生命周期

- 开局时 `Players.Init` 按冻结席位绑定真人，每人一个队列。AI 没有队列。运行中 `Players.BindPlayer` 和 `Players.UnbindPlayer` 同步创建和移除队列。
- 当前演示中，成员主动离房会结束本局，清空所有绑定和队列。
- 断线保留主控关系。消费前检查会话是否仍然就绪并属于同一次连接，失效时清空旧输入。新会话首条有效输入到达时也会清空旧进度。
- 同一局换会话后，即使尚未有新输入，旧会话也不能查询进度，新会话只能查询到零。
- `EndBattle` 清空队列、回调、进度和绑定。同房重开使用新的 `BattleId`，旧局消息无法进入新局队列。
