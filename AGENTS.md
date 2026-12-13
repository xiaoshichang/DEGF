# DEGF 项目

本项目是基于分布式实体（Distributed Entity）设计的游戏开发框架。
客户端采用 Unity 和 C#；服务器通过 nethost/hostfxr 托管 .NET，C++ 实现底层引擎，C# 实现实体框架和游戏业务。
当前 Unity 版本为 `2022.3.62f3c1`，以 `Client/Demo/ProjectSettings/ProjectVersion.txt` 为准。
服务端运行时工程使用 .NET 10，共享工程和 Source Generator 使用 C# 9；生成器目标框架为 `netstandard2.0`。

## 架构设计

### 服务器集群

每个集群包含一个 GM、一个 Login、若干 Game 和若干 Gate 节点，均运行同一个 `DEServer` 程序，通过配置和节点 ID 区分职责。
Login 的唯一进程名为 `Login`，配置为根节点 `login` 单例对象，不使用 `Login0` 或按 ID 索引的 Login 字典。

1. GM 控制集群启动、关闭、节点状态、统计、Stub 分配和 GM 指令分发。
2. Game 承载 C# 实体和业务逻辑。Game 之间不直连，跨 Game 通信必须经过 Gate 转发。
3. Login 提供 HTTP 账号鉴权并永久保存规范化 Account → Gate 映射；首次鉴权成功后随机选择当前可用 Gate，在发起预留前记录映射。
   失败、断线和 Avatar 销毁均不删除该映射；已分配 Gate 不可用时返回 503，不改派，也不实现重启恢复或映射释放。
4. Gate 接受 Login 的客户端预留，生成带过期时间的随机令牌，管理客户端连接、消息转发和 Avatar 动态路由，
   并负责迁移期间的客户端输入缓存和 Start / End 逆序时的客户端输出缓存。

集群启动先由 GM 向全部 Game / Gate 下发 Stub 分配表；Game 收到后连接全部 Gate，完成内网注册后上报 `GameNetworkReadyNtf`。
GM 等全部 Game 网络就绪、全部 Gate 确认分配表后，发送 `AllNodeReadyNtf` 启动 Stub 初始化，保证跨 Game 创建空间时路由已可用。
全部 Game 的 Stub 就绪并上报 `GameReadyNtf` 后，GM 发送 `OpenGateNtf`；Gate 实际开始监听客户端端口后返回 `GateClientReadyNtf`。
Login 在鉴权运行时、HTTP 监听及到全部 Gate 的内网连接就绪后上报 `LoginReadyNtf`。
GM 等全部 Gate 的实际监听确认和 Login 就绪后发送 `OpenLoginNtf`，Login 开放鉴权并返回 `LoginOpenedNtf`，集群才完成启动。
客户端默认向 `http://127.0.0.1:4100/api/auth` 提交 version 1 JSON，携带本次登录的 GUID `requestID`、account 和 password。
鉴权仍仅检查账号／密码非空及启用 DB 时账号存在，不增加密码校验机制；托管异步查询结束后回到 I/O 线程。
原生完成回调重新收集当前可用 Gate，通过同步 `SelectLoginGateNative` 查询或分配固定路由，再发起预留，不使用鉴权前的可用性快照。
Login 通过 `PrepareClientLoginReq/Rsp`（SS `0x00020012/13`，version 1 JSON）向 Gate 预留会话，再返回公开端点、会话、KCP conv 和令牌。
客户端 v2 握手请求为 44 字节（包含 32 字节令牌），响应为 12 字节；v2 LoginReq 严格为 4 字节，不再携带账号，LoginRsp 保持原格式。
Gate 从预留记录取得账号；令牌只能用于对应会话的首次握手，预留过期和握手后的登录超时均清理临时接入资源，不影响 Login 的固定映射。

### 分布式实体与通信

- `ServerEntity`、`ClientEntity` 分别作为双端实体继承根，以 `Guid` 唯一标识，各自实现生命周期、组件管理、属性描述和序列化。
- 实体统一通过 `UnInitializeEntity()` 结束生命周期，依次执行 `PreUnInitialize()`、`UnInitialize()`、`PostUnInitialize()`；组件清理由对应的 base 阶段逐阶段逆序执行，重复或重入清理无效。
- Avatar 分为 `ServerAvatarEntity`、`ClientAvatarEntity`，Npc 分为 `ServerNpcEntity`、`ClientNpcEntity`。同一角色的双端 Avatar 通过属性同步和 RPC 通信。
  Demo 双端分别使用 `DemoServerAvatarEntity`、`DemoClientAvatarEntity`；本人 `DemoClientPlayerAvatarEntity` 单独继承框架 `ClientPlayerAvatarEntity`。
  服务器从业务程序集反射发现服务端实体；客户端在鉴权初始化前扫描已注册的业务程序集，不再由 GameInstance 手动注册实体。
  客户端分别从 `ClientAvatarEntity` 的非本人分支、`ClientPlayerAvatarEntity` 分支发现业务类型；无业务类型时回退到各自框架类型。
  服务器类型名通过将客户端类名中的 `Client` 替换为 `Server` 建立对应，PlayerAvatar 分支不注册为观察者实体。
  Space 使用 `DemoServerSpaceEntity`、`DemoClientSpaceEntity` 对应；反射创建的客户端业务实体需添加 Preserve。
  客户端 Entity 的同步属性代表服务器映射的逻辑状态；Transform 处理坐标，Space 组件保存 SpaceId / SpaceNo / Space 引用。
  每个非 Space 实体在基础 PreInitialize 装配 ClientModelComponent；组件只负责异步加载、模型替换及资源释放，不引用 Space 或 Transform。
  LoadAsync 返回并通过 LoadHandle 公开 AssetLoadHandle，调用方用 RegisterCompleted 订阅结果；模型初始状态由组件加载完成回调决定，根节点默认启用。
  IsLoaded 表示当前有可用模型，连续加载期间保留旧模型的可用状态；ModelHandle 表示当前模型句柄，Loading 比较它与最新 LoadHandle 判断模型是否就绪。
  每个非 Space 实体只装配一个 ModelCmpt，由其维护唯一当前模型；不在 Loading 中维护另一份模型或句柄集合。
  Demo Avatar / Npc 的 BasicInfo 只计算并提供当前 PrefabPath，不发起模型加载；Loading 等上层流程读取路径并调用 ModelCmpt.LoadAsync。
  新模型实例化成功后才释放旧模型；再次加载会取消未完成的旧请求，失败保留旧模型，组件清理统一释放全部模型及句柄。
  模型组件是纯客户端组件，不标记 EntityComponent，ParticipatesInPropertyTree 显式为 false；同步组件仍保留严格声明和挂载校验。
  本人直接处理入场、AOI 和属性 RPC，不保留 ClientSpaceManager、SpaceLoadingComponent 或 Entity 持有的 Loading 资源。
  入场 RPC 创建空间后立即更新 GameInstance.CurrentSpaceEntity，让本人进入并恢复快照，重建新观察者；旧空间及成员保留到业务 Loading DAG 销毁。
  逻辑入场完成后通知 GameSystem；GameInstance 按注册顺序更新、逆序清理系统，先保证逻辑正确，再使表现最终一致。
  GameSystem 基类维护 GameSystemState（Created / Initializing / Running / Stopping / Stopped），框架入口转换状态，仅 Running 系统更新。
  初始化中发生清理不得恢复 Running；重复或重入清理无效，异常保留 Stopping 并外抛，派生系统不额外保存停止标记。
  SpaceSceneGameSystem 只处理空间级子系统和场景资源；Loading 子系统管理切图、UI 和输入，LoadingInstance 代表一次完整切换空间流程。
  ClientSpaceTransition 保存旧新空间及成员引用快照，PreviousSpaces 包含全部尚未销毁的旧空间，连续切图替换 pending 不丢失清理责任。
  业务 LoadingGraph 通过依赖声明和 Kahn 拓扑排序组织 UI、旧成员销毁、旧空间销毁、场景加载、成员表现加载、连续切图检查及控制权交还。
  _BuildGraph 分开声明业务阶段与主干依赖，成员并发节点独立构建；Graph.Statistics 记录整图、调度阶段、业务阶段及各节点的开始、结束和耗时。
  时间戳使用 UTC，耗时使用 Stopwatch；并行阶段取实际时间跨度，中断清理单独计时，未执行节点不伪造执行时间，默认不打印统计日志。
  节点 OnPrepare 无视依赖提前请求异步资源，正式执行仍遵守依赖；OnInterrupt 按正向拓扑覆盖所有节点且只执行一次，完成必要销毁和资源释放。
  中断立即停止后续调度；若发生在节点回调中，等回调退栈后再执行中断钩子，避免重入实体生命周期。
  旧实体在 DAG 中通过既有 UnInitializeEntity 结束完整生命周期，不新增实体生命周期阶段；本人逻辑实例跨空间复用，隐藏旧模型并在新模型加载完成后替换。
  新入场立即使旧表现回调失效，系统中断和清理旧加载；不定义 Loading 失败、重试或回滚，不引入多线程。
  GameInstance 持有本人和最新逻辑 CurrentSpaceEntity，加载期间仍指向新空间；表现是否就绪仅由 GameSystem 记录。
  GameInstance.Root 下的 EntityRoot 平铺所有 ClientEntity.Root，根节点命名为 `[实体实际类型名][Guid]`，身份恢复后刷新名称。
  ClientEntityFactory 初始化时接收 EntityRoot.transform，创建实体时传入容器；实体自行创建和销毁 Root，GameInstance 不维护根节点实体集合。
  Entity 根节点仅作为生命周期和层级锚点，完整清理后销毁；Space 成员关系不改变 Avatar 根节点父级。
  业务 GameSystems 目录下每个系统一个目录；场景系统为 SpaceSceneGameSystem，持有 SpaceStaticSceneStreamingSubSystem 静态场景流式子模块。
  GameSystem 下边界明确的常驻模块统一称 GameSubsystem，通过 AddGameSubsystem 挂载、GetGameSubsystem 查询；生命周期由所属系统驱动。
  子系统提供 Initialize / Update / UnInitialize，按注册顺序初始化和更新、逆序清理；子系统不在 GameInstance 中独立注册。
  SpaceLoadingSubSystem 和 SpaceStaticSceneStreamingSubSystem 均为 GameSubsystem；LoadingInstance 是前者持有的单次切图流程。
  子模块当前整张加载场景 Prefab，管理 Space.Root/StaticScene 及场景句柄；成员模型由各自 ModelCmpt 管理，挂在 Entity.Root/Model 下。
  LoadingInstance.Entities 发起成员模型加载，检查 LoadHandle 成功及其与 ModelHandle 一致后判定就绪，不控制模型显隐；空间检查放在调用方，不持有模型资源所有权。
  Loading 中断仅停止调度并使旧回调失效；旧实体销毁通过生命周期清理模型和句柄，不在 Loading 中重复释放组件资源。
  坐标同步由 ClientAvatarTransformComponent 驱动实体 Root，场景系统不逐帧扫描成员模型；模型组件不提供空间相关接口。
  GameInstance 退出先清理实体及系统，最后销毁 Root。
- `ServerAvatarImmigateComponent` 封装 Avatar 的 `Real` / `Ghost` / `Teleporting` 迁移角色，依据 KBEngine 2.5.12；
  `ServerAvatarSpaceComponent` 封装空间出入、请求及 `SpaceId` / `SpaceNo`；Transform 组件封装位置和旋转。
  源迁移时转成 Ghost，把收到的 RPC 按指定目标 Game 的 MailBox 经 Gate 转发；目标恢复并预校验后按 MigrationEnd、void Enter、TeleportResult 顺序交接。
  OwnerGate 会合 MigrationStart / MigrationEnd；成功路径另等源 SourceInputDrained，再发送 MigrationOver、按 FIFO 释放客户端输入并切换关联。
  目标从 Teleporting 变为 Real；源收到成功 TeleportResult 后删除 Ghost，并经同一 OwnerGate 会话发送排空确认。
  失败源恢复快照及 Real，向 Gate 发送失败 MigrationEnd 后重新入原 Space；源上下文保留到恢复回调结束，阻止同步重入。
  成功或失败恢复为 Real 且本次处理结束后均可再次传送。
  Gate 从 Start 起缓存新客户端输入，旧输入继续经 Ghost 转发；复用 TeleportResult 排空源输入，成功迁移时保证同一客户端 RPC 调用保序。
  该保证依赖会话连续有效、顺序发送和串行分发，是 DEGF 扩展；不修改 KBE Avatar 角色，不覆盖异步任务完成顺序。
  Server → Avatar 输入不冻结，输入与输出分队列；失败路径只会合 Start / End 并向源释放新输入，已转发的旧 RPC 仍可能丢失或乱序。
  源对象删除后保留 5 秒转发路由处理旧 MailBox；不增加迁移重试定时器、自动重发、应用级 RPC ACK 或容灾协议。
  迁移内部协议 v4 携带当前／最近客户端会话及初始化状态，使用 MigrationStart、TeleportToGame、TeleportResult、MigrationEnd、MigrationOver、SourceInputDrained。
  集群节点需同版；外层消息不变。
  各状态及 Gate 会合标志见 `Docs/AvatarEntityImmigrationDesign.md` 的 KBEngine 固定版本源码表。
- `EntityPropertyAttribute`、`EntityComponentAttribute` 和 `EntityPropertyFlag` 统一由 `DE.Share/Entities` 定义，命名空间为 `DE.Share.Entities`；实体是属性树根，`Guid` 是根属性，标注 `[EntityComponent]` 的组件持有属性构成子节点。
  组件通过 `AddComponent(component)` 装配；SG 根据 `[EntityComponent]` 持有属性生成组件实例到属性名哈希的引用路由，继承类继续调用基类路由。
  继承链中的属性平铺在当前节点，组件类名不参与协议标识，组件不保存持有属性名称。
  节点及叶属性均以属性名的 UTF-8 FNV-1a 64 位哈希定位，不分配递增 ID；不同组件允许同名属性，SG 检查同节点继承链内的哈希冲突。
  业务通过 partial 类型内私有 `__` 字段声明属性；生命周期和回调保留在手写文件，SG 在 `.g.cs` 中生成强类型访问、编解码和脏标记代码。
  不使用运行时 metadata、反射或读写委托；手写属性及自动属性上的 `[EntityProperty]` 会产生编译错误。
  暂不支持数组、List、Dictionary 等容器 EntityProperty；不支持的字段类型在编译期报错。
  服务器以 `AutoSyncProperty` 控制是否记录脏属性并自动同步，默认关闭；ServerAvatarEntity 开启，ServerSpaceEntity 关闭。
  自动同步标记、脏属性集合、写入检查和发送目标封装在 `ServerEntity.AutoSyncProperties.cs`；脏集合按需创建。
  `ServerSpaceEntity.AutoSyncProperties.cs` 维护每个空间的 100 ms 定时器，只驱动本空间成员 Avatar 的自动同步。
  定时器在空间 PostInitialize 启动、PreUnInitialize 停止；未入空间的实体不参与周期同步，Space 自身仍可生成快照。
  服务端编解码哈希、读写器、上下文、协议入口及应用通知位于 `DE.Server/Entities/Serialization`，保持 `DE.Server.Entities` 命名空间。
  共享标记不绑定双端运行时；SG 根据声明类型的继承关系选择对应运行时生成代码。
  GameRuntimeState 不维护全局属性同步定时器；组件通过生成代码直接通知 OwnerEntity。
  客户端不维护脏属性集合或生成 Patch，setter 仅负责赋值及业务回调。
- 属性树协议采用 v4，Profile（Owner、Observer、Migration）与 Mode（Snapshot、Patch）独立。
  Owner 包含 ClientServer 和 AllClients，Observer 包含 AllClients；Migration 包含服务端状态，拒绝未知或缺失的已选属性。
  Snapshot 使用递归 TLV；Owner / Observer 可跳过未知节点，缺失可选属性保留当前值，`Guid` 必须存在。
  Patch 由服务器生成并同步到客户端；setter 只标脏，按完整属性路径去重，发送时由 SG 读取当前字段，每个属性仅发送最终值。
  本地属性回调仍按实际赋值执行；网络不记录中间值，不保证跨属性变化顺序，序号仅用于诊断和迁移延续。
  接收端完整验证后直接写后备字段，不触发 `OnBeforeXChange` / `OnAfterXChange`，随后通过 `OnPropertiesApplied` 通知业务。
  客户端依赖有序传输按接收顺序应用 Patch，不维护同步基线，不去重或检查序号缺口；服务器没有接收 Patch 的入口。
  空间周期同步处理 `AutoSyncProperty` 开启且为 Real 或 Teleporting 的成员 Avatar，发给 Owner 及 AOI 观察者；Ghost 不同步，不扫描全局实体或 Stub。
  每次同步一次性发送全部脏属性当前值，发送后清空脏标记，暂不处理发送失败或重试；不分 batch，属性写入和编解码按单线程顺序调用。
  普通 RPC 与属性同步不保证相互顺序，不增加通用强制刷新或跨通道排序机制；入场流程在生成入场快照前显式同步脏属性。
  迁移快照前同步脏属性并冻结源实体属性写入，目标从快照序号继续；回滚后恢复写入。单值上限 1 MiB、包上限 4 MiB、脏属性按单个 4 MiB 包预算约束，最多 65535 个路径。
  组件类重命名不影响标识，继承逻辑由生成方法调用基类生成方法串接。
- `ServerAvatarEntity` 支持跨 Game 迁移；`ServerStubEntity` 表示集群范围内全局唯一服务，如 OnlineStub、MatchStub、SpaceStub。
- 初始化职责：`PreInitialize` 初始化实体属性和字段，构造组件并准备组件属性和字段，随后恢复身份及属性快照；`Initialize` 处理组件依赖初始化；`PostInitialize` 处理收尾逻辑。
- 清理职责：`PreUnInitialize` 逆序撤销收尾逻辑并停止活动；`UnInitialize` 逆序解除组件依赖；`PostUnInitialize` 逆序清理属性、字段及组件挂载。实体清理入口顺序执行三个阶段，不捕获异常；任一阶段异常直接向外传播并中断后续阶段。
- `ServerEntityComponent`、`ClientEntityComponent` 不维护 `LifecycleState` 或 `IsInitialized`，生命周期入口直接调用对应阶段，不做组件状态检查。
- 所有生命周期函数需有明确职责注释；派生类调用对应 base 方法，清理需容忍部分初始化状态。
- 组件只允许在实体 `PreInitialize` 中添加，添加时立即执行组件 `PreInitialize`。组件后续五个阶段由 `ServerEntity` / `ClientEntity` 对应生命周期函数逐阶段调用；派生类调用对应的 base 方法。
- `ServerEntity`、`ClientEntity` 分别管理 `ServerEntityComponent`、`ClientEntityComponent`，组件集合分别在双方模块内实现。
- `ServerAvatarTransformComponent`、`ClientAvatarTransformComponent` 直接操作 `Position` 和 `Rotation` 属性，使用共享数学类型。
  两个属性标记 SnapshotOnly，保留 Owner / Observer / Migration 快照和持久化，不记录脏标记或生成、接收常规 Patch。
  连续移动使用独立 AvatarMovement 协议，不经过实体 RPC：上报为 Space Guid、XYZ、三轴弧度（40 字节），广播增加实体 Guid（56 字节）。
  本人按 100 ms 最小间隔上报变化；起步、起转均遵守相同计时和姿态阈值，不额外立即上报。
  服务端校验 Gate / 会话 / Space、有限数值及服务器时钟距离预算，空间用独立 100 ms 定时器广播到 AOI 观察者，不改变属性同步的 100 ms 定时器。
  TransformCmpt 的 MoveSpeed / TurnSpeed 为常规 AllClients 属性，默认 5 空间单位/秒和 720 度/秒，随属性广播及迁移快照同步。
  本人按 MoveSpeed / TurnSpeed 逐帧移动、转向；观察者位置按 MoveSpeed 追赶，旋转参考 KBE 使用 Slerp(current, target, 8f * deltaTime) 阻尼。
  旋转阻尼系数为客户端常量，不使用 TurnSpeed；新目标不重置插值计时，本人只接受专用纠正。
  普通属性 Patch 不刷新 Root 姿态，模型组件不负责坐标；服务端位移校验直接使用 MoveSpeed，不维护独立速度配置。
  本人距上次成功上报满 100 ms 后比较表现与 TransformCmpt 数据姿态，默认位置误差超过 0.5 空间单位或旋转误差超过 5 度才上报。
  上报发送后直接推进本人数据姿态作为比较基准，不额外保存上次上报姿态；入场快照和服务端纠正覆盖该基准。
  观察者表现偏离数据位置超过 5 空间单位时直接对齐完整姿态，否则按上述位置追赶和旋转阻尼处理；位置阈值为客户端参数，旋转误差不触发直接对齐。
  迁移期间 Gate 丢弃移动输入输出、Game 丢弃非 Real 上报，不缓存或经 Ghost 转发；入场快照建立初始姿态，MigrationOver 不补发移动。
  移动消息不带时间戳、序号、速度或未实现的落地标志；协议与限制见 Docs/RpcAndSystemCommand.md。
- 普通远端实体通过 `EntityMailBox` 固定寻址；Avatar 通过绑定 OwnerGate 的 `EntityProxy` 动态寻址。
- 实体 RPC 由 `[ServerRpc]`、`[ClientRpc]` 显式暴露，调用和分发代码由 `DE.Share.EntityRpcSG` 生成。
- `SystemCommand` 用于迁移、远程实体创建等框架操作，与实体 RPC 使用独立的消息和分发入口。
- `SpaceStub` 直接管理空间实例，按 SpaceNo 规划常驻空间，通过创建策略选择 Game 并发起远程创建；空间注册后由创建命令处理流程报告 SpaceStub。
- `SpaceEntityStubProxy` 表示 Space 在 Stub 上的代理，保存创建状态及统计；InitStub 一次发出全部创建请求，不使用待创建轮询。
- `SpaceStub.Init.cs` 处理启动和创建确认，`SpaceStub.Stat.cs` 处理负载统计。空间每分钟上报 UTC 时间和当前人数，不维护版本戳。
- `ServerSpaceAvatarManageComponent` 管理空间 Avatar 成员和进出，`ServerSpaceStatisticsComponent` 在组件初始化时启动每分钟人数上报，并在清理时注销定时器；实体分别通过 `AvatarManageCmpt`、`StatisticsCmpt` 引用。
- 空间实体在服务端命名为 `ServerSpaceEntity`，客户端对应 `ClientSpaceEntity`；`ClientEntityFactory` 映射双端类型名。
- 服务器入场成功后按会话状态发送 `InitializeClientWorld` 或 `OnEnterSpace` RPC，传递空间、Owner 和可见实体的 `EntitySerializer` 数据，不定义专用编解码器。
- Game 发出创建响应后才执行会话绑定回调并主动入场；Gate 按连接顺序发送 LoginRsp 和后续 Avatar RPC，确保客户端先创建 Avatar。
- 同账号新会话接管保留服务端 Avatar、空间及 AOI，不执行 Leave / Enter；已有空间通过 InitializeClientWorld 重建新客户端世界，未入场才请求登录空间。
  ServerAvatarSessionComponent 维护 Detached / Initializing / Ready、当前会话及最近接受的会话；快照构建与真实入场回调分离，客户端校验会话并防重复初始化。
  Game 先发创建响应，Gate 先发 LoginRsp 再发世界初始化，初始化发出后开放普通输入输出；不增加登录缓存或客户端就绪 ACK。
  ServerRpcPayload v4 携带 ClientSessionId / DeliveryKind，普通客户端输入输出、Ghost 转发和迁移队列均隔离旧会话；普通 Server→Avatar RPC 保持原行为。
  Gate 普通断线保留当前 Game 路由，真实 Avatar 销毁才清除，迁移源 Ghost 删除不清路由；当前不实现自动重连、离线过期或 Gate 重启恢复。
- 不等待客户端就绪 RPC；客户端仅在加载器设置前保留待加载场景和 AOI 变化，不缓存 Avatar 创建前的 RPC。
- 客户端主动 logout 由 AuthModule 发起、Gate 持有同账号登录屏障、最终 Game 执行；普通断线仍保留 Avatar。
  等待现有迁移完成后，角色停止活动并生成 Persistent 快照；启用 DB 时收到 MongoDB 写确认后才离场、销毁并回复成功。
  保存失败保留冻结角色和快照，按同一 LogoutId 串行重试；客户端断线不取消已受理的退出，Login 固定路由不释放。
  Persistent 为服务端专用存档 Profile，严格选择 Persistent 标记，包含 SnapshotOnly 姿态，不包含会话和迁移运行时状态。
  存档以内部 PersistenceToken / lastLogoutId 条件更新隔离延迟旧写入；登录异步读取并在 Initialize 前恢复快照。
  客户端在网络回调退栈后完整清理并重建 GameInstance 返回登录界面；超时或断线只表示本地退出，服务端结果未确认。
  协议、迁移、落库和失败语义见 `Docs/ActiveLogoutDesign.md`。
- 服务器 Avatar 使用 `OnBeforeEnterSpace` / `OnAfterEnterSpace`、`OnBeforeLeaveSpace` / `OnAfterLeaveSpace` 回调。
  普通及迁移入场均在设置空间属性、加入成员表和 AOI 后，调用 `OnAfterEnterSpace` 前强制同步脏属性到 Owner 和 AOI 观察者。
  `OnAfterEnterSpace` 检查没有待同步的脏属性，非空时抛出异常；检查通过后生成快照并发送一次入场通知，不额外同步或清空脏属性。
  暂不处理入场通知发送失败，不维护待通知队列或重试。
- 空间以 bool CanEnter 预校验普通失败，void Enter 正式入场；业务回调及不变量异常外抛，不转成普通失败或假成功。
  本地传送离场后目标 CanEnter 拒绝时，尝试原 Space 的 CanEnter 和 Enter 恢复；相关入场失败错误码表示预校验拒绝。
- 迁移目标在同一 TeleportToGame 处理函数内完成恢复、预校验、注册，依次发送 MigrationEnd、执行 void Enter、发送成功 TeleportResult；
  End 发布后的 Enter 异常外抛，不转换成失败回滚；End 本地发送返回 false 时仍执行 Enter，但不发成功结果，保留目标 Teleporting 和源 Ghost。
  目标收到 MigrationOver 前为 Teleporting，可执行业务及属性同步但不能再次传送；AOI 不维护迁移完成状态。
- `Teleport` 返回 `TeleportErrorCode`，由调用方记录错误或提示玩家；跨 Game 的 Success 仅表示迁移发起成功，后续结果由异步协议处理。
- AOI 模型位于 `DE.Server/AOI`；Avatar 使用 `Entities/Avatar/ServerAvatarAOIAgentComponent`，Npc 暂不装配 AOI 组件；空间组件位于 `Entities/Space`。公共状态、移动和离场逻辑封装在 `AOIAgent` 中；模型通过 `AgentEventEnter`、`AgentEventLeave` 报告可见性变化。

## 模块与依赖边界

### Client/Demo

Unity 工程包含框架、Demo 业务和双端共享源码。框架源码根目录为 `Client/Demo/Assets/DEFramework/Scripts`：

| 目录/程序集 | 职责 |
| --- | --- |
| `DE.Client.Foundation` | 应用架构、资源、日志、网络、UI、实体、鉴权和 GM 等客户端核心能力 |
| `DE.Client.Features` | 可复用的游戏功能扩展层，当前保留程序集说明 |
| `DE.Client.Editor/Editor` | 仅在 Unity Editor 编译的框架编辑器工具 |
| `DE.Share.Foundation` | 双端共享的基础类型、定点数和纯 C# 数学类型 |
| `DE.Share` | 双端共享的属性标记、消息和 RPC 定义 |
| `DE.Share.DataFramework` | 配置表描述、加载、缓存、Provider 和 DataRuntime |
| `DE.Share.Data` | 框架配置行定义，如 Space、Npc |

- Demo 源码位于 `Client/Demo/Assets/Demo/Scripts`，包含 `Demo.Client` 和 `Demo.Share.Data`。
- Foundation 不依赖 Features 或 Demo；Features 可依赖 Foundation；框架层不引用 Demo 业务或 Demo 数据类型。
- Demo 通过 `ApplicationRoot.RegisterGameplay` 注册业务程序集和 `GameInstance` 工厂，框架不直接创建 Demo 类型。
- 客户端 Application 层常驻子模块统一使用 Module 命名，如 UIModule、AssetModule、NetworkModule、CameraModule、GMModule、AuthModule、InputModule；
  System 表示 GameInstance 下的玩法子模块。Foundation 的 GameInstance、GameplaySystem、GameSubsystem 及通用玩法系统位于 `Gameplay` 目录。
- Application 不维护关闭或待返回登录流程标记，由业务保证流程正确性；返回登录通知由 AuthModule 在网络回调退栈后的 Tick 发出。
- GameInstance 不维护退出、清理中或清理失败等保护状态，也不发布会话结束通知；logout 与清理的调用顺序暂由业务保证。
- 程序集边界和引用由 `.asmdef` 管理。两个共享数据程序集关闭自动引用，使用方应显式添加引用。
- `Assets/csc.rsp` 定义 `DE_CLIENT`；服务端通过 `Server/Framework/Directory.Build.props` 统一定义 `DE_SERVER`。
- `Demo.sln` 和客户端 `.csproj` 由 Unity 生成，不纳入版本控制；调整程序集后先在 Unity 刷新资源并重新生成项目文件。
- 移动资源时保留 `.meta` GUID；新增资源需包含相应 `.meta`，避免破坏场景、脚本和程序集引用。
- `Assets/Demo/Asb/Scene` 按 `Scene[场景ID]_[区域]/Scene[场景ID]_[区域].prefab` 组织，当前区域均为 `01`。
  场景目录目前仅放同名 Prefab，后续 NavMesh 和流式加载后处理数据随区域扩展。
- `Assets/Demo/Asb/SceneItem` 每个物件按 `[物件名]/[物件名].prefab` 组织；私有纹理、网格、材质和后续 LOD 随物件保存。
  共享资源统一放在 `Common`。

### Server/Engine

- C++17 CMake 工程，目标程序为 `DEServer`。
- `src` 包含节点、网络、HTTP/Telnet、配置、日志、定时器和托管运行时桥接；`3rd` 管理本地第三方依赖。
- C++/C# 桥接两端分别位于 `src/managed` 和 `Server/Framework/DE.Server/NativeBridge`。
- `build_engine.bat` 默认构建 Debug，输出目录为 `build/engine`；Windows 可执行文件位于 `build/engine/src/Debug/DEServer.exe`。
- `build_test.bat` 在独立的 `build/test` 目录构建 `engine_smoke_tests`，并运行 CTest。

### Server/Framework

- `Framework.sln` 包含服务端框架、Demo、共享源码链接工程、生成器和测试工程。
- `DE.Server.Foundation` 为服务端基础层；`DE.Server` 实现实体框架、数据库、鉴权和 NativeBridge；`Demo.Server` 实现 Demo 业务。
- `DE.Share.Foundation`、`DE.Share`、`DE.Share.DataFramework`、`DE.Share.Data` 链接 Unity 框架目录中的共享源码。
- `Demo.Share.Data` 链接 Unity Demo 目录中的共享数据源码。修改共享类型时直接修改这些源文件，不维护服务端副本。
- `DE.Share.EntityPropertySG`、`DE.Share.EntityRpcSG`、`DE.Share.DataTableSG` 分别生成实体属性访问及回调、RPC 和配置表代码。
  属性生成器同时生成双端各类的强类型序列化和反序列化方法，不进行跨组件属性重名检查。
- `DE.Share.Tests` 保留共享层测试工程；当前阶段仅做编译验证，不新增或运行测试。

### 数据、配置与启动脚本

- `Data/Excel` 存放双端配置表。加载与缓存机制属于 `DE.Share.DataFramework`，框架与 Demo 的行定义分别放在各自数据工程中。
- 数据工程可依赖 DataFramework，不依赖实体或业务逻辑层；共享代码需兼容 Unity，不引入服务端专用 API 或 Unity 引擎依赖。
- `DataRuntime` 按单线程使用；后台预热必须完成后再访问数据或关闭运行时，每张表的 Provider 由工厂独立创建。
- `Server/Config/local-dev.json` 为本地集群配置，包含节点、日志、KCP、托管程序集、预加载程序集、数据目录和 MongoDB 设置。
  `login` 为单例对象；Gate 的 `clientNetwork.publicEndpoint` 定义返回客户端的公开 KCP 端点，替代旧的 Gate `authNetwork`。
  根节点 `clientAdmission` 默认 reservationTtlMs=15000、loginTimeoutMs=10000、maxPendingPerGate=10000。
- 配置中的托管 DLL 和 `dataRoot` 相对路径以配置文件所在目录为基准。默认托管 DLL 指向 Debug/net10.0 输出。
- `database.enabled` 默认 `true`，仅 Login 和 Game 的托管运行时启动时连接并检查 MongoDB，GM / Gate 不创建数据库服务。
  可用 `DEGF_MONGODB_URI` 覆盖连接字符串。
  本地配置暂设为 `false`，用于无 DB 联调：跳过数据库参数校验、初始化和账号存在性查询，仍保留账号、密码非空检查与 Gate 路由校验。
  关闭时 `DatabaseService` 为 null，Login / Game 启动日志明确提示无 DB 开发模式；不能验证数据库读写或账号存在性，恢复 DB 时将其设回 `true`。
- `Server/Scripts/start_server_cluster.py`、`kill_server_cluster.py` 实现集群启动与强杀，当前提供 `.bat` 包装入口。
- 启动脚本支持 `--config` 和 `--exe`，默认使用本地配置和 Debug 引擎产物；集群日志默认写入 `Server/Scripts/logs`。

## 构建与验证

以下命令均从仓库根目录执行；默认使用 Debug。C++ 构建需要 CMake、MSVC 和 Windows SDK，C# 构建需要 .NET 10 SDK。

### C# 服务端

```powershell
dotnet build Server/Framework/Framework.sln -c Debug
```

也可使用 `Server/Framework/build_framework.bat Debug`。局部修改可先构建受影响的 `.csproj`。

### C++ 引擎

```powershell
cmd /d /c "call Server\Engine\build_engine.bat Debug <nul"
cmd /d /c "call Server\Engine\build_test.bat Debug <nul"
```

批处理末尾有 `pause`，自动执行时用 `<nul` 避免等待键盘输入。需要 Release 时将参数改为 `Release`。

### Unity 与生成器

- 客户端 C# 编译检查可使用 Unity 生成后的 `dotnet build Client/Demo/Demo.sln -c Debug`。
- 启动注册验证在 Unity Test Runner 的 EditMode 中运行 `Demo.Client.Tests.GameplayRegistrationTests`。
- 修改生成器时同步更新 `Client/Demo/Assets/Plugins` 中对应的分析器 DLL，保留现有 `.meta` 配置。
- 修改 DataTableSG 或升级 ExcelDataReader 后，可执行以下同步脚本：

```powershell
./Server/Framework/sync_data_plugins.ps1 -Configuration Debug
```

该脚本只同步 `DE.Share.DataTableSG.dll` 和 `ExcelDataReader.dll`，其他生成器需单独同步。
不要手改生成的 C# 文件或 Unity 自动生成的工程文件。
共享源码修改需验证客户端与服务端；NativeBridge API 表、结构布局或消息协议修改需同步检查 C++ 和 C# 两端，并重新构建。
当前阶段仅按改动范围编译验证，不新增或运行测试；仅文档修改无需编译。

## 编码规范

1. 左花括号另起一行。
2. 目录名和文件名禁止中文。
3. 类名和函数名采用大写驼峰，修改已有类型时保持周边命名风格。
4. 单行最大长度为 160 个字符。
5. Entity 和 Component 的 `PreInitialize`、`Initialize`、`PostInitialize`、`PreUnInitialize`、`UnInitialize`、`PostUnInitialize` 六个核心生命周期函数必须放在类型主文件中。
   不能放在功能拆分的 partial 文件中；功能逻辑可按现有目录结构拆分。
6. 初始化和清理遵循依赖顺序：先清理实体和节点，再关闭数据服务，最后注销程序集解析与异常处理、重置身份信息。
7. 异常只在操作入口、异步回调和跨语言边界统一记录 Error 并返回失败，不聚合、包装重抛或用默认成功结果掩盖错误。
   底层失败直接传递到所属操作边界；需要返回失败的接口由调用方检查后中止，不把日志后返回当作初始化、入场或落库成功。
   参数、协议和状态约束在负责其输入的入口检查一次；删除内部重复检查，不删除会话隔离、重入控制和资源所有权检查。

## 工作文档约定

- plan（实施计划）和 spec（任务规格）仅在当前会话中使用，不写入仓库、不提交、不存档。
- 不因技能或工作流程要求创建 plan / spec 文件；需要长期保留的架构、契约和使用说明，直接更新现有正式文档。

## 参考文档

- `Client/README.md`：客户端程序集职责与依赖。
- `Docs/ClientStartup.md`：业务注册与启动顺序。
- `Docs/DataFrameworkDesign.md`、`Docs/DataProjects.md`：数据框架契约与配置表接入。
- `Docs/RpcDesign.md`、`Docs/RpcAndSystemCommand.md`：RPC 与框架命令通道。
- `Docs/AvatarEntityImmigrationDesign.md`：Avatar 传送与跨 Game 迁移。
- `Docs/SharedMathematics.md`：共享数学类型与运算约定。
- `Docs/ErrorHandling.md`：必要校验、重复保护和异常返回边界。

设计文档和历史计划可能保留旧命名或旧目录；涉及当前行为时结合源码、`.csproj` 和 `.asmdef` 核实。
