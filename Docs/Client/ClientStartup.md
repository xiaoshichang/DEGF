# 客户端启动注册

两个工程各自维护 `Assets/Scenes/Runtime.unity` 的 Data Root 和 Login URL。
MOBA 用 `MobaBootstrap` 注册基础实体和 `MobaGameInstance`，读取 `Data/MOBA/Excel`，登录端口为 14100。
MOBA 进房后等待显式开局，双端驱动与清理顺序见[房间与战斗生命周期](../MobaDemo.md#房间与战斗生命周期)。
以下流程以 MMO 的 `Demo.Client` 为例。

Demo.Client 引用 DE.Client.Foundation，通过 ApplicationRoot.RegisterGameplay 注册业务程序集和 GameInstance 工厂。框架不引用 Demo 类型。

## 启动顺序

1. SubsystemRegistration：ApplicationRoot 清空业务入口及实体类型注册，支持关闭 Domain Reload 后重复进入 Play Mode。
2. BeforeSceneLoad：DemoBootstrap 注册 typeof(DemoGameInstance).Assembly 和 () => new DemoGameInstance()。此时只保存工厂，不创建或初始化实例。
3. ApplicationRoot.Awake：确认注册完成，收集框架和业务程序集，初始化配置表运行时、资源、UI、InputModule、网络；
   扫描业务实体后初始化鉴权、GM 和 CameraModule，最后创建 GameInstance 并执行 Init。

DemoBootstrap 不需要挂在 GameObject 上。场景保留 ApplicationRoot 组件，不再配置 AssemblyNameList。

当前支持注册一个业务程序集和一个 GameInstance 工厂。参数不能为空，同一运行会话中重复注册会报错；未注册或工厂返回 null 也会明确报错。

ApplicationRoot 用 ExcelDataProvider 初始化 DataRuntime。Data Root 在 MMO 场景中设为 `../../../Data/MMO/Excel`，
相对 Application.dataPath 解析，也可指定绝对路径；退出时先结束实体、GameSystem 和其他服务，再关闭配置表运行时。
SpaceData.ScenePrefabPath 是相对 Assets、包含 `.prefab` 扩展名的逻辑资源路径。

实体类型由 ClientEntityFactory 在鉴权初始化前从业务程序集发现，不再由 DemoGameInstance 手动注册。
ServerMMOAvatar 映射到继承 ClientAvatarWithMovement 的 ClientMMOAvatar。本人 ClientMMOPlayerAvatar 继承 ClientPlayerAvatarWithMovement。
普通 Avatar 从 ClientAvatar 的非本人分支发现，本人从 ClientPlayerAvatar 发现；无业务类型时回退到各自框架类型，多个根分支直接报错。
Space 使用 ServerMMOSpace / ClientMMOSpace 对应；工厂将客户端类名中的 Client 替换为 Server，PlayerAvatar 分支不参与观察者映射。
反射发现的实体必须有公共无参构造函数；类型名映射冲突会在启动时报错。会话重置和鉴权清理会恢复框架默认类型。

## Login 鉴权与 Gate 接入

集群使用唯一 `Login` 进程和根节点 `login` 单例配置。客户端 AuthModule.LoginUrl 默认为
`http://127.0.0.1:4100/api/auth`，不再访问各 Gate 的 HTTP 鉴权端口，也不在客户端选择 Gate。
每次登录生成一个非空 GUID RequestID，HTTP version 1 JSON 使用 `version`、`requestID`、`account`、`password` 字段。
Login 返回的 `requestID` 和规范化 `account` 必须与本次尝试一致；客户端拒绝旧尝试的异步回调。

Login 先检查账号／密码非空，启用数据库时再查询账号存在；当前不增加密码比对或其他账号安全功能。
异步数据库查询结束后，托管完成回调通过 DEThreadDispatcher 回到 I/O 线程，只返回鉴权结果。
原生回调在鉴权成功后重新收集当前可用 Gate，再同步调用 SelectLoginGateNative 查询规范化 Account → Gate 固定映射。
没有映射时从这份最新列表中随机选择并立即记录，然后才请求该 Gate 预留会话；不使用异步查询开始前的 Gate 可用性快照。
映射在本次 Login 进程内永久保留，预留失败、断线及 Avatar 销毁都不删除；已有 Gate 不可用时返回 503，不改派。
当前不实现映射释放、Login 重启恢复或跨 Gate 接管。

Gate 为预留分配 SessionId、KCP conv 和随机 32 字节 admissionToken；Login 在预留成功后返回
`gateServerId`、`clientHost`、`clientPort`、十进制字符串 `sessionId`、`conv`、64 个十六进制字符组成的 `admissionToken` 和 `expiresAtUtc`。
公开地址来自 Gate 的 `clientNetwork.publicEndpoint`，旧 `authNetwork` 配置已移除。
AuthModule 使用返回的端点和会话连接 KCP，并在 v2 握手请求中发送令牌。
握手请求严格为 44 字节，响应仍为 12 字节；随后 v2 LoginReq 只有版本和保留字段共 4 字节，不携带账号。
Gate 仅使用预留记录中的账号进入既有 Avatar 登录流程，LoginRsp 格式、Avatar 创建、同账号接管及迁移逻辑保持现有契约。
客户端在 HTTP 鉴权、KCP 连接、握手和等待 LoginRsp 四个阶段分别限时 15 秒。每帧先处理收包，再检查当前阶段是否超时。
超时走登录失败流程，作废请求 ID，断开旧连接并恢复登录界面，玩家可手动重试。

Gate 验证对应会话未过期且令牌匹配后消费令牌，开始等待 LoginRsp 成功发出。
根节点 `clientAdmission` 默认预留有效期 `reservationTtlMs=15000`、握手后登录完成期限 `loginTimeoutMs=10000`、
每 Gate 待接入上限 `maxPendingPerGate=10000`；超时回收临时接入资源，不删除 Login 的固定 Account → Gate 映射。
Login 的 HTTP 鉴权和预留流程另受 `login.requestTimeoutMs` 约束，本地配置为 3000 ms。

GM 先完成分配表、Game 网络和 Stub 就绪，再发送 OpenGateNtf。
每个 Gate 实际监听成功后回复 GateClientReadyNtf；Login 的鉴权运行时、HTTP 监听及全部 Gate 内网连接就绪后回复 LoginReadyNtf。
GM 收齐上述确认才发送 OpenLoginNtf，Login 开放 `/api/auth` 并回复 LoginOpenedNtf；开放前请求返回未就绪。
Login 和 Game 在 `database.enabled=true` 时初始化数据库服务，GM 和 Gate 不创建数据库服务。

## GameObject 层级

GameInstance.Init 创建持久化的 Root（名称为 GameInstance），其下创建 EntityRoot 容器。
所有 ClientEntity.Root 都直接挂在 EntityRoot 下，实体类型和空间归属不改变这一平铺关系：

```text
GameInstance
└─ EntityRoot
   ├─ [ClientMMOPlayerAvatar][Guid]
   ├─ [ClientMMOSpace][Guid]
   │  └─ StaticScene
   │     └─ 地图对象
   ├─ [ClientMMOAvatar][Guid]
   └─ [DemoClientNpcEntity][Guid]
```

实体类型在鉴权初始化前扫描；GameInstance.Init 创建 EntityRoot 后，将其 Transform 传入 ClientEntityFactory.Initialize。
本人和观察者均通过工厂创建。ClientEntity.InitializeEntity 接收容器，在 PreInitialize 前创建自己的根节点并挂到容器下，
身份和快照恢复后、Initialize 前统一刷新名称为 `[实体实际类型名][Guid]`。
根节点在六阶段实体生命周期中保留，完整 PostUnInitialize 返回后停用并销毁；重复清理无效。
实体必须在工厂绑定容器后创建。GameInstance 不登记或维护根节点所属实体集合，实体持有者负责结束其生命周期。
退出时先解除工厂的容器引用，再清理本人及逻辑空间、GameSystem、GameInstance.Root。
Space.Entities 只表示逻辑成员关系，Avatar 根节点不会被挂到 Space 根节点下。
成员 Prefab 位于各自 Entity.Root/Model 下；非 Space 实体的 ClientModelComponent 自行管理模型资源，静态场景由流式子系统管理。

## 客户端空间入场

ClientAvatarTransformComponent 只处理空间坐标属性。ClientAvatarSpaceComponent 保存 SpaceId、SpaceNo 和 Space 引用，
通过 EnterSpace / LeaveSpace 建立或解除空间成员关系。
ClientPlayerAvatar 直接接收入场、可见性变化和属性 Patch RPC；不再存在 ClientSpaceManager 或 SpaceLoadingComponent。
Entity 的同步属性表示服务器映射的逻辑状态，并提供用于组织层级的 Root。
非 Space 实体在基础 PreInitialize 自动装配 ClientModelComponent，通过 ModelCmpt 访问；组件独立拥有本地模型资源和加载状态。
组件不标记 EntityComponent，ParticipatesInPropertyTree 显式为 false，不加入属性树协议；同步组件仍必须通过原有声明和挂载校验。
切图实例、静态场景流式策略及 Loading UI 由 GameSystem 下的子系统管理。

GameInstance 持有 PlayerAvatar 和 CurrentSpaceEntity。AuthModule 创建本人并交给 GameInstance 管理，账号信息仅按 AvatarId 读取该引用。
CurrentSpaceEntity 始终表示最新逻辑空间：入场 RPC 创建空间后立即更新，加载期间也不会变为 null 或退回旧空间。
本人 SpaceCmpt.Space 随入场建立关系；退出或重新登录时先撤销本人及当前空间引用，再清理本人和所持逻辑空间。

新的登录会话复用服务端 Avatar 时，保留原 Avatar、当前空间、成员表及 AOI 关系，不执行 Leave / Enter 或相关业务回调。
ServerAvatarSessionComponent 维护 Detached / Initializing / Ready、当前会话及最近接受的会话标识；旧断线不能解除新绑定。
Game 先发送创建／复用成功响应，让 Gate 按序发送 LoginRsp，再为新会话发送 InitializeClientWorld。
已有空间时，`CreateClientWorldSnapshot` 读取 Space、Owner 和当前可见实体。无空间时，MMO、MOBA 都先下发本人快照。
客户端成功应用后 `IsClientWorldInitialized` 为真，`IsSpaceEntryComplete` 仍为假。此时可接收 Owner 补丁，不触发 `SpaceEntered` 或地图加载。
[集群架构](../ServerArchitecture.md#集群启动顺序)决定后续入场行为。MMO 自动请求登录地图，MOBA 等待玩家进房。
实际入场由 `OnAfterEnterSpace` 触发通知。已就绪会话首次入场和后续切图都使用 `OnEnterSpace`。
包含空间的两种通知共用快照应用和 ClientSpaceTransition / Loading DAG。初始化通知校验会话并只消费一次，重复 LoginRsp 不重建本人。

Gate 只在 LoginRsp 成功发出后放行指定会话的世界初始化，初始化成功发出后才开放普通客户端输入及输出。
Game 的普通客户端输出、属性和 AOI 通知同样检查会话 Ready；无登录阶段消息缓存，也不等待客户端就绪 ACK。
内部 ServerRpcPayload v4 携带 ClientSessionId 和 DeliveryKind，旧会话输入、输出及迁移队列在转发／分发时丢弃；
普通 Server→Avatar RPC 不携带客户端会话，不受该检查影响，原无会话标识的 Avatar RPC 内部入口拒绝处理。
快照读取前按既有机制同步本人脏属性给其他已就绪观察者，不能通过直接清空脏标记替代同步。

普通断线只清除客户端连接映射，Gate 保留账号、AvatarId 和当前 Game 路由，迁移结束后继续维护该路由。
真正销毁 Real Avatar 时通知 OwnerGate 清除路由；删除迁移源 Ghost 或失败目标不清除现有路由。
迁移内部协议 v4 携带当前／最近会话及世界初始化状态，迁移中暂时拒绝新登录；普通空间请求仍拒绝当前空间。
当前聚焦正常会话接管，不新增初始化异常恢复；不实现自动重连、离线过期、跨 Gate 接管或节点重启恢复。

OnEnterSpace 的主线程顺序如下：

1. 标记本次逻辑入场尚未完成。
2. 保存旧空间及成员引用快照，从空间快照创建目标 SpaceEntity，立即更新 GameInstance.CurrentSpaceEntity。
3. 本人先离开旧空间、建立目标 Space 引用和成员关系，再应用 Owner 快照，随后通知成员加入。
4. 保留旧空间及其观察者，完整逻辑销毁延后到业务 Loading DAG；本人已移出旧成员表，保留原实例。
5. 从 RPC 的可见实体快照重新创建观察者并进入目标空间，即使 Guid 与旧空间相同也不复用旧对象。
6. 标记逻辑入场完成，通过 GameInstance.SpaceEntered 发布 ClientSpaceTransition，再通知 CurrentSpaceChanged。

ClientSpaceTransition 保存 OldSpace、NewSpace 的空间及成员引用快照，成员集合固定，实体对象仍代表实时逻辑状态。
PreviousSpaces 包含本人持有的全部旧空间；同一帧连续入场或同步回调重入时，最新流程仍能清理尚未销毁的所有旧对象。

空间在 RPC 中即已完成实体入场，后续 AOI 和 Patch 直接更新当前目标空间，不等待资源完成。
同步入场回调检查本人身份及生命周期；当前不维护入场序号或空间成员关系的代次计数。

## GameSystem 与空间表现

GameInstance 通过 AddGameSystem 注册系统，使用 GetGameSystem<T> 按具体类型取得系统。
GameSystem 公开可重写的 Initialize()、Update()、UnInitialize() 生命周期接口，统一由 GameInstance 驱动。
GameSystem.State 统一使用 GameSystemState：Created → Initializing → Running → Stopping → Stopped。
框架入口在调用派生初始化和清理钩子前切换状态，全部钩子正常返回后才进入 Running 或 Stopped；初始化中被清理不得重新进入 Running。
只有 Running 系统参与更新；子系统仅能在 Initializing 或 Running 状态注册，重复清理无效，清理异常保留 Stopping 并外抛。
SpaceSceneSystem 不再维护独立的停止标记。
系统按注册顺序 Initialize 和 Update，按逆序 UnInitialize；系统持有空间级资源，实体模型由各自 ClientModelComponent 持有。
ApplicationRoot 先处理网络输入，再执行 GameInstance.Update 推进系统，最后处理网络输出。
退出 Play 或应用时，ApplicationRoot.OnApplicationQuit 在 Unity 销毁资源根节点前统一清理；OnDestroy 使用同一入口兜底。
Application 不维护关闭或待返回登录标记，由业务保证调用流程；资源清理保持先实体和玩法、再摄像机及其他服务、最后数据和日志的顺序。
GameInstance 不维护退出、清理中或清理失败等保护状态，也不发布会话结束通知；logout 和清理调用顺序暂由业务保证。
UnInit 依次解除实体工厂容器、逆序清理系统、清理本人及空间、撤销事件并销毁根节点；异常直接外抛。
CameraModule 属于 Application 级模块，封装 Cinemachine Brain、通用镜头创建、切换、跟随、旋转缩放和瞬移重置。
ApplicationRoot.LateUpdate 统一驱动镜头输出；基础模块不依赖实体或游戏规则，具体镜头策略交给玩法 CameraSystem。
GameInstance 退出时先清理逻辑实体，再逆序释放系统；此时 UIModule、AssetModule 等基础服务仍有效。
Brain 完全由 CameraModule 创建、管理和销毁，输出相机不预挂 Brain；玩法释放后 ApplicationRoot 清理镜头并销毁 Brain。

GameSystem 下职责边界明确的常驻模块统称 GameSubsystem，统一继承框架基类。
子系统通过 AddGameSubsystem 挂载到唯一所属系统，通过 GetGameSubsystem<T> 在该系统内按具体类型取得。
GameSubsystem 提供 Initialize()、Update()、UnInitialize()，并保存 GameSystem 归属及其 GameInstance 入口。
挂载时初始化，GameSystem.Update 按注册顺序更新，GameSystem.UnInitialize 逆序清理；派生系统按依赖顺序调用 base。
GameSubsystem 依附所属 GameSystem，不在 GameInstance 中独立注册。

业务系统目录统一为 Demo.Client/GameplaySystems，每个系统有一个独立目录；通用 EntityUpdateSystem 位于 Foundation/Gameplay/Systems：

```text
GameplaySystems/
├─ Input/
│  └─ InputSystem.cs
├─ Camera/
│  ├─ CameraSystem.cs
│  ├─ CameraStackItem.cs
│  └─ PlayerFirstPersonCamera.cs
└─ Scene/
   ├─ SpaceSceneSystem.cs
   ├─ Streaming/
   │  └─ SpaceStaticSceneStreamingSubSystem.cs
   └─ Loading/
      ├─ SpaceLoadingSubSystem.cs
      ├─ LoadingInstance.cs
      ├─ LoadingInstance.Entities.cs
      ├─ LoadingGraph.cs
      └─ LoadingNode.cs
```

SpaceSceneSystem 通过 AddGameSubsystem 先注册 SpaceStaticSceneStreamingSubSystem，再注册依赖它的 SpaceLoadingSubSystem。
两者均为 GameSubsystem，分别通过 StaticSceneStreamingSubSystem 和 LoadingSubSystem 属性访问；清理时先停止 Loading，再释放 Streaming。
SpaceStaticSceneStreamingSubSystem 仅管理静态场景的流式加载策略；当前 Prepare 请求整张 Prefab，Load 等待资源并实例化，Show 激活，Release 释放。
后续分块、距离或优先级策略在子模块内部扩展，不将成员模型、Loading UI 或输入许可纳入静态场景模块。
SpaceSceneSystem 只保留空间级子系统和静态场景操作，不维护成员模型集合。
ClientModelComponent 只提供 LoadAsync(path)、LoadHandle、ModelHandle、Root、IsLoaded 和无参数 Release，不引用空间或坐标组件，不维护 ModelLoad 及双请求状态对象。
IsLoaded 表示当前有已实例化并挂接到实体 Root 的可用模型；发起新请求时保留旧模型及其可用状态，释放模型后为 false。
LoadHandle 是最新请求句柄，ModelHandle 是当前模型句柄；Loading 检查最新请求成功、IsLoaded 为 true 且两个句柄引用一致后，才认为最新模型就绪。
LoadAsync 返回组件持有的 AssetLoadHandle，内部先完成模型实例替换，再执行调用方 RegisterCompleted 注册的回调；模型初始状态由组件完成回调决定。
模型根节点默认启用，Prefab 保留自身初始状态；Loading 不控制成员模型显隐。
新模型实例化成功后才销毁上一次模型并释放资源；再次加载会取消尚未完成的旧请求，失败保留旧模型。调用方不能释放被已加载模型使用的句柄。
每个非 Space 实体只装配一个 ModelCmpt，由该组件维护唯一当前模型及句柄；Loading 不维护额外模型或请求集合。
BasicInfo 只计算并提供当前 PrefabPath，不发起模型加载；Loading 等上层流程读取该路径后直接调用 ModelCmpt.LoadAsync。
LoadingInstance.Entities.cs 检查 ModelCmpt.LoadHandle 成功并与当前 ModelHandle 一致，确认模型可用后汇总就绪，同时订阅 AOI 新增成员；Loading 不查角色配置表，也不持有模型资源所有权。
坐标同步由 ClientAvatarTransformComponent 在初始化、本地 setter 和完整属性包应用后更新实体 Root；不依赖模型加载，也不由场景系统逐帧扫描。
模型组件 PreUnInitialize 使回调失效并释放模型及句柄；纯客户端组件不增加实体生命周期阶段。

DemoGameInstance 依次注册 InputSystem、CameraSystem、SpaceSceneSystem、EntityUpdateSystem；镜头系统只管理通用模式栈；空间切图子系统在旧模型清理前调用 Clear 停止镜头并释放目标。
空间系统的 SpaceLoadingSubSystem 订阅 SpaceEntered，立即中断旧资源加载，保存最新 pending 并持续限制输入，
在子系统 Update 中为最新完整逻辑入场创建业务 LoadingInstance，推进 DAG 并更新 UI 进度。被跳过的空间交给最新实例统一清理。
切图子系统管理 Loading UI、输入 source、ActiveLoading 和 LoadedSpaceEntity；系统不回写 CurrentSpaceEntity。
LoadedSpaceEntity 仅记录本系统已呈现的空间，不可作为游戏逻辑的当前空间来源。

LoadingInstance 位于 Demo.Client/GameplaySystems/Scene/Loading，代表一次完整切图，直接保存旧新空间、旧新成员和全部待清理旧空间。
SpaceLoadingSubSystem 是跨多次切图持有的 GameSubsystem；LoadingInstance 是它持有的单次流程对象，LoadingGraph 和 LoadingNode 是该流程的组成部分。
状态为 Created、Running、Completed、Interrupted；其 LoadingGraph 及 LoadingNode 也只属于业务层。
成员表现加载和连续切图检查后，业务 PrepareSpaceCamera 节点创建 PlayerFirstPersonCamera，构造参数为本人 Root.transform，并调用 CameraSystem.Push(item, BlendParam.Cut)。
该节点开始时压栈一次，随后关闭 Loading 和恢复输入；本帧 LateUpdate 在渲染前写入输出，无需轮询就绪标记，中断时调用 Clear。
CameraSystem 通过 CameraStackItem 栈通知模式初始化、激活、停用、更新及清理，不依赖空间或实体，也不订阅业务事件或创建默认模式。
Push / Pop 接收 BlendParam：Cut 不使用时长，Linear、EaseInOut、EaseIn、EaseOut 指定有限的正数 Duration（秒）。
只有栈顶消费输入；出栈镜头保留到过渡完成，Clear 立即清空栈并冻结输出。切图业务负责清栈与重新压入玩家模式。
空间切图子系统负责响应入场和当前空间变化；镜头目标、压栈及清栈时机由上层业务决定，玩家模式按 InputSystem.CanReadInput 消费输入。
节点通过 DependsOn 声明依赖，启动前用 Kahn 算法生成拓扑顺序，拒绝环、跨图依赖和重复节点名。
每个节点的开始动作只执行一次；异步节点在完成条件满足后推进后继，同一时刻可以有多个成员资源请求等待完成。

_BuildGraph 先按业务阶段声明节点，再集中声明主干依赖；成员并发节点及汇合关系由 _BuildEntityLoadingStage 构建。
按创建 Loading 时的当前成员分别建立加载节点，各节点在 OnPrepare 发起自身模型加载，正式执行时检查自身就绪；汇合节点只检查所有当前成员是否就绪。
Loading 启动后的新增成员由 EntityAdded 直接调用 LoadEntity 发起加载，模型初始状态统一由模型组件处理。
每个节点通过 LoadingStage 标记所属业务阶段，未标记的自定义节点归入 Unspecified。

### Loading 计时数据

Graph.Statistics 返回 LoadingGraphStatistics，可在加载中读取，也可保留引用在完成或中断后查看；默认不写日志。

| 范围 | 数据入口 | 计时含义 |
| --- | --- | --- |
| 整图 | Statistics.Total | 图开始到正常完成，或中断钩子全部返回 |
| 拓扑编译 | Statistics.Compilation | 依赖校验和拓扑排序 |
| 准备阶段 | Statistics.Preparation | 所有 OnPrepare 的调用过程 |
| 执行阶段 | Statistics.Execution | 首次 Tick 到图执行结束，包含跨帧及异步等待 |
| 中断清理 | Statistics.Interruption | 所有 OnInterrupt 的调用过程 |
| 业务阶段 | Statistics.Stages[LoadingStage] | 该阶段第一个节点正式开始到最后一个节点完成 |
| 单节点 | Statistics.Nodes / node.Statistics | Prepare、Execution、Interruption 三段时间 |

业务阶段包括 OpenLoading、DestroyOldEntities、DestroyOldSpaces、LoadScene、LoadEntities 和 FinishLoading。
并行节点的阶段耗时取实际时间跨度，不累计节点耗时；节点 Duration 指正式执行到完成条件满足，包含异步等待，不包含依赖等待。
Preparation 只统计准备钩子的调用时间，提前请求的 IO 可以与其他阶段重叠；整图耗时独立测量，不由各阶段相加得到。
LoadingTiming 提供 StartedAtUtc、EndedAtUtc 和 Duration；时间戳用 UTC 展示，耗时用 Stopwatch 单调时钟计算。
未开始的时间戳为空，进行中的 Duration 持续增长；中断时统一结束执行计时，再开始清理计时，未执行节点不会伪造执行时间。
Completed 表示正常完成；节点 Interrupted 表示收到中断钩子，已经完成的节点仍保留自己的完成时间及 Completed 标记。

```csharp
var statistics = loading.Graph.Statistics;
TimeSpan totalDuration = statistics.Total.Duration;
TimeSpan modelsDuration = statistics.Stages[LoadingStage.LoadEntities].Duration;
IReadOnlyList<LoadingNodeStatistics> nodes = statistics.Nodes;
```

LoadingNode 提供 OnPrepare 和 OnInterrupt 两个钩子，Graph.Add 通过 onPrepare / onInterrupt 参数指定节点行为。
OnPrepare 在图开始正式调度前按节点声明顺序调用一次，不等待任何依赖，适合提前发起异步 IO。
场景和成员节点在准备阶段仅请求 Prefab；正式执行时才等待已请求资源并实例化，旧实体销毁和场景依赖仍严格生效。
图被中断后停止普通节点，按正向拓扑顺序调用所有节点的 OnInterrupt，包括未准备、未执行以及已完成的节点，每个钩子只执行一次。
旧成员及旧空间节点在中断钩子中完成必须执行的销毁，先成员后空间；资源节点释放准备阶段持有的句柄。
如果中断发生于正在执行的准备或节点回调，先立即停止后续调度，再等该回调退栈后执行中断钩子，避免重入实体生命周期。

```mermaid
flowchart TD
    A[打开 Loading 并限制输入] --> B[销毁旧成员的表现和逻辑]
    B --> C[销毁旧空间的表现和逻辑]
    C --> D[加载新空间场景]
    D --> E[加载成员 1 表现]
    D --> F[加载成员 N 表现]
    E --> G[等待当前全部成员就绪]
    F --> G
    G --> H[检查连续切图]
    H --> I[呈现新空间、关闭 Loading、归还控制权]
```

旧成员及旧空间依次通过既有 UnInitializeEntity 完成六阶段清理，不额外细分实体生命周期。
本人属于新旧成员快照，始终保留同一逻辑 Avatar 实例；切图先隐藏旧模型，新模型成功实例化后才由模型组件替换并释放旧模型。
本阶段只处理成功或中断，不定义失败状态、自动重试和回滚；资源缺失或不变量错误仍作为异常报告。
资源完成回调执行前检查实例仍为当前加载；Interrupt 停止 DAG 并使旧回调失效，通过节点 OnInterrupt 完成旧逻辑实体销毁。
模型及其请求在实体生命周期中统一清理；Loading 停止调度和空间事件订阅，不重复释放组件持有的句柄。
PreviousSpaces 仍保留全部旧空间，覆盖尚未启动就被合并的 pending；对已经清理的实体重复清理无效。退出会话统一清理本人持有的空间。
底层无法取消的 IO 自然结束，不再操作实体、视图或输入许可。
有效性条件包括系统身份、本人身份、最新逻辑空间引用以及逻辑入场是否完整。
SpaceStaticSceneStreamingSubSystem 为目标空间创建 StaticScene 节点，挂在 Space.Root 下，准备期间保持不激活。
静态场景子模块只保存场景对象及资源句柄；各实体 ModelCmpt 保存自己的模型及句柄，模型在 Entity.Root/Model 下。
本人跨空间复用时，组件在新加载完成前保留旧模型；下一次加载由组件接管未完成请求，旧 DAG 不取消请求或按空间释放模型。
场景和初始成员在 OnPrepare 同时请求资源；成员资源完成后组件生成模型并设置初始状态，正式成员阶段仍依赖场景就绪，期间 AOI 新成员也请求资源并加入就绪检查。
移出的成员通过实体生命周期取消加载并清理模型。
模型加载完成先保持隐藏，最终节点检查当前目标和全部成员就绪后呈现；Show/Close 回调返回后再次检查，才允许交还控制权。
完成后的静态场景由流式子系统持有，成员模型由各自组件持有，下一次 DAG 或实体生命周期负责释放。
Avatar 模型跟随逻辑 Transform，Npc 暂无坐标属性。
Demo Avatar 的 ClientAvatarBasicInfoComponent 按 CharacterID 查询并提供 CharacterData.PrefabPath。
Demo Npc 装配不参与属性树的 ClientNpcBasicInfoComponent，当前提供 Merchant 配置的路径；两者只提供 PrefabPath，由 Loading 发起模型加载。

Demo 本人类型装配与普通 Avatar 相同的 BasicInfo 逻辑组件，并继承基础实体自动装配的模型组件。
本人另外装配纯客户端 ClientPlayerAvatarMovementComponent，消费 InputSystem 暴露的 Move 等动作；应用输入许可和鼠标捕获由 InputModule 统一管理。
CameraSystem.Update 先通知栈顶 PlayerFirstPersonCamera，通过 InputSystem 读取鼠标和滚轮，处理镜头控制角、缩放及鼠标捕获。
EntityUpdateSystem 在输入、镜头和场景系统之后驱动 ClientEntity.Update：本人实体再推进 Movement，观察者实体推进 Transform 插值。本人移动读取已更新的镜头控制 Yaw，定义 WASD 的水平前后左右，只处理位移和角色朝向。
MouseSensitivity / StickLookSpeed / ZoomSensitivity 归 PlayerFirstPersonCamera 持有；模式在输入禁用、被覆盖、切图及清理时释放鼠标捕获。
角色始终朝向实际移动方向，停止时保留最后朝向；不读取上一帧输出相机方向，避免阻尼输出反向参与本帧移动形成延迟反馈。
镜头俯仰不影响水平移动，斜向不加速，摇杆保留模拟幅度；保持高度、不处理碰撞，沿用 AvatarMovement 协议上报姿态。
玩家模式按住鼠标右键通过相对位移调用 RotateCamera，左右调整轨道 Yaw，上下调整 Pitch；俯仰限制为 -20°～80°。
滚轮通过 InputSystem 的 Scroll 动作查询，向前拉近、向后拉远，无需按住右键；ZoomCamera 将距离限制在 2～15，初始距离为 10。
鼠标与滚轮输入均不乘 deltaTime；本帧镜头输入先于移动计算，俯仰和缩放不影响水平移动方向、速度和高度。
右摇杆通过 StickLook 动作控制视角，按每秒角速度乘 deltaTime，不要求按住鼠标右键。
CameraRig 使用 CinemachineOrbitalFollow 的球形轨道，直接设置水平／垂直轴和半径，关闭自动回中，不接入 Cinemachine 的设备输入控制器。
主动绕转由轨道组件提供 RotationDampingBypass 补偿，目标移动仍保留阻尼；不通过逐帧改写 CinemachineFollow.FollowOffset 模拟轨道。
本人镜头另外将 RotationDamping 设为 0，观察目标即时回到构图位置；只保留位置跟随阻尼，避免观察层再次产生屏幕滞后。
镜头使用世界偏移，不跟随角色朝向旋转，避免侧移或后退时角色转身改变下一帧的移动基准；每次入场以恢复后的角色朝向初始化镜头 Yaw。
使用相对鼠标位移避免屏幕指针与旋转镜头相互驱动；鼠标静止时不继续旋转镜头。
右键旋转镜头期间由 InputModule 锁定并隐藏指针，松开右键、按 Escape、禁用输入、失焦、切图及退出时恢复指针；恢复后需重新按下右键。
MovementCmpt 不参与属性树，不修改服务器映射的 Position / Rotation；保留独立的本地姿态，在 SpaceEntered 通知中从恢复后的 Root 重新开始。
Movement 不检查入场序号或场景加载状态，移动由 InputSystem 的输入许可控制。
输入许可关闭或窗口失焦时停止控制；切图完成且模型就绪后才恢复移动。Demo 层只提供动作查询，不再暴露 GetKey、GetKeyDown 或按物理按键注册回调。
Avatar BasicInfo 的同步属性仅包含广播的 Name、CharacterID，暂按初始化后固定处理；新角色默认 Warrior，名字缺省时使用 Player- 加 Guid 前六位。
MainPanel 显示或更换本人对象时读取名字，并按 CharacterData.IconPath 异步加载左上角头像；普通属性同步和 RPC 不重新加载头像。
MainPanel 在 Logout 左侧提供 Map 按钮，按 SpaceNo 排序列出 SpaceData 中全部编号和名称，标记并禁用当前空间。
客户端传送统一调用 SpaceLoadingSubSystem.Teleport(spaceNo)，只有当前空间表现就绪且允许操作时才能发起，禁止重复请求和传送到当前 SpaceNo。
入口发送 RequestTeleport RPC 后立即锁定玩家输入；服务端通过既有空间分配和 Teleport 流程处理请求。
等待期间不启动 Loading；服务器入场 RPC 完成逻辑切图后由 SpaceEntered 驱动既有 DAG，沿用同一个输入锁，表现就绪后交还控制权。
NotifySpaceEnterFailed 通过本人 SpaceEnterFailed 通知等待入口解除锁并由 MainPanel 显示原因；退出清理也解除等待订阅与输入锁。
SpaceSceneSystem 按 SpaceNo 读取 SpaceData.ScenePrefabPath，异步加载指定的地图 Prefab，并使用 DemoLoadingView。
当前 1001 MainCity 使用 Scene1001_01/Scene1001_01.prefab，1002 Arena 使用 Scene1002_01/Scene1002_01.prefab；不再存在 SpaceNo 1 / 2 的硬编码映射。
系统显式控制自己的输入 source，并在连续切图期间复用 Loading 视图。
仅当前有效实例完成后关闭视图并解除输入限制，过期实例不能恢复输入或覆盖新目标的表现状态。
界面不驱动空间生命周期，也没有 Loading 过程事件。DAG 只在主线程推进，资源异步加载，不引入多线程或框架级调度器。

## IL2CPP 与反射

GameInstance 入口使用显式工厂，不通过反射查找或创建 DemoGameInstance；其构造函数对编译器可见。
实体注册单独扫描已注册业务程序集，登录和可见实体工厂使用 Activator.CreateInstance，相关业务实体使用 Preserve 保留类型和默认构造函数。

Demo.Client 的 AlwaysLinkAssembly 标记确保程序集参与链接分析，不代表保留全部成员。GM 系统仍扫描注册程序集中的命令；当前 GameInstance 中的两个命令已添加 Preserve。后续新增仅通过反射调用的方法，也需要 Preserve 或 link.xml。

## 验证

Unity Test Runner 的 EditMode 下运行 Demo.Client.Tests.GameplayRegistrationTests，覆盖延迟创建、参数校验、重复注册、会话重置和 Demo 启动回调阶段。

这些测试不替代 iOS 的 IL2CPP 构建和真机启动验证。
