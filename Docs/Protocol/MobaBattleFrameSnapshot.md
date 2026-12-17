# MOBA 状态帧同步

[ServerBattleFrameStateSync](../../Server/MOBA/Moba.Server/Battle/ServerBattleFrameStateSync.cs) 和
[ClientBattleFrameStateSync](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/ClientBattleFrameStateSync.cs)
分别由 `ServerBattle.FrameStateSync` 和 `ClientBattle.FrameStateSync` 持有。两端启动相同 `BattleId` 的战斗后，通过
[Avatar RPC](RpcAndSystemCommand.md#moba-battle-messages) 单向下发状态。收到状态不会启动战斗。

## 同步节奏与基准

服务器每完成一个 30 Hz 逻辑步，向每名就绪的房间成员发送一份快照。每次补帧也逐帧发送，无变化时仍发送快照头。
每位接收者的第一个快照为 `Full`，以后第 N 帧的 `Delta` 以上一个权威帧 N−1 为基准。
帧号同时确定顺序和差异基准，不另传快照序号或基准帧号。

| 服务端帧 | 已在房间的 A | 第 102 帧加入的 B | 该帧采集的公共载荷 |
| --- | --- | --- | --- |
| 100 | Full | 未加入 | Full |
| 101 | Delta | 未加入 | Delta |
| 102 | Delta | Full | Delta 与 Full 各一次 |
| 103 | Delta | Delta | Delta 一次 |

表中假设 A 在第 100 帧首次接收。首帧取决于当前对局、房间成员和客户端会话，可以晚于逻辑帧 1。
新会话单独建立基准，其他人的发送进度不受影响。结束对局清空所有记录和回调。
当前房间开局后禁止新成员加入。表中的 B 可对应重新接管的会话。开局数据发送成功后重置该成员的发送记录，避免客户端首次处理的状态只有差异。

## 传输格式

[BattleFrameSnapshot](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleFrameSnapshot.cs) 和
[BattleFrameSnapshotCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleFrameSnapshotCodec.cs)
位于 `Moba.Shared.Battle` 的 `Moba.Battle` 命名空间。`BattleId` 由外层 RPC 携带，内部按下表顺序使用[共享编解码器](MobaBattleSerialization.md)。

| 顺序 | 字段 | 编码 | 约定 |
| --- | --- | --- | --- |
| 1 | `ServerFrameID` | VarUInt64，1～10 字节 | 服务端已完成的逻辑帧号，从 1 开始 |
| 2 | `ServerTimeUs` | Int64，大端，8 字节 | 当前帧理论结束边界的 Game 单调时间，单位微秒，非负 |
| 3 | `LastProcessedCommandSeq` | VarUInt32，1～5 字节 | 接收者本人的累计处理进度，零表示没有可报告的确认 |
| 4 | `Type` | Byte，1 字节 | `Full = 0`，`Delta = 1`，其他值无效 |
| 5 | `Payload` | 全部剩余字节 | 业务定义的全量或差异数据，可以为空 |

头长 11～24 字节。含头总长最多 16,384 字节，预留最大头长后，业务数据在所有序号下都能使用的预算为 16,360 字节。
`TryEncode` 按实际头长检查总长度。`TryDecode` 拒绝截断、超长、非法 VarUInt 和无效头字段。解码后 `Payload` 引用本条 RPC 的数组。

沿用[开局示例](MobaBattleSerialization.md#开局数据)的 1,000,000 微秒起点。第 300 帧的逻辑时间锚点为 11,000,000 微秒，累计处理到指令 105，场上没有字段变化。该空差异帧占 12 字节。

```text
AC 02   00 00 00 00 00 A7 D8 C0   69   01
帧 300  时间 11000000              105  Delta
```

## 服务端帧末

1. `Input.ProcessInputs` 消费已到期的指令，`Battle.FixedTick` 完成当前逻辑步。
2. `FrameStateSync.AfterFixedTick` 遍历房间成员，跳过未就绪或正在退出的玩家。按接收会话决定发送全量或差异。
3. `CaptureState(type)` 只读采集当前帧公共数据。相同类型只采集一次，不同玩家的[输入确认号](MobaBattleInput.md#累计确认)单独写入各自的头。
4. `SendBattleState` 通过原有 RPC 提交发送。`LastSnapshotFrameID` 记录至少成功提交给一人的最近帧号。最后执行对局的可选帧末回调。

`FixedTickScheduler.GetFrameTimeUs` 从[开局数据](MobaBattleSerialization.md#开局数据)中的 `BattleStartTimeUs` 起算，使用与[网络校时](../Foundation/NetworkTime.md)相同的 Game 单调时间基准。

```text
ServerTimeUs = BattleStartTimeUs + floor(ServerFrameID × 1,000,000 / FrameRate)
```

每帧从起点独立计算，补帧不会把相邻逻辑帧的时间压缩到同一个发送时刻。时间锚点描述理论帧边界，服务器实际完成的进度以 `ServerFrameID` 为准。
同一房间相邻两次调度间隔达到 1 秒时，`FixedTickScheduler` 在 Game 日志中记录房间、间隔、当前帧号和待补帧数，便于排查快照集中到达的原因。

## 客户端接收与应用

- 收包时校验当前本人、房间和 `BattleId`。仅已初始化联机时间轴的对局接收快照。`FrameStateSync.Receive` 校验头部，忽略重复和旧帧，按序放入 FIFO。
  队列按快照消息数组的实际字节数累计，含快照头和玩法载荷，合计上限为 1 MiB。每份快照出队时扣回对应字节数。
  `LastReceivedServerFrameID` 只表示已入队的最高帧号。网络回调不应用状态，不推进确认。
- 每个本地逻辑步开始时，`FrameStateSync.BeforeFixedTick` 按序应用最多 64 份快照，剩余快照留到下一步。
  例如一次收到 270 份连续小差异且未超出字节上限，前四步各处理 64 份，第五步处理余下的 14 份。不能丢弃中间差异或提前确认输入。
  没有本地逻辑步的渲染帧仍更新时间轴并做表现插值，待处理快照保留到下一逻辑步。
- 按上式检查时间锚点与本局起点、帧号严格一致，非零确认不得回退或超过本局本人成功提交的最大序号。`ApplyState(snapshot)` 成功后才更新
  `LastAppliedServerFrameID`、`ServerTimeUs` 和 `LastProcessedCommandSeq`。零确认不会撤销已经发布的进度。
- 成功处理多份快照后，本地模拟仍只按自己的时钟消费当前这一步。不会用 `ServerFrameID` 重置 `FixedTickClock` 或 `BattleInstance.CurrentFrameID`，
  也不会在收包阶段写入 `Transform`。每份成功应用的快照都分别更新[权威帧历史与输入缓存](MobaBattleHistory.md)，预测和输入重放留到 M4。

[M4-02 权威状态历史](../MobaNetworkTiming.md#下行姿态缓冲与播放)由同步层逐帧写入。每份快照应用成功后，帧号、时间、累计确认和十名英雄的逻辑状态保存在同一条记录中，空差异也保留一帧。表现层只读查询相邻帧。
显示可以滞后于权威进度，累计输入确认仍随成功应用推进。M4-04 只扩展上行输入，快照不回传每条输入的计划帧或执行帧。
[M4-06](../MobaNetworkTiming.md#本人校正与重放)再扩展恢复本人移动模拟所需的路径和积分状态。

## 移动状态

[BattleMovementCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementCodec.cs) 使用[开局数据](MobaBattleSerialization.md#开局数据)冻结的十席顺序。
首份全量包含所有英雄。后续差异只写本帧推进过位置或改变过路径的英雄。发出指令但未产生状态变化时仍由快照头确认。

| 顺序 | 编码 | 含义 |
| --- | --- | --- |
| 掩码 | 大端 UInt16 | 位 0～9 依次对应席位 1～10。高 6 位为零，全量固定 `03 FF`。无变化时差异载荷直接为空 |
| 姿态 | 每个置位席位 4 × 大端 Int32 | 按席位升序，依次写位置 X、Y 与非零朝向 X、Y，均按 10,000 刻度量化 |
| 路径 | 每份姿态后紧跟一个 Byte N | 0 表示停止。1～128 表示完整替换剩余路径，包含终点。仅差异可用 `FF` 保留原路径 |
| 拐点 | N × 8 字节 | 每点按顺序写大端 Int32 X、Y，每米 10,000 刻度。`FF` 后没有拐点 |

位置和拐点的每个分量必须在 [−100, 100] 米内。换路、跨过拐点和到达时更新路径。站立的十人全量为 172 字节，
最大业务载荷为 `2 + 10 × (17 + 128 × 8) = 10,412` 字节。客户端先解析整帧，确认掩码、位置、方向、数量和末尾边界，再提交全部变化。

例如第 300 帧、时间 11,000,000 微秒、确认到序号 105，只有 1 号位在 (2, −1) 停止，朝向 (1, 0)。
下面为含头的 31 字节差异帧，第一行是快照头，第二行是掩码和一条记录。

```text
AC 02 00 00 00 00 00 A7 D8 C0 69 01
00 01 00 00 4E 20 FF FF D8 F0 00 00 27 10 00 00 00 00 00
```

## 玩法接入约定

`ServerBattle.FrameStateSync.CaptureState` 接收 `BattleFrameSnapshotType`，返回 `ReadOnlyMemory<byte>`。
`ClientBattle.FrameStateSync.ApplyState` 接收 `BattleFrameSnapshot`，返回是否已完整应用。具体玩法接入时遵循以下约定。

- 全量描述当前接收范围内的全部权威字段，差异只携带变化字段的最新绝对值。例如血量从 800 变为 700 时写入 700。
  实体增加和删除也需要业务格式明确表示。字段掩码可复用[整数编码](MobaBattleSerialization.md#变化掩码)。
- 在收包方维护独立的权威状态。全量替换这份状态，差异覆盖其中的指定字段，未出现的字段保留上一权威帧的值。
  本地预测可能已修改模拟值，不能将预测结果用作增量基准。
- 采集函数不修改房间成员、游戏状态或已返回的缓冲区。同一帧可能需要两种载荷，不能在第一次采集时就清除变化记录。
  两种载荷都需保持有效至发送结束。每帧公共数据必须适合所有接收者，私有属性和视野裁剪尚未接入。
- 应用函数应先完整验证字段，再一次提交，返回 `false` 时不能留下部分写入。空差异表示本帧状态未变，仍需正常推进帧信息。

## 失败边界

服务端编码或提交失败时记录错误，停止向该会话发送依赖缺失基准的后续差异，其他成员照常发送。
客户端遇到无基准差异、断帧、非法头、待处理消息总字节数超限、无效时间或确认、应用返回失败时，清空待处理队列并置 `IsStopped`。
最近成功应用的进度保持不变，本地时钟仍继续运行。意外异常沿用驱动层的对局结束流程。

当前没有重同步请求、自动重发、周期性全量或快照接收 ACK。新对局和新会话的首次全量属于正常初始化。
