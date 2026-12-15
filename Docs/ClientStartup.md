# 客户端启动注册

`Assets/Scenes/Runtime.unity` 通过 `ApplicationRoot` 启动客户端框架。未注册业务时可以直接初始化各模块和逻辑世界。

## 启动顺序

1. `SubsystemRegistration` 清空上次运行的工厂和实体映射，恢复框架类型。
2. 项目可在 `BeforeSceneLoad` 中调用 `ApplicationRoot.RegisterGameplay(assembly, factory)` 注册一次。
   业务程序集与工厂均须提供，重复注册会抛出异常。注册时不创建实例。
3. `ApplicationRoot.Awake` 初始化日志、程序集列表、配置表、资源、UI、输入和网络。
   鉴权初始化前只扫描已注册的业务程序集。GM 模块扫描框架及已注册的业务命令，然后初始化镜头和玩法实例。
4. 未注册时，`FrameworkGameInstance` 驱动 `EntityUpdateSystem`，在逻辑入场后释放旧空间。框架不预置登录、地图或角色表现。
   有注册时，工厂创建项目自己的 `GameInstance`。派生类在 `base.Init()` 后注册所需系统并订阅 `SpaceEntered`。
5. 退出登录时先清理当前实例及界面，再沿用同一工厂重建世界。应用模块在整个进程内复用。

实体按客户端类名中的 `Client` 替换为 `Server` 建立映射。`ClientPlayerAvatarEntity` 只代表本人，不参与观察者映射。
业务程序集未提供派生类型时，沿用框架 Avatar、PlayerAvatar、Npc 和 Space。反射创建的业务实体与命令需保留 IL2CPP 所需元数据。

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
   ├─ [ClientPlayerAvatarEntity][Guid]
   ├─ [ClientSpaceEntity][Guid]
   ├─ [ClientAvatarEntity][Guid]
   └─ [ClientNpcEntity][Guid]
```

实体类型在鉴权初始化前扫描；GameInstance.Init 创建 EntityRoot 后，将其 Transform 传入 ClientEntityFactory.Initialize。
本人和观察者均通过工厂创建。ClientEntity.InitializeEntity 接收容器，在 PreInitialize 前创建自己的根节点并挂到容器下，
身份和快照恢复后、Initialize 前统一刷新名称为 `[实体实际类型名][Guid]`。
根节点在六阶段实体生命周期中保留，完整 PostUnInitialize 返回后停用并销毁；重复清理无效。
实体必须在工厂绑定容器后创建。GameInstance 不登记或维护根节点所属实体集合，实体持有者负责结束其生命周期。
退出时先解除工厂的容器引用，再逆序清理系统、本人及逻辑空间，最后销毁 GameInstance.Root。
Space.Entities 只表示逻辑成员关系，Avatar 根节点不会被挂到 Space 根节点下。
成员 Prefab 位于各自 Entity.Root/Model 下；非 Space 实体的 ClientModelComponent 自行管理模型资源，静态场景由业务按需管理。

## 客户端空间入场

ClientAvatarTransformComponent 只处理空间坐标属性。ClientAvatarSpaceComponent 保存 SpaceId、SpaceNo 和 Space 引用，
通过 EnterSpace / LeaveSpace 建立或解除空间成员关系。
ClientPlayerAvatarEntity 直接接收入场、AOI 和属性 Patch RPC；不再存在 ClientSpaceManager 或 SpaceLoadingComponent。
Entity 的同步属性表示服务器映射的逻辑状态，并提供用于组织层级的 Root。
非 Space 实体在基础 PreInitialize 自动装配 ClientModelComponent，通过 ModelCmpt 访问；组件独立拥有本地模型资源和加载状态。
组件不标记 EntityComponent，ParticipatesInPropertyTree 显式为 false，不加入属性树协议；同步组件仍必须通过原有声明和挂载校验。
项目可在自己的玩法系统中管理场景和加载界面。

GameInstance 持有 PlayerAvatar 和 CurrentSpaceEntity。AuthModule 创建本人并交给 GameInstance 管理，账号信息仅按 AvatarId 读取该引用。
CurrentSpaceEntity 始终表示最新逻辑空间：入场 RPC 创建空间后立即更新，加载期间也不会变为 null 或退回旧空间。
本人 SpaceCmpt.Space 随入场建立关系；退出或重新登录时先撤销本人及当前空间引用，再清理本人和所持逻辑空间。

新的登录会话复用服务端 Avatar 时，保留原 Avatar、当前空间、成员表及 AOI 关系，不执行 Leave / Enter 或相关业务回调。
ServerAvatarSessionComponent 维护 Detached / Initializing / Ready、当前会话及最近接受的会话标识；旧断线不能解除新绑定。
Game 先发送创建／复用成功响应，让 Gate 按序发送 LoginRsp，再为新会话发送 InitializeClientWorld。
已有空间直接用 CreateClientWorldSnapshot 读取 Space、Owner 和当前可见实体；未入空间的 Avatar 才调用 EnterLoginSpace。
真实入场仍由 OnAfterEnterSpace 触发通知；首次会话使用 InitializeClientWorld，已就绪会话的后续切图继续使用 OnEnterSpace。
两种客户端通知共用快照应用和 ClientSpaceTransition，初始化通知校验会话并只消费一次，重复 LoginRsp 不重建本人。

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
4. 保留旧空间及其观察者，由本次入场的订阅者负责释放；本人已移出旧成员表，保留原实例。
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
系统按注册顺序 Initialize 和 Update，按逆序 UnInitialize；系统持有空间级资源，实体模型由各自 ClientModelComponent 持有。
ApplicationRoot 先处理网络输入，再执行 GameInstance.Update 推进系统，最后处理网络输出。
退出 Play 或应用时，ApplicationRoot.OnApplicationQuit 在 Unity 销毁资源根节点前统一清理；OnDestroy 使用同一入口兜底。
Application 不维护关闭或待返回登录标记，由业务保证调用流程；资源清理保持先实体和玩法、再摄像机及其他服务、最后数据和日志的顺序。
GameInstance 不维护退出、清理中或清理失败等保护状态，也不发布会话结束通知；logout 和清理调用顺序暂由业务保证。
UnInit 依次解除实体工厂容器、逆序清理系统、清理本人及空间、撤销事件并销毁根节点；异常直接外抛。
CameraModule 属于 Application 级模块，封装 Cinemachine Brain、通用镜头创建、切换、跟随、旋转缩放和瞬移重置。
ApplicationRoot.LateUpdate 统一驱动镜头输出；基础模块不依赖实体或游戏规则，具体镜头策略交给玩法 CameraSystem。
Brain 完全由 CameraModule 创建、管理和销毁，输出相机不预挂 Brain；玩法释放后 ApplicationRoot 清理镜头并销毁 Brain。

GameSystem 下职责边界明确的常驻模块统称 GameSubsystem，统一继承框架基类。
子系统通过 AddGameSubsystem 挂载到唯一所属系统，通过 GetGameSubsystem<T> 在该系统内按具体类型取得。
GameSubsystem 提供 Initialize()、Update()、UnInitialize()，并保存 GameSystem 归属及其 GameInstance 入口。
挂载时初始化，GameSystem.Update 按注册顺序更新，GameSystem.UnInitialize 逆序清理；派生系统按依赖顺序调用 base。
GameSubsystem 依附所属 GameSystem，不在 GameInstance 中独立注册。


自定义实例需要遍历 `ClientSpaceTransition.PreviousSpaces`，在旧空间不再使用时调用
`transition.PlayerAvatar.DestroyRetiredSpace(previous.Space)`。该入口清理旧空间及其成员，保留已进入新空间的本人实例。
