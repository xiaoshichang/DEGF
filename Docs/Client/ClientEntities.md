# 客户端实体和空间切换

公共实体契约由 `Client/Shared/DEFramework/Scripts` 实现。下文的 Demo 类型和场景加载流程属于 MMO。
MOBA 用框架实体管理房间和成员，局内由 [ClientBattle](../MobaDemo.md#客户端逻辑帧与表现插值) 驱动固定步长模拟和表现插值，不注册 `EntityUpdateSystem`。

- Avatar 分为 `ServerAvatar`、`ClientAvatar`，Npc 分为 `ServerNpcEntity`、`ClientNpcEntity`。同一角色的双端 Avatar 通过属性同步和 RPC 通信。
  通用 `ClientAvatar` 持有空间关系，`ClientPlayerAvatar` 追加本人会话和入场流程，`ClientSpace` 管理成员。
  [属性补丁入口](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Entities/Avatar/ClientPlayerAvatar.Properties.cs)按 Guid 查找目标。
  本人直接应用 Owner 补丁，无需当前空间。当前 Space 及其他成员使用 Observer 权限，离场后找不到的目标会被忽略。
  MOBA 业务类型 `ClientMOBAAvatar`、`ClientMOBAPlayerAvatar` 和 `ClientMOBASpace` 分别直接继承上述基类，管理局外成员与房间。
  MMO 的 `ClientMMOAvatar` 和 `ClientMMOPlayerAvatar` 分别继承
  `ClientAvatarWithMovement` 和 `ClientPlayerAvatarWithMovement`，两者都装配 `TransformCmpt`，只有观察者执行移动插值。
  `ClientMMOSpace` 继承 `ClientSpaceWithMovement`，按空间 ID 过滤姿态消息，将纠正应用到本人，将广播应用到其他 MMO Avatar。
  服务器从业务程序集反射发现服务端实体；客户端在鉴权初始化前扫描已注册的业务程序集，不再由 GameInstance 手动注册实体。
  客户端分别从 `ClientAvatar` 的非本人分支、`ClientPlayerAvatar` 分支发现业务类型；无业务类型时回退到各自框架类型。
  服务器类型名通过将客户端类名中的 `Client` 替换为 `Server` 建立对应，PlayerAvatar 分支不注册为观察者实体。
  Space 使用 `ServerMMOSpace`、`ClientMMOSpace` 对应；反射创建的客户端业务实体需添加 Preserve。
  客户端 Entity 的同步属性代表服务器映射的逻辑状态；Transform 处理坐标，Space 组件保存 SpaceId / SpaceNo / Space 引用。
  每个非 Space 实体在基础 PreInitialize 装配 ClientModelComponent；组件只负责异步加载、模型替换及资源释放，不引用 Space 或 Transform。
  LoadAsync 返回并通过 LoadHandle 公开 AssetLoadHandle，调用方用 RegisterCompleted 订阅结果；模型初始状态由组件加载完成回调决定，根节点默认启用。
  IsLoaded 表示当前有可用模型，连续加载期间保留旧模型的可用状态；ModelHandle 表示当前模型句柄，Loading 比较它与最新 LoadHandle 判断模型是否就绪。
  每个非 Space 实体只装配一个 ModelCmpt，由其维护唯一当前模型；不在 Loading 中维护另一份模型或句柄集合。
  Demo Avatar / Npc 的 BasicInfo 只计算并提供当前 PrefabPath，不发起模型加载；Loading 等上层流程读取路径并调用 ModelCmpt.LoadAsync。
  新模型实例化成功后才释放旧模型；再次加载会取消未完成的旧请求，失败保留旧模型，组件清理统一释放全部模型及句柄。
  模型组件是纯客户端组件，不标记 EntityComponent，ParticipatesInPropertyTree 显式为 false；同步组件仍保留严格声明和挂载校验。
  本人直接处理入场、实体出现与消失以及属性 RPC，不保留 ClientSpaceManager、SpaceLoadingComponent 或 Entity 持有的 Loading 资源。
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
