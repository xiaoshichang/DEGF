# 服务端架构

[Engine](../Server/Engine) 用 C++17 实现节点和网络，通过 nethost/hostfxr 加载 .NET 运行时。
[Framework](../Server/Framework) 实现实体、鉴权和数据库等公共能力。各 Demo 通过集群配置指定业务程序集。
目录边界见[工程布局](RepositoryLayout.md)，构建和运行参数见[基建说明](Infrastructure.md)。

## 节点职责

每个集群包含一个 GM、一个 Login、若干 Game 和若干 Gate 节点，均运行同一个 `DEServer` 程序，通过配置和节点 ID 区分职责。
Login 的唯一进程名为 `Login`，配置为根节点 `login` 单例对象，不使用 `Login0` 或按 ID 索引的 Login 字典。

1. GM 控制集群启动、关闭、节点状态、统计、Stub 分配和 GM 指令分发。
2. Game 承载 C# 实体和业务逻辑。Game 之间不直连，跨 Game 通信必须经过 Gate 转发。
3. Login 提供 HTTP 账号鉴权并永久保存规范化 Account → Gate 映射。首次鉴权成功后随机选择当前可用 Gate，在发起预留前记录映射。
   失败、断线和 Avatar 销毁均不删除该映射。已分配 Gate 不可用时返回 503，不改派，也不实现重启恢复或映射释放。
4. Gate 接受 Login 的客户端预留，生成带过期时间的随机令牌，管理客户端连接、消息转发和 Avatar 动态路由，
   并负责迁移期间的客户端输入缓存和 Start / End 逆序时的客户端输出缓存。

## 集群启动顺序

各节点从集群 JSON 根字段 `architecture` 读取 [ClusterArchitecture](../Server/Framework/DE.Server/NativeBridge/State/ManagedClusterConfig.cs)。
启动策略由托管层选择，节点类型、跨 Game 路由和 Stub 就绪屏障保持一致。

| 架构 | SpaceStub 启动 | Avatar 尚无当前 Space 时登录 |
| --- | --- | --- |
| `MMO` | 读取 `SpaceData` 并按 `PersistentCount` 创建常驻地图，等待创建确认 | 先初始化本人，再请求已保存的空间或默认地图 |
| `MOBA` | 跳过读表和创建，空计划直接完成就绪 | 只初始化本人，留在大厅 |

两种架构都在会话就绪后同步 Owner 属性。没有空间时，MMO 在等待地图分配期间、MOBA 在大厅期间均可接收本人补丁。
已经处于某个 Space 的 Avatar 向新会话发送当前空间快照，保留原有成员关系。

集群启动先由 GM 向全部 Game / Gate 下发 Stub 分配表。Game 收到后连接全部 Gate，完成内网注册后上报 `GameNetworkReadyNtf`。
GM 等全部 Game 网络就绪、全部 Gate 确认分配表后，发送 `AllNodeReadyNtf` 启动 Stub 初始化，保证跨 Game 创建空间时路由已可用。
全部 Game 的 Stub 就绪并上报 `GameReadyNtf` 后，GM 发送 `OpenGateNtf`。Gate 实际开始监听客户端端口后返回 `GateClientReadyNtf`。
Login 在鉴权运行时、HTTP 监听及到全部 Gate 的内网连接就绪后上报 `LoginReadyNtf`。
GM 等全部 Gate 的实际监听确认和 Login 就绪后发送 `OpenLoginNtf`，Login 开放鉴权并返回 `LoginOpenedNtf`，集群才完成启动。

## 登录和会话预留

本地 MMO 和 MOBA 的登录端口分别为 4100 和 14100。客户端向 `/api/auth` 提交 version 1 JSON，携带本次登录的 GUID `requestID`、account 和 password。
鉴权仍仅检查账号／密码非空及启用 DB 时账号存在，不增加密码校验机制。托管异步查询结束后回到 I/O 线程。
原生完成回调重新收集当前可用 Gate，通过同步 `SelectLoginGateNative` 查询或分配固定路由，再发起预留，不使用鉴权前的可用性快照。
Login 通过 `PrepareClientLoginReq/Rsp`（SS `0x00020012/13`，version 1 JSON）向 Gate 预留会话，再返回公开端点、会话、KCP conv 和令牌。
客户端 v2 握手请求为 44 字节（包含 32 字节令牌），响应为 12 字节。v2 LoginReq 严格为 4 字节，不再携带账号，LoginRsp 保持原格式。
Gate 从预留记录取得账号。令牌只能用于对应会话的首次握手，预留过期和握手后的登录超时均清理临时接入资源，不影响 Login 的固定映射。

## 实体、组件与生命周期

- `ServerEntity`、`ClientEntity` 分别作为双端实体继承根，以 `Guid` 唯一标识，各自实现生命周期、组件管理、属性描述和序列化。
- 实体统一通过 `UnInitializeEntity()` 结束生命周期，依次执行 `PreUnInitialize()`、`UnInitialize()`、`PostUnInitialize()`。组件清理由对应的 base 阶段逐阶段逆序执行，重复或重入清理无效。
- `ServerAvatar` 支持跨 Game 迁移。`ServerStubEntity` 表示集群范围内全局唯一服务，如 OnlineStub、MatchStub、SpaceStub。
- 初始化职责，`PreInitialize` 初始化实体属性和字段，构造组件并准备组件属性和字段，随后恢复身份及属性快照。`Initialize` 处理组件依赖初始化。`PostInitialize` 处理收尾逻辑。
- 清理职责，`PreUnInitialize` 逆序撤销收尾逻辑并停止活动。`UnInitialize` 逆序解除组件依赖。`PostUnInitialize` 逆序清理属性、字段及组件挂载。实体清理入口顺序执行三个阶段，不捕获异常。任一阶段异常直接向外传播并中断后续阶段。
- `ServerEntityComponent`、`ClientEntityComponent` 不维护 `LifecycleState` 或 `IsInitialized`，生命周期入口直接调用对应阶段，不做组件状态检查。
- 所有生命周期函数需有明确职责注释。派生类调用对应 base 方法，清理需容忍部分初始化状态。
- 组件只允许在实体 `PreInitialize` 中添加，添加时立即执行组件 `PreInitialize`。组件后续五个阶段由 `ServerEntity` / `ClientEntity` 对应生命周期函数逐阶段调用。派生类调用对应的 base 方法。
- `ServerEntity`、`ClientEntity` 分别管理 `ServerEntityComponent`、`ClientEntityComponent`，组件集合分别在双方模块内实现。

## RPC 和系统命令

- 普通远端实体通过 `EntityMailBox` 固定寻址。Avatar 通过绑定 OwnerGate 的 `EntityProxy` 动态寻址。
- 实体 RPC 由 `[ServerRpc]`、`[ClientRpc]` 显式暴露，调用和分发代码由 `DE.Share.EntityRpcSG` 生成。
- `SystemCommand` 用于迁移、远程实体创建等框架操作，与实体 RPC 使用独立的消息和分发入口。

业务调用见 [RPC 设计](Protocol/RpcDesign.md)。消息编号、编解码和转发约定见 [RPC 与系统命令](Protocol/RpcAndSystemCommand.md)。

## 属性声明和生成代码

- `EntityPropertyAttribute`、`EntityComponentAttribute` 和 `EntityPropertyFlag` 统一由 `DE.Share/Entities` 定义，命名空间为 `DE.Share.Entities`。
  实体是属性树根，`Guid` 是根属性，标注 `[EntityComponent]` 的组件持有属性构成子节点。
  组件通过 `AddComponent(component)` 装配。SG 根据 `[EntityComponent]` 持有属性生成组件实例到属性名哈希的引用路由，继承类继续调用基类路由。
- 继承链中的属性平铺在当前节点，组件类名不参与协议标识，组件不保存持有属性名称。
  节点及叶属性均以属性名的 UTF-8 FNV-1a 64 位哈希定位，不分配递增 ID。不同组件允许同名属性，SG 检查同节点继承链内的哈希冲突。
- 业务通过 partial 类型内私有 `__` 字段声明属性。生命周期和回调保留在手写文件，SG 在 `.g.cs` 中生成强类型访问、编解码和脏标记代码。
  不使用运行时 metadata、反射或读写委托。手写属性及自动属性上的 `[EntityProperty]` 会产生编译错误。
  暂不支持数组、List、Dictionary 等容器 EntityProperty。不支持的字段类型在编译期报错。
- `ServerEntity.AutoSyncProperty` 默认关闭，`ServerAvatar` 和 `ServerSpace` 默认开启。
  [实体属性同步](../Server/Framework/DE.Server/Entities/ServerEntity.AutoSyncProperties.cs)管理脏属性集合、写入检查和发送目标。脏集合按需创建。
- 每个 [Game Runtime](../Server/Framework/DE.Server/NativeBridge/State/GameServerRuntimeState.AutoSyncProperties.cs) 只维护一个 100 ms 循环定时器。
  `HandleAllNodeReady` 启动定时器，`Uninitialize` 在清理实体前注销。创建或销毁空间不会改变定时器数量。
  每轮在 Game 线程从 `Entities` 中选出有脏属性的 Avatar 和 Space，再逐个同步。NPC、Stub 和局内战斗实体不参与。
- 服务端编解码哈希、读写器、上下文、协议入口及应用通知位于 `DE.Server/Entities/Serialization`，保持 `DE.Server.Entities` 命名空间。
  共享标记不绑定双端运行时。SG 根据声明类型的继承关系选择对应运行时生成代码。
- 组件通过生成代码直接通知 OwnerEntity。
  客户端不维护脏属性集合或生成 Patch，setter 仅负责赋值及业务回调。

## 快照、增量同步与存档

- 属性树协议采用 v4，Profile（Owner、Observer、Migration、Persistent）与 Mode（Snapshot、Patch）独立。
  Owner 包含 ClientServer 和 AllClients，Observer 包含 AllClients。Migration 包含服务端状态，拒绝未知或缺失的已选属性。Persistent 只用于服务端存档。
- Snapshot 使用递归 TLV。Owner / Observer 可跳过未知节点，缺失可选属性保留当前值，`Guid` 必须存在。
- Patch 由服务器生成并同步到客户端。setter 只标脏，按完整属性路径去重，发送时由 SG 读取当前字段，每个属性仅发送最终值。
  本地属性回调仍按实际赋值执行。网络不记录中间值，不保证跨属性变化顺序，序号仅用于诊断和迁移延续。
- 接收端完整验证后直接写后备字段，不触发 `OnBeforeXChange` / `OnAfterXChange`，随后通过 `OnPropertiesApplied` 通知业务。
  客户端依赖有序传输按接收顺序应用 Patch，不维护同步基线，不去重或检查序号缺口。服务器没有接收 Patch 的入口。
- 周期同步跳过已清理、退出中、Gate 代理失效或处于 Ghost 状态的 Avatar。Real 和 Teleporting 沿用同一套属性权限。
  本人会话就绪即可接收 Owner 补丁，即使 Avatar 尚未进入 Space。进入空间后，其他成员按 `GetObservers(avatar)` 接收 Observer 补丁。
- Space 没有 Owner。入场快照提供空间初值，之后空间公开属性按 Observer 同步给所有已入场成员，独立于角色之间的 AOI。
  两类 Observer 都必须仍为当前 Game 注册的同一 Avatar、仍在目标空间、已完成入场通知且会话就绪。
- 每个发送方按权限各编码一次有效补丁，同一份 Observer 数据供所有符合条件的成员使用。无接收者也清空本轮脏标记，后续入场读取当前快照。
  发送失败不重试。属性写入和编解码按单线程顺序调用。
- 普通 RPC 与属性同步不保证相互顺序，不增加通用强制刷新或跨通道排序机制。入场流程在生成入场快照前显式同步脏属性。
- 迁移快照前同步脏属性并冻结源实体属性写入，目标从快照序号继续。回滚后恢复写入。单值上限 1 MiB、包上限 4 MiB、脏属性按单个 4 MiB 包预算约束，最多 65535 个路径。
  组件类重命名不影响标识，继承逻辑由生成方法调用基类生成方法串接。

## 空间、成员和 AOI

- MMO 集群的 `SpaceStub` 按 SpaceNo 规划常驻空间，通过创建策略选择 Game 并发起远程创建。空间注册后由创建命令处理流程报告 SpaceStub。
- `SpaceEntityStubProxy` 表示 Space 在 Stub 上的代理，保存创建状态及统计。InitStub 一次发出全部创建请求，不使用待创建轮询。
- `SpaceStub.Init.cs` 处理启动和创建确认，`SpaceStub.Stat.cs` 处理负载统计。常驻地图每分钟上报 UTC 时间和当前人数，不维护版本戳。
- `ServerSpaceAvatarManageComponent` 管理所有空间的成员和进出。通用空间从 `SpaceInitializer` 获取编号和容量，容量为 0 表示不限人数。
  MMO 由 `SpaceStub` 从表中读取容量并随创建请求传递。`ServerSpaceWithMovement` 挂载 `StatisticsCmpt`，在初始化时启动人数上报，清理时注销定时器。
- Game 使用 `CreateDynamicSpace` 在本地初始化并注册动态空间，空间编号为 0，由业务分配唯一 Guid。动态房间不参与常驻地图的创建确认和统计。
  `ServerAvatarSpaceComponent.EnterSpace(mailBox)` 直接复用本地传送或跨 Game 迁移。目标 Game 校验成员、容量和业务准入条件。
- `LeaveSpace()` 解除成员关系、清除空间标识，保留本人和会话。在线本人收到 `OnLeaveSpace(spaceId)` 后只释放匹配的旧空间和观察者。
  `OnMembershipChanged` 在入场快照或离场回调完成后触发，业务可据此发布目录，或通过 `DestroyDynamicSpace` 回收本 Game 的空动态空间。
- 空间实体在服务端命名为 `ServerSpace`，客户端对应 `ClientSpace`。`ClientEntityFactory` 映射双端类型名。
- [ServerAvatar](../Server/Framework/DE.Server/Entities/Avatar/ServerAvatar.cs) 持有会话、迁移和空间关系。
  [ServerSpace](../Server/Framework/DE.Server/Entities/Space/ServerSpace.cs) 负责成员、容量和空间可见性。框架按是否支持移动提供两层类型。
- [ServerMOBASpace](../Server/MOBA/Moba.Server/ServerMOBASpace.cs) 直接继承 `ServerSpace`，接收从 `ServerAvatar` 派生的
  [ServerMOBAAvatar](../Server/MOBA/Moba.Server/ServerMOBAAvatar.cs)，沿用通用空间的可见性规则。
- [空间可见性](../Server/Framework/DE.Server/Entities/Space/ServerSpace.Visibility.cs) 区分两个方向。
  入场和会话重建通过 `GetVisibleEntities` 查询本人能看到的实体，Avatar 属性同步通过 `GetObservers` 查询能看到目标的成员。
  默认返回除本人外的同空间成员。成员进入和离开时向已完成入场的其他会话发送出现和消失通知，保持 Owner 与 Observer 的属性权限。
- [ServerAvatarWithMovement](../Server/Framework/DE.Server/Entities/Avatar/ServerAvatarWithMovement.cs) 追加 `TransformCmpt` 和 `AOIAgentCmpt`。
  [ServerSpaceWithMovement](../Server/Framework/DE.Server/Entities/Space/ServerSpaceWithMovement.cs) 只接收 `ServerAvatarWithMovement` 及其派生类型，由 AOI 计算可见性。
  业务层的 `ServerMMOAvatar` 和 `ServerMMOSpace` 分别继承这两个移动基类。空间可重写 `CreateAOIComponent` 定制 AOI。
  移动广播在空间 `PostInitialize` 启动，在 `PreUnInitialize` 停止。属性同步跟随 Game 生命周期。
- MMO 的 AOI 模型位于 `DE.Server/AOI`。
  MMO Avatar 使用 `Entities/Avatar/ServerAvatarAOIAgentComponent`，Npc 暂不装配 AOI 组件。空间组件位于 `Entities/Space`。
  公共状态、移动和离场逻辑封装在 `AOIAgent` 中。模型通过 `AgentEventEnter`、`AgentEventLeave` 报告可见性变化。

## 入场和同账号接管

- 服务器入场成功后按会话状态发送 `InitializeClientWorld` 或 `OnEnterSpace` RPC，传递空间、Owner 和可见实体的 `EntitySerializer` 数据，不定义专用编解码器。
- Game 发出创建响应后执行会话绑定回调，再按当前空间初始化会话。Gate 按连接顺序发送 LoginRsp 和后续 Avatar RPC，确保客户端先创建 Avatar。
- 同账号新会话接管保留服务端 Avatar、空间及已有可见性关系，不执行 Leave / Enter。已有空间通过 `InitializeClientWorld` 重建新客户端世界。
  ServerAvatarSessionComponent 维护 Detached / Initializing / Ready、当前会话及最近接受的会话。快照构建与真实入场回调分离，客户端校验会话并防重复初始化。
  Game 先发创建响应，Gate 先发 LoginRsp 再发世界初始化，初始化发出后开放普通输入输出。不增加登录缓存或客户端就绪 ACK。
- 无当前空间时，两种架构都通过 `InitializeClientWorld` 发送本人快照，空间类型、空间数据及观察者数组为空。客户端应用后即可接收本人补丁。
  MMO 保留存档中的空间标识，随后调用 `EnterLoginSpace`。即使分配尚未完成或入场失败，已就绪的 Owner 属性同步仍继续。
  MOBA 对无空间的 Avatar 清除旧房间标识，等待玩家主动进房。已就绪会话首次入场和后续切换都使用 `OnEnterSpace`。
- ServerRpcPayload v4 携带 ClientSessionId / DeliveryKind，普通客户端输入输出、Ghost 转发和迁移队列均隔离旧会话。普通 Server→Avatar RPC 保持原行为。
- Gate 普通断线保留当前 Game 路由，真实 Avatar 销毁才清除，迁移源 Ghost 删除不清路由。当前不实现自动重连、离线过期或 Gate 重启恢复。
- 不等待客户端就绪 RPC。客户端仅在加载器设置前保留待加载场景和 AOI 变化，不缓存 Avatar 创建前的 RPC。

- 服务器 Avatar 使用 `OnBeforeEnterSpace` / `OnAfterEnterSpace`、`OnBeforeLeaveSpace` / `OnAfterLeaveSpace` 回调。
  普通及迁移入场均在设置空间属性、加入成员表并建立可见性后，调用 `OnAfterEnterSpace` 前强制同步脏属性到 Owner 和当前观察者。
  `OnAfterEnterSpace` 检查没有待同步的脏属性，非空时抛出异常。检查通过后生成快照并发送一次入场通知，不额外同步或清空脏属性。
  暂不处理入场通知发送失败，不维护待通知队列或重试。

## 移动同步

移动协议只适用于支持移动的 Avatar 和 Space。Game 在校验会话和空间时限定 `ServerAvatarWithMovement` 与 `ServerSpaceWithMovement`。
客户端仅在 `ClientPlayerAvatarWithMovement` 和 `ClientSpaceWithMovement` 就绪后收发姿态消息。通用房间不创建移动定时器，收到旧移动报告时直接丢弃。

- `ServerAvatarTransformComponent`、`ClientAvatarTransformComponent` 直接操作 `Position` 和 `Rotation` 属性，使用共享数学类型。
  两个属性标记 SnapshotOnly，保留 Owner / Observer / Migration 快照和持久化，不记录脏标记或生成、接收常规 Patch。
  连续移动使用独立 AvatarMovement 协议，不经过实体 RPC，上报为 Space Guid、XYZ、三轴弧度（40 字节），广播增加实体 Guid（56 字节）。
- 本人按 100 ms 最小间隔上报变化。起步、起转均遵守相同计时和姿态阈值，不额外立即上报。
  服务端校验 Gate / 会话 / Space、有限数值及服务器时钟距离预算，空间用独立 100 ms 定时器广播到 AOI 观察者，与 Game 的属性同步定时器独立。
- TransformCmpt 的 MoveSpeed / TurnSpeed 为常规 AllClients 属性，默认 5 空间单位/秒和 720 度/秒，随属性广播及迁移快照同步。
- 本人按 MoveSpeed / TurnSpeed 逐帧移动、转向。观察者位置按 MoveSpeed 追赶，旋转参考 KBE 使用 Slerp(current, target, 8f * deltaTime) 阻尼。
  旋转阻尼系数为客户端常量，不使用 TurnSpeed。新目标不重置插值计时，本人只接受专用纠正。
  普通属性 Patch 不刷新 Root 姿态，模型组件不负责坐标。服务端位移校验直接使用 MoveSpeed，不维护独立速度配置。
- 本人距上次成功上报满 100 ms 后比较表现与 TransformCmpt 数据姿态，默认位置误差超过 0.5 空间单位或旋转误差超过 5 度才上报。
  上报发送后直接推进本人数据姿态作为比较基准，不额外保存上次上报姿态。入场快照和服务端纠正覆盖该基准。
- 观察者表现偏离数据位置超过 5 空间单位时直接对齐完整姿态，否则按上述位置追赶和旋转阻尼处理。位置阈值为客户端参数，旋转误差不触发直接对齐。
- 迁移期间 Gate 丢弃移动输入输出、Game 丢弃非 Real 上报，不缓存或经 Ghost 转发。入场快照建立初始姿态，MigrationOver 不补发移动。
  移动消息不带时间戳、序号、速度或未实现的落地标志。协议与限制见 [RPC 与系统命令](Protocol/RpcAndSystemCommand.md)。

## 传送和跨 Game 迁移

- 空间以 bool CanEnter 预校验普通失败，void Enter 正式入场。业务回调及不变量异常外抛，不转成普通失败或假成功。
  本地传送离场后目标 CanEnter 拒绝时，尝试原 Space 的 CanEnter 和 Enter 恢复。相关入场失败错误码表示预校验拒绝。
- 迁移目标在同一 TeleportToGame 处理函数内完成恢复、预校验、注册，依次发送 MigrationEnd、执行 void Enter、发送成功 TeleportResult。
  End 发布后的 Enter 异常外抛，不转换成失败回滚。End 本地发送返回 false 时仍执行 Enter，但不发成功结果，保留目标 Teleporting 和源 Ghost。
  目标收到 MigrationOver 前为 Teleporting，可执行业务及属性同步但不能再次传送。AOI 不维护迁移完成状态。
- `Teleport` 返回 `TeleportErrorCode`，由调用方记录错误或提示玩家。跨 Game 的 Success 仅表示迁移发起成功，后续结果由异步协议处理。

- `ServerAvatarImmigateComponent` 封装 Avatar 的 `Real` / `Ghost` / `Teleporting` 迁移角色，依据 KBEngine 2.5.12。
  `ServerAvatarSpaceComponent` 封装空间出入、请求及 `SpaceId` / `SpaceNo`。MMO 的 Transform 组件封装位置和旋转。
  源迁移时转成 Ghost，把收到的 RPC 按指定目标 Game 的 MailBox 经 Gate 转发。目标恢复并预校验后按 MigrationEnd、void Enter、TeleportResult 顺序交接。
- OwnerGate 会合 MigrationStart / MigrationEnd。成功路径另等源 SourceInputDrained，再发送 MigrationOver、按 FIFO 释放客户端输入并切换关联。
  目标从 Teleporting 变为 Real。源收到成功 TeleportResult 后删除 Ghost，并经同一 OwnerGate 会话发送排空确认。
- 失败源恢复快照及 Real，向 Gate 发送失败 MigrationEnd 后重新入原 Space。源上下文保留到恢复回调结束，阻止同步重入。
  成功或失败恢复为 Real 且本次处理结束后均可再次传送。
  Gate 从 Start 起缓存新客户端输入，旧输入继续经 Ghost 转发。复用 TeleportResult 排空源输入，成功迁移时保证同一客户端 RPC 调用保序。
- 该保证依赖会话连续有效、顺序发送和串行分发，是 DEGF 扩展。不修改 KBE Avatar 角色，不覆盖异步任务完成顺序。
- Server → Avatar 输入不冻结，输入与输出分队列。失败路径只会合 Start / End 并向源释放新输入，已转发的旧 RPC 仍可能丢失或乱序。
- 源对象删除后保留 5 秒转发路由处理旧 MailBox。不增加迁移重试定时器、自动重发、应用级 RPC ACK 或容灾协议。
- 迁移内部协议 v4 携带当前／最近客户端会话及初始化状态，使用 MigrationStart、TeleportToGame、TeleportResult、MigrationEnd、MigrationOver、SourceInputDrained。
  集群节点需同版。外层消息不变。
  各状态及 Gate 会合标志见 [Avatar 迁移设计](Avatar/AvatarEntityImmigrationDesign.md) 的 KBEngine 固定版本源码表。

## 主动退出与断线

- 客户端主动 logout 由 AuthModule 发起、Gate 持有同账号登录屏障、最终 Game 执行。普通断线仍保留 Avatar。
  等待现有迁移完成后，角色停止活动并生成 Persistent 快照。启用 DB 时收到 MongoDB 写确认后才离场、销毁并回复成功。
  保存失败保留冻结角色和快照，按同一 LogoutId 串行重试。客户端断线不取消已受理的退出，Login 固定路由不释放。
- Persistent 为服务端专用存档 Profile，严格选择 Persistent 标记，包含 SnapshotOnly 姿态，不包含会话和迁移运行时状态。
  存档以内部 PersistenceToken / lastLogoutId 条件更新隔离延迟旧写入。登录异步读取并在 Initialize 前恢复快照。
- 客户端在网络回调退栈后完整清理并重建 GameInstance 返回登录界面。超时或断线只表示本地退出，服务端结果未确认。
  协议、迁移、落库和失败语义见 [主动退出设计](Avatar/ActiveLogoutDesign.md)。
