# MOBA 有序输入与确认

每条主动指令经一次 [Avatar RPC](RpcAndSystemCommand.md#moba-battle-messages) 上行。客户端为本局本人的所有操作分配统一序号，
服务端为每位绑定玩家维护独立 FIFO。正常连接沿用框架可靠有序的投递，业务层不重排、不等待缺号、不重传。

## 一条指令的路径

1. 客户端调用 `battle.Input.SendCommand(type, arguments, out seq)`。输入层分配序号，编码器写入序号、建议执行帧和类型。
2. `ServerMOBAAvatar.SubmitBattleInput` 使用当前会话和房间定位本局，校验 `BattleId` 和主控关系。Game 在收到该 RPC 时确定最早执行帧。
3. `ServerBattleInput` 解码公共头。对应玩家的队列过滤旧序号，裁定计划执行帧并排到队尾。此时还没有执行玩法。
4. 服务端在 `BattleInstance.FixedTick` 内先恢复到期法力，再按主控单位编号升序访问各队列，最后推进移动。下发权威快照后进入帧末回调。
5. [权威快照](MobaBattleFrameSnapshot.md)携带接收者本人的累计输入确认和到达余量。客户端成功应用后可读取 `battle.FrameStateSync.LastProcessedCommandSeq`，没有独立 ACK 消息。

客户端发送成功、服务端入队、逻辑帧已处理是三个不同的时刻。客户端应用携带处理结果的权威帧后，才清理[已确认的输入](MobaBattleHistory.md)。

## 共享指令格式

[M4-04 上行目标帧与稀疏输入](../MobaNetworkTiming.md#上行目标帧与稀疏输入)在序号与类型之间增加必填的 `TargetFrameID`。
即使不建议执行帧，也要写入一个零字节。输入头没有版本号，新旧格式不能混用，客户端和服务器需同步更新。

[BattleInputCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Input/BattleInputCodec.cs) 和
[BattleInput](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Input/BattleInput.cs) 位于 `Moba.Shared.Battle`，命名空间 `Moba.Battle`。

| 顺序 | 字段 | 编码 | 含义 |
| --- | --- | --- | --- |
| 1 | `CommandSeq` | VarUInt32，1～5 字节 | 非零序号，方向输入、攻击和技能共用 |
| 2 | `TargetFrameID` | VarUInt64，1～10 字节 | 建议执行帧，零表示按收包时刻调度 |
| 3 | `CommandType` | Byte | 操作类型。具体取值由玩法定义 |
| 4 | `Payload` | 剩余所有字节 | 业务参数，可为空，无第二个长度前缀 |

`BattleId` 在外层 RPC 中。服务器决定玩家、会话、执行单位和实际执行帧。
指令总长为 3～1,024 字节。公共头长 3～16 字节，按实际头长计算可用参数空间，最短头可带 1,021 字节，最长头可带 1,008 字节。
例如 `AC 02 C8 01 01 00 00 4E 20 FF FF D8 F0` 的序号是 300，建议第 200 帧执行，类型是 1，业务参数为最后 8 字节。
详见[编解码示例](MobaBattleSerialization.md#完整载荷示例)。

`TryDecode` 拒绝长度越界、序号为零或缺少类型的指令。序号和建议帧的变长编码若截断、溢出或未使用最短表示，也会拒绝整条指令。这些消息不推进输入进度。
解码成功时 `Payload` 引用 RPC 分配的本条消息数组，排队期间不复制或改写。具体指令处理函数负责类型、参数长度、值域和游戏规则校验。

## 移动与停止

[BattleMovementCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementCodec.cs) 只定义一种移动指令 `MoveDirection = 3`。双端在逻辑帧内的输入阶段调用 `BattleMovementSystem.ProcessCommand`。
参数固定为逻辑 X、Y 两个有符号字节，各分量范围 −127～127。零向量表示释放摇杆，没有独立的停止指令。

| 操作 | 参数 | 完整示例 |
| --- | --- | --- |
| 起步或转向 | `(90, −90)` | `01 00 03 5A A6`，序号 1，按收包时刻调度，方向 (90, −90) |
| 回中或松手 | `(0, 0)` | `02 00 03 00 00`，序号 2，按收包时刻调度，结束方向移动 |

双端只对非零方向做定点归一化。零方向只在方向移动时清除方向和积分余数，保留朝向，不打断路径。服务器根据主控英雄的权威位置、速度和半径执行[移动与滑墙](../MobaNavigation.md#导航与移动)，客户端不提交位置、速度或位移。
同帧有效指令按序切换方向或停止，随后只推进一次移动。未知类型（包括已移除的类型 1 和 2）、长度错误或分量越界按业务拒绝确认，保留原状态。
会话失效或被替换时清空旧队列，在处理新会话首步前清除旧移动。解除主控绑定也会停止移动。保持方向期间无需发包，不能因收不到新指令而停步。

## 客户端发送

[ClientBattleInput](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Logic/ClientBattleInput.cs) 由 `ClientBattle.Input` 持有。
客户端要求本人已完整入房、当前对局仍然有效且 `Players.TryGetLocalEntityId` 成功。

- 将摇杆世界单位方向的分量乘 127 并四舍五入。起步立即提交，持续转向每个逻辑步只取最新值，量化值相同不重复发送。回中、松手和取消时丢弃尚未发送的转向并立即提交 `MoveDirection(0, 0)`。
- 本地队满保留最新摇杆意图。所有在途输入确认后，用同帧权威方向校准已提交值。若两者不同，按新序号提交当前意图，零方向也遵循这一规则。
- [本人预测](../MobaNetworkTiming.md#本人寻路与移动预测)运行时使用[时间轴建议值](../MobaNetworkTiming.md#上行目标帧与稀疏输入)，其他情况传零。内部重载可显式传入 `targetFrameID`，发送和缓存使用同一份建议帧。
- 每个新对局从序号 1 开始。`LastSentCommandSeq` 初始为零，只在本地 RPC 提交成功后推进。
- `BattleInputCodec.TryEncode` 的缓存重载同时返回消息数组和引用其参数区的 `BattleInput`。提交成功后将指令包装为 `ClientBattleInputRecord` 加入 `PendingCommands`。
- 所有方向共用 128 条未确认队列容量。快照接收异常停止后释放摇杆并禁止新方向。已提交的指令不会被覆盖或重发。
- 返回 `false` 时输出序号为零，不占用候选序号。序号到达 `uint.MaxValue` 后继续提交会抛出 `OverflowException`，不回绕。
- 在当前客户端生命周期中，离房或更换本人会结束旧对局。旧 `ClientBattle` 引用无法在新对局发送指令。

## 预测与重放

正向预测和[权威恢复后的重模拟](../MobaNetworkTiming.md#本人校正与重放)在 `BattleInstance.FixedTick` 内通过 `ClientBattleInput.FixedTick` 消费同一份未确认队列。采集和发送输入留在逻辑步外。

| 进度 | 更新规则 |
| --- | --- |
| `LastSentCommandSeq` | 本地成功提交的最高序号。重放不发包，也不修改它 |
| `LastProcessedCommandSeq` | 权威累计确认。确认后移除已处理的输入，服务器拒绝的输入也一并移除 |
| `_lastPredictedCommandSeq` | 当前模拟已消费到的序号。每次恢复时设为该权威帧的累计确认，随后按本地执行顺序前进 |

1. 依次跳过序号不大于本地消费进度的记录。优先使用最近一次实际执行的 `PredictedFrameID`，尚未执行时使用原始 `TargetFrameID`。
2. 首条未到期的指令阻塞后续指令。逾期输入和未确认的零目标帧输入在恢复后的首个可用步执行。校时恢复或通过 `battle.debug.prediction on` 重新接管时同样处理。
3. 双端共用 `BattleInput.MaxCommandsPerFrame`，每人每帧最多处理 8 条。按原始参数执行后更新本地消费序号和实际预测执行帧，不改写建议帧。同一逻辑步内只推进一次移动。

例如序号 10 原本在 105 执行，权威帧 107 仍只确认到 9。恢复后，序号 10 最早在 108 重放，若该步可执行则记录 `PredictedFrameID = 108`。
若 107 已确认到 10，该记录已经出队。即使客户端此前还未执行它，也直接采用权威结果。

## 服务端调度

[FixedTickScheduler](../../Server/MOBA/Moba.Server/Timing/FixedTickScheduler.cs) 以[开局数据](MobaBattleSerialization.md#开局数据)的 `BattleStartTimeUs` 为起点。
对同一局使用和固定帧时钟一致的计数频率，按整数计算，避免将 30 Hz 近似为 33 毫秒。

```text
elapsedFrames = floor((receivedTimeUs - BattleStartTimeUs) × frameRate / 1,000,000)
earliestFrameID = max(currentFrameID, elapsedFrames) + 1
```

这里的接收时刻取 Game 处理输入 RPC 的时刻。恰在帧边界收到的输入最早归入下一帧。
例如开局 105 ms 时已经过 3 个完整帧周期，即使服务端只完成了第 1 帧，第 2、3 帧补帧也不能使用该输入，最早在第 4 帧处理。
若前面仍有积压，实际处理可以更晚。

[ServerBattleInput](../../Server/MOBA/Moba.Server/Battle/ServerBattleInput.cs) 按玩家绑定维护
[PlayerInputQueue](../../Server/MOBA/Moba.Server/Battle/PlayerInputQueue.cs)。每条接纳的输入在入队时裁定一次，队列保存计划帧和原始指令。

```text
ScheduledFrameID = clamp(TargetFrameID, EarliestFrameID, EarliestFrameID + 4)
```

例如收包下限为 101，服务器接受的计划帧区间为 101～105。4 帧限制单条指令主动要求的等待量，客户端额外缓冲从 1 帧起步，在 0～2 帧内调整。

| 建议帧 | 计划帧 | 原因 |
| ---: | ---: | --- |
| 0 | 101 | 未指定 |
| 99 | 101 | 已迟到，顺延，不回滚 |
| 101 | 101 | 刚好赶上 |
| 102 | 102 | 提前 1 帧到达 |
| 105 | 105 | 窗口上界 |
| 110 或 `ulong.MaxValue` | 105 | 过远，截到上界 |

每人最多排队 64 条，每帧最多消费 8 条。只看队首，未到期时继续处理其他玩家。队首阻塞和消费上限都可能使实际执行晚于计划帧。
例如序号 1、2、3 分别计划在 105、104、103 帧执行，且均已入队。直到 105 帧才按 1、2、3 依次执行，本帧仍只推进一次移动。
空队列不阻塞模拟，也不代表网络异常。

### 玩法处理入口

`battle.Input.CommandHandler` 是服务端单一的同步处理入口。参数依次为 `FixedFrameContext`、权威 `BattleEntityId` 和 `BattleInput`。
其中 `context.FrameID` 是本次执行帧，输入处理时 `Battle.CurrentFrameID` 仍是上一帧号。

- 处理函数正常返回，表示本条指令已作出最终处理。执行成功和业务拒绝都会推进确认，未安装处理函数时按拒绝处理。
- 未知指令、非法参数或玩法规则不允许时，应在修改状态前拒绝。解析不可信参数时应在具体消息入口处理解码失败。
- 意外异常继续传给调度器，由原有失败流程结束本局。队列不重试。

### 累计确认

帧末调用 `battle.Input.TryGetInputProgress(avatarId, sessionId, out seq, out margin)`。
仅当前已绑定且就绪的会话可以查询，未处理任何指令时返回 `true` 和零。查询失效时返回 `false`，确认号为零。两种情况的余量均为 `BattleFrameSnapshot.NoInputMargin`（−128）。

入队时按 `TargetFrameID − EarliestFrameID` 记录到达余量，迟到超过 127 帧按 −127 反馈。零目标、超过收包下限后 4 帧的目标和队满拒绝均无样本。已入队而后被业务拒绝的操作仍能反映收包时刻。
即使同帧处理多条，也只下发最终确认序号的余量。没有新确认时重复同一对值。若最终确认跳到队满拒绝的序号，余量同时改为 −128。

客户端在发送时保留同一时刻的半 RTT 基线 `BaseTargetFrameID`，不写入指令。确认推进时仅用序号相符的记录计算一次[上行所需缓冲](../MobaNetworkTiming.md#网络抖动统计与自适应缓冲大小调节)，再释放记录。重放和重复确认都不产生样本。

| 情况 | 处理及确认规则 |
| --- | --- |
| 输入已入队，尚未到期 | 不确认 |
| 已执行或明确拒绝 | 处理返回后推进到该序号 |
| 序号重复或小于已接收的最大序号 | 丢弃，不重复执行 |
| 序号向前跳过 | 缺号视为放弃，后续迟到也不执行 |
| 队列已满 | 保留旧指令，拒绝新指令，仅记最新接收序号和最早执行帧 |

确认号 N 保证该会话中序号不大于 N 的指令不会再执行，不保证每条都成功。
例如 1～64 均已入队，65 因队满被拒绝。第一帧若只处理了 1～8，确认号只能到 8。
待队列排空且已到 65 的收包下限时，确认号可以到 65。被拒绝的 65 无需等待其建议的未来帧。若期间已接纳 66，处理 66 时也能一并覆盖 65。

## 生命周期

- 开局时 `Players.Init` 按冻结席位绑定真人，每人一个队列。AI 没有队列。运行中 `Players.BindPlayer` 和 `Players.UnbindPlayer` 同步创建和移除队列。
- 当前演示中，成员主动离房会结束本局，清空所有绑定和队列。
- 断线保留主控关系。消费前检查会话是否仍然就绪并属于同一次连接，失效时清空旧输入。新会话首条有效输入到达时也会清空旧进度。
- 同一局换会话后，即使尚未有新输入，旧会话也不能查询进度，新会话只能查询到零。
- `EndBattle` 清空队列、回调、进度和绑定。同房重开使用新的 `BattleId`，旧局消息无法进入新局队列。
