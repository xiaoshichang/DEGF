# 客户端启动注册

Demo.Client 引用 DE.Client.Foundation，通过 ApplicationRoot.RegisterGameplay 注册业务程序集和 GameInstance 工厂。框架不引用 Demo 类型。

## 启动顺序

1. SubsystemRegistration：ApplicationRoot 清空业务入口及实体类型注册，支持关闭 Domain Reload 后重复进入 Play Mode。
2. BeforeSceneLoad：DemoBootstrap 注册 typeof(DemoGameInstance).Assembly 和 () => new DemoGameInstance()。此时只保存工厂，不创建或初始化实例。
3. ApplicationRoot.Awake：确认注册完成，收集框架和业务程序集，初始化配置表运行时、资源、UI、网络；扫描业务实体后初始化鉴权和 GM，最后创建 GameInstance 并执行 Init。

DemoBootstrap 不需要挂在 GameObject 上。场景保留 ApplicationRoot 组件，不再配置 AssemblyNameList。

当前支持注册一个业务程序集和一个 GameInstance 工厂。参数不能为空，同一运行会话中重复注册会报错；未注册或工厂返回 null 也会明确报错。

ApplicationRoot 用 ExcelDataProvider 初始化 DataRuntime。Data Root 在 Inspector 配置，默认 `../../../Data/Excel`，
相对 Application.dataPath 解析，也可指定绝对路径；退出时先结束实体、GameplaySystem 和其他服务，再关闭配置表运行时。
SpaceData.ScenePrefabPath 是相对 Assets、包含 `.prefab` 扩展名的逻辑资源路径。

实体类型由 ClientEntityFactory 在鉴权初始化前从业务程序集发现，不再由 DemoGameInstance 手动注册。
DemoServerAvatarEntity 映射到普通 DemoClientAvatarEntity；本人 DemoClientPlayerAvatarEntity 单独继承 ClientPlayerAvatarEntity。
普通 Avatar 从 ClientAvatarEntity 的非本人分支发现，本人从 ClientPlayerAvatarEntity 发现；无业务类型时回退到各自框架类型，多个根分支直接报错。
Space 使用 DemoServerSpaceEntity / DemoClientSpaceEntity 对应；工厂将客户端类名中的 Client 替换为 Server，PlayerAvatar 分支不参与观察者映射。
反射发现的实体必须有公共无参构造函数；类型名映射冲突会在启动时报错。会话重置和鉴权清理会恢复框架默认类型。

## GameObject 层级

GameInstance.Init 创建持久化的 Root（名称为 GameInstance），其下创建 EntityRoot 容器。
所有 ClientEntity.Root 都直接挂在 EntityRoot 下，实体类型和空间归属不改变这一平铺关系：

```text
GameInstance
└─ EntityRoot
   ├─ [DemoClientPlayerAvatarEntity][Guid]
   ├─ [DemoClientSpaceEntity][Guid]
   │  └─ Presentation
   │     └─ 地图对象
   ├─ [DemoClientAvatarEntity][Guid]
   └─ [DemoClientNpcEntity][Guid]
```

实体类型在鉴权初始化前扫描；GameInstance.Init 创建 EntityRoot 后，将其 Transform 传入 ClientEntityFactory.Initialize。
本人和观察者均通过工厂创建。ClientEntity.InitializeEntity 接收容器，在 PreInitialize 前创建自己的根节点并挂到容器下，
身份和快照恢复后、Initialize 前统一刷新名称为 `[实体实际类型名][Guid]`。
根节点在六阶段实体生命周期中保留，完整 PostUnInitialize 返回后停用并销毁；重复清理无效。
实体必须在工厂绑定容器后创建。GameInstance 不登记或维护根节点所属实体集合，实体持有者负责结束其生命周期。
退出时先解除工厂的容器引用，再清理本人及逻辑空间、GameplaySystem、GameInstance.Root。
Space.Entities 只表示逻辑成员关系，Avatar 根节点不会被挂到 Space 根节点下。

## 客户端空间入场

ClientAvatarTransformComponent 只处理空间坐标属性。ClientAvatarSpaceComponent 保存 SpaceId、SpaceNo 和 Space 引用，
通过 EnterSpace / LeaveSpace 建立或解除空间成员关系。
ClientPlayerAvatarEntity 直接接收入场、AOI 和属性 Patch RPC；不再存在 ClientSpaceManager 或 SpaceLoadingComponent。
Entity 表示服务器映射的逻辑状态，并提供用于组织层级的 Root；加载实例、业务表现、UI 和资源句柄由 GameplaySystem 管理。

GameInstance 持有 PlayerAvatar 和 CurrentSpaceEntity。AuthSystem 创建本人并交给 GameInstance 管理，账号信息仅按 AvatarId 读取该引用。
CurrentSpaceEntity 始终表示最新逻辑空间：入场 RPC 创建空间后立即更新，加载期间也不会变为 null 或退回旧空间。
本人 SpaceCmpt.Space 随入场建立关系；退出或重新登录时先撤销本人及当前空间引用，再清理本人和所持逻辑空间。

OnEnterSpace 的主线程顺序如下：

1. 推进本人的逻辑入场代次，使旧代次的表现回调立即失效，并标记本次逻辑构建尚未完成。
2. 从空间快照创建目标 SpaceEntity，立即更新 GameInstance.CurrentSpaceEntity。
3. 本人先离开旧空间、建立目标 Space 引用和成员关系，再应用 Owner 快照，随后通知成员加入。
4. 销毁全部旧空间及其观察者实体；本人已移出旧成员表，保留原实例，CurrentSpaceEntity 始终指向新空间。
5. 从 RPC 的可见实体快照重新创建观察者并进入目标空间，即使 Guid 与旧空间相同也不复用旧对象。
6. 标记逻辑入场完成，触发 GameInstance.CurrentSpaceChanged；GameplaySystem 此后才能开始表现工作。

空间在 RPC 中即已完成实体入场，后续 AOI 和 Patch 直接更新当前目标空间，不等待资源完成。
同步入场回调均检查代次及本人身份；同步回调重入触发更晚入场时，旧流程不得继续修改空间关系。
空间成员关系本身也使用独立代次，防止离场回调重入后旧 EnterSpace 将本人重新挂回过期空间。

## GameplaySystem 与空间表现

GameInstance 通过 AddGameplaySystem 注册系统，使用 GetGameplaySystem<T> 按具体类型取得系统。
GameplaySystem 公开可重写的 Initialize()、Update()、UnInitialize() 生命周期接口，统一由 GameInstance 驱动。
系统按注册顺序 Initialize 和 Update，按逆序 UnInitialize；系统直接持有资源，Entity 仅提供逻辑状态及组织层级 Root。
ApplicationRoot 先处理网络输入，再执行 GameInstance.Update 推进系统，最后处理网络输出。
GameInstance 退出时先清理逻辑实体，再逆序释放系统；此时 UIManager、AssetManager 等基础服务仍有效。

DemoGameInstance 注册 DemoSpaceGameplaySystem。系统在 CurrentSpaceChanged 后撤销旧加载和表现，
Update 中读取最新且已构建完成的逻辑空间，同一帧多次入场会合并为最新目标；系统不回写 CurrentSpaceEntity。
PresentedSpaceEntity 仅记录本系统已呈现的空间，不可作为游戏逻辑的当前空间来源。

LoadingInstance 位于框架 Framework/Loading，提供 LoadAssetAsync、InstantiatePrefab、Complete、Interrupt，
状态为 Created、Running、Completed、Interrupted。实例不引用空间实体或切图组件，通过系统提供的有效性条件判断能否继续。
本阶段只处理成功或中断，不定义失败状态、自动重试和回滚；资源缺失或不变量错误仍作为异常报告。
资源完成回调执行前检查实例仍为当前加载；Interrupt 立即清理资源句柄和表现根节点，底层无法取消的 IO 自然结束，不再调用业务。
有效性条件包括系统身份、本人身份、最新逻辑空间引用、入场代次以及逻辑入场是否完整。
Demo 的加载根节点命名为 Presentation，挂在目标 Space.Root 下，准备期间保持不激活；空间清理时立即停用整棵实体根节点。
Complete 只完成和激活表现，不修改逻辑状态；完成后的实例及资源继续由 DemoSpaceGameplaySystem 持有，到目标变化或系统清理时释放。

Demo 本人类型只装配与普通 Avatar 相同的 BasicInfo 逻辑组件。
DemoSpaceGameplaySystem 按 SpaceNo 读取 SpaceData.ScenePrefabPath，异步加载指定的地图 Prefab，并使用 DemoLoadingView。
当前 1001 MainCity 使用 City.prefab，1002 Arena 复用 Outskirts.prefab；不再存在 SpaceNo 1 / 2 的硬编码映射。
系统显式控制自己的输入 source，并在连续切图期间复用 Loading 视图。
仅当前有效实例完成后关闭视图并解除输入限制，过期实例不能恢复输入或覆盖新目标的表现状态。
界面不驱动空间生命周期，也没有 Loading 过程事件。基础版使用资源完成回调，不引入多线程或通用 DAG 调度器。

## IL2CPP 与反射

GameInstance 入口使用显式工厂，不通过反射查找或创建 DemoGameInstance；其构造函数对编译器可见。
实体注册单独扫描已注册业务程序集，登录和可见实体工厂使用 Activator.CreateInstance，相关业务实体使用 Preserve 保留类型和默认构造函数。

Demo.Client 的 AlwaysLinkAssembly 标记确保程序集参与链接分析，不代表保留全部成员。GM 系统仍扫描注册程序集中的命令；当前 GameInstance 中的两个命令已添加 Preserve。后续新增仅通过反射调用的方法，也需要 Preserve 或 link.xml。

## 验证

Unity Test Runner 的 EditMode 下运行 Demo.Client.Tests.GameplayRegistrationTests，覆盖延迟创建、参数校验、重复注册、会话重置和 Demo 启动回调阶段。

这些测试不替代 iOS 的 IL2CPP 构建和真机启动验证。
