# MOBA 状态帧同步

[ServerBattleFrameStateSync](../../Server/MOBA/Moba.Server/Battle/ServerBattleFrameStateSync.cs) 和
[ClientBattleFrameStateSync](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync/ClientBattleFrameStateSync.cs)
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
| 4 | `InputArrivalMargin` | SByte，1 字节 | 确认号对应的输入到达余量，`−128` 表示没有样本 |
| 5 | `Type` | Byte，1 字节 | `Full = 0`，`Delta = 1`，其他值无效 |
| 6 | `Payload` | 全部剩余字节 | 业务定义的全量或差异数据，可以为空 |

**M4-09 修改了全量和差异的公共头，客户端和服务端必须同步更新。** 余量按有符号 8 位补码读写，`80` 表示无样本，`FF` 表示迟到 1 帧，`00` 表示刚好赶上。确认号为零时只允许 `80`。有样本时范围为 −127～4 帧，计算规则见[累计确认](MobaBattleInput.md#累计确认)。

头长 12～25 字节。含头总长最多 16,384 字节，预留最大头长后，业务数据在所有序号下都能使用的预算为 16,359 字节。
`TryEncode` 按实际头长检查总长度。`TryDecode` 拒绝截断、超长、非法 VarUInt 和无效头字段。解码后 `Payload` 引用本条 RPC 的数组。

沿用[开局示例](MobaBattleSerialization.md#开局数据)的 1,000,000 微秒起点。第 300 帧的逻辑时间锚点为 11,000,000 微秒，累计处理到指令 105。该指令迟到 1 帧，场上没有字段变化。该空差异帧占 13 字节。

```text
AC 02   00 00 00 00 00 A7 D8 C0   69   FF    01
帧 300  时间 11000000              105  −1    Delta
```

## 服务端帧末

1. `Input.ProcessInputs` 消费已到期的指令，`Battle.FixedTick` 完成当前逻辑步。
2. `FrameStateSync.AfterFixedTick` 遍历房间成员，跳过未就绪或正在退出的玩家。按接收会话决定发送全量或差异。
3. `CaptureState(type)` 只读采集当前帧公共数据。相同类型只采集一次，不同玩家的[输入确认号和到达余量](MobaBattleInput.md#累计确认)单独写入各自的头。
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
- 每次联机 `ClientBattle.Update` 开始时，`FrameStateSync.ApplyPending` 按序应用最多 64 份快照，剩余快照留到下一轮。
  例如一次收到 270 份连续小差异且未超出字节上限，前四轮各处理 64 份，第五轮处理余下的 14 份。不能丢弃中间差异或提前确认输入。
  即使本轮没有预测逻辑步也会处理快照，补多个预测步时同样只处理一批。
- 按上式检查时间锚点与本局起点、帧号严格一致，非零确认不得回退或超过本局本人成功提交的最大序号。整帧解码成功后才更新
  `LastAppliedServerFrameID`、`ServerTimeUs` 和 `LastProcessedCommandSeq`。零确认不会撤销已经发布的进度。
- 每份成功应用的快照都分别更新[权威帧历史与输入缓存](MobaBattleHistory.md)。整批提交后更新时间轴，再按目标推进[本人预测](../MobaNetworkTiming.md#本人寻路与移动预测)。
  常规应用只写代理，不改变预测帧号。预测层在整批提交后，从最新有效帧[恢复本人并重放输入](../MobaNetworkTiming.md#本人校正与重放)。同一批中间帧只更新历史、代理和确认，空差异也能成为新基准。

[M4-02 权威状态历史](../MobaNetworkTiming.md#下行姿态缓冲与播放)由同步层逐帧写入。每份快照应用成功后，帧号、时间、累计确认和十名英雄的逻辑状态保存在同一条记录中，空差异也保留一帧。表现层只读查询相邻帧。
显示可以滞后于权威进度，累计输入确认仍随成功应用推进。确认号属于接收者，不随预测实体恢复或回退。

## 移动状态

M6 在每个席位的移动数据之后追加属性和资源，要求客户端和服务端同步更新。空差异只有公共头，也携带确认号和到达余量。
[BattleFrameStateCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleFrameStateCodec.cs) 组织帧、席位和姿态。
[BattleMovementCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementCodec.cs) 负责编解码移动组件。

全量按[开局数据](MobaBattleSerialization.md#开局数据)的固定席位包含十名英雄，半径沿用对应席位的开局值。差异只包含 `ChangedFrameID` 为当前帧的英雄。
任一同步组件修改时标记所属实体，同一帧多次转向只采集最终结果。无变化时差异载荷为空，正常发布帧末时间和确认。

非空载荷以大端 UInt16 掩码开头，位 0～9 对应席位 1～10，高 6 位为零，全量固定 `03 FF`。每个置位席位按升序写下列字段。
所有定点量使用 10,000 刻度，固定宽度整数使用大端。下列状态可以独立恢复下一步模拟。

| 顺序 | 字段 | 编码与语义 |
| --- | --- | --- |
| 1 | Position、Direction | 4 × Int32，依次为位置 X、Y 和非零朝向 X、Y |
| 2 | Mode | Byte，0 静止，1 方向移动，2 路径移动 |
| 3 | Remainder | Int32，积分余数，编码整数范围 0～29，静止时必须为 0 |
| 4 | Speed | Int32，英雄当前有效移速，米/秒，非负，停步时也同步 |
| 5 | IsBlocked | Bool，1 表示禁止移动。顶墙不改变此标记 |
| 6 | 模式参数 | 静止无附加字段。方向和路径字段见下文 |
| 7 | 属性与资源 | 全量直接写入 36 字节。差异先写 Bool，值为 1 时附带同样的 36 字节 |

**方向移动**附两个有符号字节，分量范围同[方向指令](MobaBattleInput.md#移动与停止)，且不能同时为零。执行 `MoveDirection(0, 0)` 后，快照写入静止模式。朝向跟随量化后的摇杆方向，沿墙滑动时也保持该朝向。即使撞墙或指令已确认，恢复后也能按原意图继续模拟。

**路径移动**依次附以下字段。

| 字段 | 编码与语义 |
| --- | --- |
| PathID | VarUInt64，换路帧号，范围 1～当前帧 |
| NextCorner | Byte，下一拐点的零基索引，小于拐点数 |
| Traveled | Int32，当前段已走的定点距离 |
| 路径基准 | 仅全量或 `PathID == ServerFrameID` 时附带。起点 X、Y 为 2 × Int32，随后 Byte 数量 N（1～128），以及 N 个 Int32 坐标对，含终点、不含起点 |

同一路径的差异必须匹配上一权威帧的路径 ID，沿用只读拐点数组，游标和同段进度不得倒退。位置、路径起点和拐点各分量在 [−100, 100] 米内。
连续路径点不能重合，段内进度必须非负且小于段长，由此算出的位置必须与传入位置一致。到达终点或主动停止都切换为静止。切换模式时丢弃旧模式参数。
以 7 米/秒为例，首步可走 0.2333 米，余数为 0.0010。下一步先将余数加回速度再除以 30。转向和变速保留余数，停止清零。

**属性与资源**由 [BattleAttributeCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleAttributeCodec.cs) 编解码。
依次写入当前生命、当前法力、最大生命、攻击力、护甲、魔抗、攻速加成、韧性和受治疗倍率，均为 Int32，最后三项按 10,000 刻度量化。
当前资源必须在零与上限之间，最大生命为正，攻速必须能算出正间隔，韧性和受治疗倍率在 0～1 之间。
沿用开局基础间隔和当前攻速计算普攻间隔，移速直接使用 Speed。差异标记为 0 时沿用上一份权威属性和资源，Speed 必须与上次一致。
客户端静默还原已结算的结果，不接收修正来源或触发变化事件。

**字节预算**　初始静止全量为 `2 + 10 × (16 + 10 + 36) = 622` 字节。单席方向移动且属性不变的差异为 31 字节。
按最长路径 ID 和 128 个拐点计算，最大业务载荷为 `2 + 10 × (16 + 10 + 10 + 1 + 4 + 9 + 128 × 8 + 37) = 11,112` 字节，低于 16,359 字节预算。

例如第 300 帧、时间 11,000,000 微秒、确认到序号 105，只有 1 号位停止于 (2, −1)，朝向 (1, 0)，速度保持 7，未受限。输入余量沿用上例，含头 42 字节。

```text
AC 02 00 00 00 00 00 A7 D8 C0 69 FF 01  快照头
00 01                                   席位掩码
00 00 4E 20 FF FF D8 F0                 位置
00 00 27 10 00 00 00 00                 朝向
00 00 00 00 00                          Mode、Remainder
00 01 11 70 00                          Speed、IsBlocked
00                                      属性与资源保持不变
```

## 玩法接入约定

`ServerBattle.FrameStateSync.CaptureState` 接收 `BattleFrameSnapshotType`，返回 `ReadOnlyMemory<byte>`。
客户端通过 `BattleFrameStateCodec.TryDecode(snapshot, previous, destination)` 将整帧写入独立暂存区。后续玩法按以下约定扩展。

- 全量描述当前接收范围内的全部权威字段，差异只携带变化字段的最新绝对值。例如血量从 800 变为 700 时写入 700。
  实体增加和删除也需要业务格式明确表示。字段掩码可复用[整数编码](MobaBattleSerialization.md#变化掩码)。
- 在收包方维护独立的权威状态。全量替换这份状态，差异覆盖其中的指定字段，未出现的字段保留上一权威帧的值。
  本地预测可能已修改模拟值，不能将预测结果用作增量基准。
- 采集函数不修改房间成员、游戏状态或已返回的缓冲区。同一帧可能需要两种载荷，不能在第一次采集时就清除变化记录。
  两种载荷都需保持有效至发送结束。每帧公共数据必须适合所有接收者，私有属性和视野裁剪尚未接入。
- 解码函数先完整验证字段再发布。返回 `false` 时丢弃暂存结果，保留历史、代理实体和累计确认。空差异表示本帧状态未变，仍需正常推进帧信息。

## 失败边界

服务端编码或提交失败时记录错误，停止向该会话发送依赖缺失基准的后续差异，其他成员照常发送。
客户端遇到无基准差异、断帧、非法头、待处理消息总字节数超限、无效时间或确认、应用返回失败时，清空待处理队列并置 `IsStopped`。
最近成功应用的进度保持不变，本地时钟仍继续运行。意外异常沿用驱动层的对局结束流程。

当前没有重同步请求、自动重发、周期性全量或快照接收 ACK。新对局和新会话的首次全量属于正常初始化。
