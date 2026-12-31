# MOBA 状态帧同步

[ServerBattleFrameStateSync](../../Server/MOBA/Moba.Server/Battle/ServerBattleFrameStateSync.cs) 和
[ClientBattleFrameStateSync](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync/ClientBattleFrameStateSync.cs)
分别由 `ServerBattle.FrameStateSync` 和 `ClientBattle.FrameStateSync` 持有。两端启动相同 `BattleId` 的战斗后，通过
[Avatar RPC](RpcAndSystemCommand.md#moba-battle-messages) 单向下发状态。收到状态不会启动战斗。

## 同步节奏与基准

服务器每完成一个 30 Hz 逻辑步，向每名就绪的房间成员发送一份快照。每次补帧也逐帧发送，状态无变化且没有事件时仍发送快照头。
每位接收者的第一个快照为 `Full`，以后第 N 帧的 `Delta` 以上一个权威帧 N−1 为基准。
帧号同时确定顺序和差异基准，不另传快照序号或基准帧号。

| 服务端帧 | 已在房间的 A | 第 102 帧加入的 B | 该帧编码的公共载荷 |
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

头长 12～25 字节。含头总长最多 61,440 字节（60 KiB），预留最大头长后，业务数据在所有序号下都能使用的预算为 61,415 字节。
`TryEncode` 按实际头长检查总长度。`TryDecode` 拒绝截断、超长、非法 VarUInt 和无效头字段。解码后 `Payload` 引用本条 RPC 的数组。

沿用[开局示例](MobaBattleSerialization.md#开局数据)的 1,000,000 微秒起点。第 300 帧的逻辑时间锚点为 11,000,000 微秒，累计处理到指令 105。该指令迟到 1 帧，场上没有字段变化。该空差异帧占 13 字节。

```text
AC 02   00 00 00 00 00 A7 D8 C0   69   FF    01
帧 300  时间 11000000              105  −1    Delta
```

## 服务端帧末

1. `Battle.FixedTick` 先恢复到期法力，再由 `BattleControllerSystem` 调度玩家输入和 AI 决策，依次推进普攻与技能、移动、弹道、结算和动画后提交帧号。
2. `FrameStateSync.AfterFixedTick` 先执行 `BattleFrameEncoder.PrepareFrame`，每个逻辑步只采集一次。即使没有接收者也推进前后两份权威快照。
3. 遍历已就绪的会话，按需调用 `Encode(type)`。Full 和 Delta 共用同一份当前状态，各自至多编码一次。
   各成员的[输入确认号和到达余量](MobaBattleInput.md#累计确认)单独写入各自的头。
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

[M4-02 权威状态历史](../MobaNetworkTiming.md#下行姿态缓冲与播放)由同步层逐帧写入。每份快照应用成功后，帧号、时间、累计确认、十名英雄的逻辑状态、世界快照和当步事件保存在同一条记录中，空差异也保留一帧。表现层只读查询相邻帧。
显示可以滞后于权威进度，累计输入确认仍随成功应用推进。确认号属于接收者，不随预测实体恢复或回退。

## 移动状态

[BattleFrameEncoder 与 BattleFrameStateCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleFrameStateCodec.cs)
负责双缓冲采集、席位掩码和独立暂存解码。状态字段由 [Moba.BattlePropertySG](../../Server/MOBA/Moba.BattlePropertySG) 生成。
[BattleMovementCodec](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementCodec.cs) 校验量化输入和方向移动的积分余数。

非空帧先写大端 UInt16 掩码，位 0～9 对应席位 1～10，位 10 对应世界快照。全量固定 `07 FF`，席位按升序写，之后写世界快照。空差异只有公共头。
全量逐席写 Abilities、Action、Animation、Attributes、Buffs、Intent、Life、Movement、Shield、Transform 的全部动态字段，省略组件与属性掩码。
差异逐席先写组件掩码 UInt16，按低位到高位写变化组件的掩码和绝对值。未选中项继承同一局上一权威帧。
位号按组件入口名、组件内完整相对路径的 Ordinal 顺序自动分配。下表及字节示例采用不含调试字段的发行布局。

| 组件位 | 内容 | Delta 属性掩码 |
| --- | --- | --- |
| 0 Abilities | 基础技能冷却、闪现、下次普攻时间、槽位覆盖和充能 | UInt16，位 0～8 依次为 Cooldown1、Cooldown2、Cooldown3、LastBlink、NextAttackTime、Overrides、Recharge1、Recharge2、Recharge3 |
| 1 Action | 当前动作的技能 ID、序号、来源、阶段、时间、坐标、能力槽和目标，Point 为 8 字节，其余每项 4 字节 | UInt16，位 0～8 依次为 AbilityId、ActionSequence、CommandSeq、Phase、PhaseDuration、PhaseStartTime、Point、Slot、TargetId |
| 2 Animation | 当前和上一段动画，各含两个 UInt32 序号、定点 Int32 进入秒数及 Byte 类型 | Byte，位 0～3 为 Current 的 ActionSequence、Sequence、StartTime、Type，位 4～7 为 Previous 的相同字段 |
| 3 Attributes | 12 个 Int32，定点属性使用 10,000 刻度 | UInt16，位 0～11 对应下文顺序 |
| 4 Buffs | 持续效果列表 States | 只有一个属性，省略属性掩码 |
| 5 Intent | 普攻请求、手动方向、按住操作和单位锁定 | Byte，位 0～7 依次为 AttackCommandSeq、ConsumeOnRelease、DirectionX、DirectionY、HeldCommandSeq、LockedSlot、SecondTargetId、TargetId |
| 6 Life | 复活时刻为定点 Int32 秒，生命阶段为 Byte | Byte，位 0 RespawnTime，位 1 State |
| 7 Movement | 控制来源、移动限制、余数与移速 | Byte，位 0～3 对应下文顺序 |
| 8 Shield | 三类护盾各自的非负剩余量，均为 Int32 | Byte，位 0～2 依次为 Magical、Physical、Universal |
| 9 Transform | 方向、位置各为 X、Y 两个定点 Int32 | Byte，位 0 Direction，位 1 Position |

单属性组件省略属性掩码。其他掩码宽度按位数选 1、2、4、8 字节。超过 64 位从低段开始分段，最后一段按需选宽。拒绝未知位和空的组件或属性掩码。仅事件的 Delta 允许席位掩码为零。
所有定点字段使用 10,000 刻度，固定宽度整数使用大端。位置须在地图范围内，朝向非零。Movement 和其他组件使用相同的属性掩码。

| 位 | 字段 | 编码与语义 |
| --- | --- | --- |
| 0 | Control | Byte，0 为 None，1 为 Manual，2 为 Chase。仅 Manual 对应非零手动方向 |
| 1 | IsBlocked | Bool，禁止主动移动时为真。顶墙不改变此标记 |
| 2 | Remainder | Int32，方向移动积分余数，编码整数范围 0～29，零方向时必须为 0 |
| 3 | Speed | Int32，当前移速，米/秒，非负，停步时也同步 |

**意图**　方向分量为 SByte，范围 −127～127。HeldCommandSeq 为仍在按住的 Begin 序号（UInt32），结束时清零。LockedSlot 为 AbilitySlot（Int32），两个局内实体 ID 为 UInt32。TargetId 为零时无锁定，槽位和第二目标均为零。双目标保留先后顺序，两个 ID 必须不同。单体或双目标由 ID 判断，普攻槽位本身为零。AttackCommandSeq 为当前普攻请求序号，零表示没有普攻请求。ConsumeOnRelease 为单次标记，按受理时的摇杆状态保存。快照头不增加字段。

**方向与路径**　仅 Manual 用 Intent 的量化方向重建单位向量，保留 Movement 的积分余数供预测续算。主动技能的完整意图、寻路、路径 ID、起终点、拐点、游标、段进度和路径积分余数仅由服务端持有。
追击和魅惑寻路时方向输入和同步余数为零，本人和代理按权威位置和朝向插值。仅路径进度变化不会置位 Movement。摇杆接管时从零余数起步。

**生命阶段**　Alive（0）要求生命大于零、复活时刻为零。PendingDeath（1）只存在于权威结算期间。Dead（2）和 Reviving（3）都要求生命和护盾为零、复活时刻晚于当前时刻，动作、移动、按住和目标均已清空。Reviving 表示灵幡拦截了致死伤害，复用 Death 动画与 RespawnTime，到时原地复起。拦截时不发送 Death 事件，复起完成时发送 Respawn。碰撞启用状态从生命阶段恢复。护盾实例、来源、到期顺序和格挡条件只在权威端维护。

**动画选择**　移动更新后，方向或路径仍有效、允许主动移动且移速大于零时播放 Run。顶墙保持 Run，停止、移速为零、禁止移动或追击结束时播放 Idle。
联机和回放都读取动画组件。预测追击不在本地推进路径，也不覆盖权威动画。

**动画**　开局 Current 为 Idle（0），序号 1，进入时间为 0。Previous 全零表示尚无上一段。Idle 与 Run（1）切换时，原 Current 移入 Previous，新序号递增，进入时间取本步起点的逻辑秒数。
Attack（3）的 ActionSequence 对应当前普攻或技能动作，其他动画为零。同一击切换阶段保留进入时间和动画序号。新一击直接衔接时两段类型可以同为 Attack。进出普攻取实际逻辑步末时刻。
死亡使用 Death（2）。进入和退出死亡动画时取本步末的逻辑秒数，按播放端点离散切换。持续播放时不更新动画字段，联机和回放按两段的进入时间[采样和混合](../MobaPresentation.md#联机与回放动画)。

以 7 米/秒为例，首步可走 0.2333 米，余数为 0.0010。下一步先将余数加回速度再除以 30。转向和变速保留余数，停止清零。

**属性与资源** 按 AbilityPower、Armor、AttackDamage、AttackRange、AttackSpeedBonus、CollisionRadius、HealingReceivedMultiplier、Health、MagicResist、Mana、MaxHealth、Tenacity 顺序编码。法强由开局固定值改为同步字段后，属性掩码的位序改变，客户端与服务端需同时更新。
生命和法力在零与上限之间，最大生命、战斗碰撞半径和普攻射程为正，攻击力、法强、护甲和魔抗非负，韧性和受治疗倍率在 0～1 之间。
解码完所有组件后检查方向输入、积分余数与位置。无论属性组件是否变化，均从 Movement.Speed 取得移速，并由开局基础间隔及攻速重建正的普攻间隔。
`PathingRadius` 取自本地英雄定义，不占同步位。恢复快照时按 `CollisionRadius` 更新战斗碰撞体。客户端静默还原已结算值，保留监听者，生命和法力同时恢复基础值。修正来源集合和组件内的 C# 通知保留在本地，当步业务反馈单独编码。

**主动作**　每名英雄独立分配 UInt32 序号。同一动作的阶段变化保留序号，重新开始时递增。序号为零表示空闲，其余字段必须为零。阶段和槽位沿用 Int32 枚举，两个时间均为非负定点秒。权威端在普攻或技能实际起手时创建动作。技能也保留来源 CommandSeq，方向技能的 TargetId 为零。Point 是二维定点坐标，地面技能前摇时为预警中心，地面圆形范围技能在后摇期间保留落点。自身范围取施法者位置。Charging 记录实际起蓄时刻和最大蓄力时长，松手前 Point 为零。Holding 的 PhaseDuration 是最长维持时间。Channeling 的 PhaseDuration 是周期间隔乘以次数，地面引导保留 Point，周期计数只记入权威模拟摘要。Executing 表示技能图正在等待，PhaseDuration 为零，地面技能保留 Point。入口和子节点进度、等待截止时间和并行分支完成情况只进入权威模拟摘要。Dashing 时 Point 为经地形裁剪的终点，命中后可调整阶段时长或提前落地，落地当帧继续技能图。其余情况 Point 为零。位移中 IsBlocked 为真，本人从权威位置和剩余阶段时间继续移动，只有权威模拟执行落地回调。等待间隔和追击本身不会创建动作。普攻的 CommandSeq 和 TargetId 记录本击来源与目标。单次请求出手后可以先于动作结束而清空。出手后当步取消后摇时可能直接看到空闲，出手信号仍由事件区交付。

**闪现与槽位覆盖**　LastBlink 为最近一次闪现的动作序号，变化时直接切换位置。Overrides 按槽位升序保存当前生效的覆盖，最多 4 项。每项依次写入 AbilityId、BuffInstanceId、CooldownEnd 和 Slot，各 4 字节。BuffInstanceId 必须对应持有者的一份有效 Buff，且其配置允许授予该槽位上的技能。客户端从这份 Buff 的 End 读取剩余时间。权威端保存完整授予顺序，顶层覆盖移除后同步重新生效的技能。旧布局录像需重新生成。

**冷却**　Cooldown1～3 和 NextAttackTime 为开局后的定点秒数。Recharge1～3 是各基础技能槽恢复到满层的时间，未消耗时为零。若当前时间已到该时刻，则层数已满。否则缺少的层数为剩余秒数除以每层恢复秒数向上取整。每消耗一层就在当前时间与原回满时刻的较大值上追加一个恢复周期。

## 世界快照

[BattleWorldState](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleWorldState.cs) 与席位共用同一帧号和基准。[BattleWorldSnapshotSystem](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/BattleWorldSnapshotSystem.cs) 在事件冻结后采集各系统的状态。全量依次写下表五个按 UInt32 键排序的字典。差异先写 Byte 字段掩码，再写选中字典的新增、更新、删除操作。所有变化合并后统一校验跨实体引用，整帧成功才发布。

| 位 | 字典 | 键与内容 | 数量上限 |
| --- | --- | --- | ---: |
| 0 | Areas | 区域 ID → 区域状态，单个来源最多 8 个 | 48 |
| 1 | Departed | 离场实体 ID → DefinitionId、OwnerId。动作、区域、弹道、Buff 或当步事件仍引用时保留 | 60 |
| 2 | Links | 链接第一端 Buff ID → First、Second，两名不同的同阵营单位 ID，均为 UInt32。任意一端移除时删除整条链接 | 48 |
| 3 | Projectiles | 弹道 ID → 飞行状态，单个来源最多 64 枚 | 640 |
| 4 | Summons | 实体 ID → 模板与主人、出生与到期时间、位置与朝向、战斗半径、生命与护盾、当前动作与动画、状态标记 | 10 |

召唤物阵营取主人，模型和技能按模板读取。代理按 ID 创建与移除，离场来源只用于引用解析。行为、施法变量与完整 Buff 实例保留在权威模拟中。英雄与召唤物创建的持续区域共用同一字典。

**弹道**　每项先写 ID，再按 AbilityId、ActionSequence、Damage、LaunchTime、Position、ProjectileDefId、SlotIndex、SourceId、Step、TargetId 编码，含键共 49 字节。SlotIndex 用 Byte，SourceId 为实际发射单位的局内 ID。AbilityId 和 ProjectileDefId 均为 Int32，分别指向实际出手技能与该技能引用的独立弹道配置。客户端可从任意飞行帧恢复表现。
追踪弹的 TargetId 为当前敌人，Step 为零。普攻的 Damage 保留出手时攻击力的整数部分，技能追踪弹的 Damage 为零。弹射沿用原 ID，每跳更新 TargetId。命中时由技能图按定点输入计算伤害，包括强化箭的 1.5 倍系数。直线弹使用技能槽，Step 为下一步的表现位移，Damage 与 TargetId 为零。
发射者死亡时回旋飞刃销毁，其余在途箭矢保留。客户端只插值显示。技能图局部变量、每枚弹道的输入快照和局部变量、原施法共享变量、命中去重表、剩余射程和积分余数由权威端维护并纳入模拟摘要。Buff 的实例 ID、来源和持有者、Buff 配置 ID、生命周期绑定、区域 ID、生效与到期时间、周期次数、层数、输入、局部变量和原施法上下文也计入模拟摘要。

**持续区域**　每项先写区域 ID，再按 AbilityId、AreaDefId、Center、Direction、End、SlotIndex、SourceId、Start 编码，含键共 41 字节。SlotIndex 用 Byte，SourceId 为实际施法单位的局内 ID。Center 锁定创建位置。自身区域的 Direction 保存施法朝向，落点区域保存从施法位置到中心的完整向量（可为零），客户端用 Center − Direction 还原发射位置，半径和持续时间取 AreaDefId 指向的区域配置。接收端校验来源、技能槽、该技能对区域的引用、位置、朝向与起止时间。创建者离场后，区域按原定时刻结束，仍有效的 Buff 可继续引用原来源。区域成员、被免控拒绝的待重试效果及原施法上下文仅保留在权威模拟中。旧版联机快照不可混用。JSON 输入录像通过当前模拟重算世界状态，无需转换区域字段。

**持续效果**　持有者的 `Buffs.States` 列表按局内 ID 递增，最多 32 项。每项按 AbilityId、BuffId、End、Id、SlotIndex、SourceId、Stacks、Start 编码，槽位用 Byte，每项共 29 字节。
AbilityId 定位施加技能，BuffId 指向独立 Buff 配置，Id 标识局内实例。校验时检查该技能能否直接或经由其他 Buff 施加此效果。原先使用创建节点 ID 的快照与新结构不兼容，旧录像需要重新生成。技能被动的 End 固定为 0，来源必须是持有者自己的基础技能槽位。英雄死亡或等待复起时只允许保留这类 Buff，复活后沿用原 Id、Start 和层数。其他 Buff 的 Start、End 为生效和到期的逻辑秒数，区间左闭右开。嘲讽、恐惧、眩晕、睡眠与魅惑的 End 已按生效时的韧性缩短。刷新更新 End，保留 Id 和 Start。代理按列表还原表现，直接使用 Movement.Speed 中的有效移速。属性修正句柄和回调上下文只在权威模拟中维护。

## 当步事件

每个非空载荷在英雄与世界状态之后写一个 Byte 的事件数，范围 0～128。每条 [BattleEvent](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleEvent.cs) 有 13 字节的公共部分。普攻出手共 17 字节，技能提交共 26 字节，近战或范围命中共 30 字节，弹道命中共 35 字节。

| 字段 | 编码 | 约束 |
| --- | --- | --- |
| Type | Byte | 1 扣血、2 治疗、3 消耗法力、4 主动恢复法力、5 护盾吸收、6 免疫、7 格挡、8 死亡、9 复活、10 普攻出手、11 技能提交、12 技能命中 |
| Source | UInt32 | 原始施加者 ID。直接修改资源或普通复活时为零 |
| Target | UInt32 | 本局英雄或召唤物实体 ID |
| Amount 或 ActionSequence | 4 字节 | 类型 1～5 为正的实际变化量，类型 6～9 必须为零。类型 10～12 发送非零 UInt32 动作序号。技能提交时来源和目标都是施法者，普攻出手和技能命中时两者不同 |
| AbilityId | Int32 | 仅类型 10～12，实际出手、提交或命中的技能 ID |
| Slot | Byte | 类型 11 为主动技能槽，类型 12 也允许 BasicAttack |
| Point | 2 × Int32 | 仅类型 11、12。采用移动坐标精度。提交使用目标点或施法者位置，自定义圆心的范围命中使用查询中心，近战、普通范围、冲锋和追踪弹命中使用目标位置，直线弹命中使用扫掠接触点 |
| ProjectileDefId | Int32 | 仅类型 12。直接命中为零，弹道命中为技能所引用的弹道配置 ID |
| ProjectileId | UInt32 | 仅弹道命中。非零局内实例 ID，穿透、弹射时保持不变 |
| ProjectileDestroyed | Bool | 仅弹道命中。此次接触导致弹道销毁时为真，销毁表现使用接触位置 |

外层对局 ID、帧号和从零开始的列表下标唯一确定一次反馈。Full 和 Delta 读取同一份按产生顺序冻结的结果。事件不参与差异继承。英雄和世界状态均无变化且没有事件时仅允许空 Delta。数量越界、未知类型、非法实体、数值与类型不符、截断和冗余字节均拒绝整帧。

例如实体 1 同一步扣血 200 后回满。席位掩码为零，仍然交付两条反馈。

```text
00 00 02
01 00 00 00 00 00 00 00 01 00 00 00 C8
02 00 00 00 00 00 00 00 01 00 00 00 C8
```

**字节预算**　发行布局 10 名英雄、所有集合为空且无事件时的全量为 `2 + 10 × (34 + 40 + 26 + 48 + 23 + 5 + 10 + 12 + 16) + 5 + 1 = 2,148` 字节。每个 Buff 增加 29 字节，每个槽位覆盖增加 16 字节。全量字典每条区域、离场来源、链接、弹道和召唤物含键分别为 41、12、12、49 和 117 字节，数量另用 VarUInt32。
事件区上限为 4,481 字节。五个字典完全替换时需要 `1 + 48 × 47`、`1 + 60 × 18`、`1 + 48 × 18`、`2 + 640 × 55`、`1 + 10 × 123` 字节。生成器按最大差异校验 `2 + 10 × (212 + 994 + 74 + 14) + 1 + 2,257 + 1,081 + 865 + 35,202 + 1,231 + 4,481 = 58,060` 字节。加上最长快照头共 58,085 字节。

例如第 300 帧，时间 11,000,000 微秒，确认到序号 105，仅 2 号英雄生命变为 800，法力变为 450，无附加反馈，含头共 28 字节。

```text
AC 02 00 00 00 00 00 A7 D8 C0 69 FF 01  快照头
00 02                                   席位 2
00 08                                   Attributes
01 40                                   Health、Mana
00 00 03 20 00 00 01 C2                 800、450
00                                      事件数
```

## 玩法接入约定

编辑器、Development Build 和 Debug 服务端额外编入 [调试属性](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/Components/BattleEntityAttributeComponent.Probe.cs)。
属性组件共 71 个动态位，前 64 位占 8 字节，后 7 位占 1 字节。含持续效果、弹道、动作、动画和事件的最大业务载荷为 61,010 字节，距业务载荷上限还剩 405 字节。
使用 [battle.debug.properties](../MobaDemo.md#战斗-gm-指令) 检查整数边界、枚举、定点数、向量、泛型值、嵌套结构、未标记成员及集合变化。
检查依次执行非空全量、更新与扩容、缩容与删除、同帧撤销、清空、插入零值、恢复默认值。其他玩家仍按通常的差异链收包。

- 组件根成员用 `[BattleProperty(BattlePropertyFlag.Sync)]`，固定嵌套对象和结构体内部用无参 `[BattleProperty]` 继承策略。
  未标记成员不采集。已有对象只写同步字段，struct 逐层写回；私有 setter 需要对应类型为 partial。成员读取须对程序集可见。
- Initial 纳入布局摘要，不占用差异位。英雄基础属性与固定技能槽按 ID 从本地配置恢复。增加静态战斗参数时同步更新配置摘要，增加开局传输字段时调整 [BattleInitDataCodec](MobaBattleSerialization.md#开局数据)。
- List 或 Dictionary 声明需指定 `MaxCount`，例如 `[BattleProperty(BattlePropertyFlag.Sync, MaxCount = 8)]`。容器占一个位。
  支持基础值与含标记成员的 struct，不支持嵌套动态容器。开局或基础字段编码规则变化时应同步更新 SG 的版本标识。
- Full 的 List 写数量及全部元素。Delta 写最终长度、变化数、递增索引与内容。新增索引必须全部给出，清空写两个零。
  字典 Key 限定 int、uint、long、ulong，按数值升序。Full 写数量与全部键值，Delta 写操作数，随后逐项写 Byte 操作码、Key 和内容。
  0 新增写完整元素，1 更新写元素差异，2 删除无内容。集合计数、索引用 VarUInt32，复杂元素内按字段掩码编码。
- 运行时集合不与快照共享。历史中的集合发布后不再改写，未变化时可沿用，解码差异时复制后更新。禁止重复索引或 Key。
  容器及最大报文上限在生成时检查，所有席位同时改变同步字段、字典旧键全删和新键全增也计入预算。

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
