# 客户端程序集

Unity 工程位于 `Demo`，框架源码位于 `Demo/Assets/DEFramework/Scripts`。

| 程序集 | 职责 | 依赖方向 |
| --- | --- | --- |
| `DE.Client.Foundation` | 与游戏类型无关的核心功能：应用架构、资源、日志、网络、UI、Entity、鉴权、GM 和摄像机 | 依赖共享程序集和 Cinemachine，不依赖 Features 或 Demo |
| `DE.Client.Features` | 某一类游戏可以复用的功能，例如移动控制、特定类型的镜头策略 | 依赖 Foundation 和双端共享程序集 |
| `DE.Client.Editor` | 框架的 Unity 编辑器工具 | 依赖 Foundation，仅在 Editor 编译 |
| `Demo.Client` | Demo 业务逻辑及启动注册 | 依赖 Foundation、Features 和共享程序集 |
| `Demo.Editor` | Demo 几何体资源生成工具 | 仅依赖 Unity Editor 和 URP，不依赖游戏运行时 |

原 `DE.Client` 的实现已全部迁入 `DE.Client.Foundation`，并已移除空的 `NewBehaviourScript` 模板脚本。
原 `DE.Client` 程序集改名为 `DE.Client.Features`，当前仅保留程序集说明，后续按需添加可复用功能。

迁移保留现有类型命名空间和脚本 `.meta` GUID。程序集边界由目录下的 `.asmdef` 决定。
Foundation 保留原程序集 GUID，Features 沿用原 Client 的程序集 GUID；引用核心类型的程序集需要直接引用 Foundation。

Demo 通过 `ApplicationRoot.RegisterGameplay` 注册业务程序集和 `GameInstance` 工厂，Foundation 不引用 Demo 类型。
新增游戏类型相关的通用功能放入 Features，具体游戏业务放入对应游戏的程序集。

在 Unity 中刷新资源并重新生成 IDE 项目文件后，可构建 `Demo/Demo.sln`。
启动注册的回归验证位于 Unity Test Runner 的 EditMode 测试 `Demo.Client.Tests.GameplayRegistrationTests`。

## Login 接入

AuthSystem 默认向 `http://127.0.0.1:4100/api/auth` 提交带 GUID `requestID` 的鉴权请求。
唯一 Login 进程完成鉴权、固定 Account → Gate 路由和 Gate 会话预留，返回公开 KCP 地址、SessionId、conv 及一次性 admissionToken。
客户端携带 32 字节令牌执行 v2 握手，随后发送不含账号的 4 字节 v2 LoginReq；Gate 从预留中取得账号，继续既有 Avatar 登录及接管流程。
LoginUrl 可配置，客户端不再枚举 Gate 或访问 Gate 的 HTTP 鉴权端口。协议、超时和集群开放顺序见 [客户端启动注册](../Docs/ClientStartup.md)。

## Loading 与玩家输入

`UIManager.Loading.cs` 管理 Loading 实例。`LoadingLayer` 的排序为 350，位于 NotificationLayer（300）上方、ScreenTransferLayer（400）下方；
转场遮罩可以覆盖 Loading。每次打开的视图直接挂在 LoadingLayer 下，不增加 LoadingRoot 或 InputBlocker，不参与 Panel 栈。

`ShowLoading(LoadingRequest request)` 同步取得 Prefab 并创建实例，返回 `ILoadingView`。
请求包含 `ResourcePath` 和可选的 `object Args`；资源路径沿用 AssetManager 的逻辑路径，业务可为 Args 定义专用类型。
Prefab 的根节点必须有 RectTransform，且恰好有一个实现 ILoadingView 的 MonoBehaviour。

```csharp
// 先在此路径制作业务 Prefab，并在根节点挂载 LoadingViewBase 或业务派生视图。
var request = new LoadingRequest("Demo/Asb/UI/Loading/Loading.prefab");
ILoadingView view = UIManager.Instance.ShowLoading(request);
view.SetProgress(0.5f);
view.SetProgress(1.0f);
UIManager.Instance.CloseLoading(view);
```

`ILoadingView` 只定义 Show(args)、SetProgress(progress)、Hide()，没有 Loading 过程事件。
`LoadingViewBase` 提供可复写的默认实现：显示时重置进度，更新可选的 Slider 和百分比 Text，隐藏时停用节点。
自定义视图可覆写 Show 解析 Args，覆写 SetProgress 更新自己的文本、图片或动画；调用基类行为时使用对应的 base 方法。
进度限制在 0～1，到达 100% 不自动关闭。实例、资源句柄及退出时的清理由 UIManager 管理，业务统一通过 CloseLoading 结束实例。
多个视图可以同时打开，同一路径也可创建多个实例；不互斥、不排队、不自动替换，显示关系由业务保证。

玩家输入许可独立放在 `UIManager.PlayerInput.cs`，不与 Loading、转场或进度绑定。
`SetPlayerInputEnabled(uint source, bool enabled)` 的 source 为 0～63 的位索引，通常由业务层的 uint 枚举转换得到；
不同业务枚举需避免数值重叠，不使用 Flags 位值作为 source。
内部用一个 ulong 记录禁止输入的 source，默认全允许；任意一个 source 为 false 时 CanPlayerInput 为 false，
只有全部限制解除才恢复。重复设置同一 source 不累计次数，越界 source 抛出 ArgumentOutOfRangeException。

```csharp
// source 由业务枚举提供；一个业务来源只解除自己设置的限制。
uint source = 0;
UIManager.Instance.SetPlayerInputEnabled(source, false);
try
{
    // 业务组织加载、转场以及 Loading 的打开、进度更新和关闭。
}
finally
{
    UIManager.Instance.SetPlayerInputEnabled(source, true);
}
```

UIManager 在项目的 EventSystem 上安装 PlayerInputModule，并保留原 StandaloneInputModule 的输入配置；清理时恢复原来启用的模块。
Awake 阶段只记录旧模块，接管延后到 PlayerInputModule.Start，确保场景模块已完成 OnEnable 并缓存 EventSystem。
只有 EventSystem 已激活的旧模块才执行 DeactivateModule，清理时仅恢复实际由本次接管禁用的模块。
该模块约束触屏、鼠标和键盘／手柄导航，禁止输入时清理按下、拖动、悬停和选中状态，不补发点击或提交。
禁用期间的输入不排队，尚未抬起的触屏输入需先释放再接受新触摸。
输入许可由底层输入模块统一检查，业务消费经过筛选的输入，不在各个按钮、GM 命令或游戏逻辑中独立判断。
其他底层输入模块可订阅 PlayerInputEnabledChanged 清理持续输入状态。
UIManager 提供按键状态、鼠标位置、相对位移和滚轮增量查询，统一检查输入许可、UI 存活和窗口焦点。
一般业务通过 `PlayerInputGameSystem → UIManager → UnityEngine.Input` 查询输入，不直接读取引擎 Input。
PlayerInputGameSystem 位于 Demo.Client/GameSystems/PlayerInputGameSystem，提供 GetKey / GetKeyDown / GetKeyUp、
TryGetMousePosition / TryGetMouseDelta / TryGetMouseScrollDelta，
以及 RegisterKeyCallback(KeyCode, PlayerInputKeyState, Action)。Held 每帧触发，Down / Up 分别对应按下和松开帧。
注册返回 IDisposable，业务在清理时 Dispose 注销；系统退出时统一注销剩余回调。回调按注册顺序执行，新注册项下帧生效，注销和禁用立即生效。
禁用或失焦期间不分发回调，也不补发期间的按键事件；恢复后按实际设备状态查询，仍按住的键可继续触发 Held。
UnityEngine.Input 的直接查询不会被引擎停用，GM 原有的直接键盘读取保留原行为。网络、加载、UI 动画及已开始的业务流程继续运行。

Demo 本人的 MovementCmpt 为纯客户端组件，只处理 WASD 位移和角色朝向，不参与属性树，也不处理镜头输入或鼠标捕获。
CameraGameSystem.Update 通过 PlayerInputGameSystem 处理本帧右键拖动和滚轮缩放；DemoGameInstance 在系统更新后推进本人移动。
移动默认速度为每秒 5 单位，可通过 MovementCmpt.MoveSpeed 调整；使用镜头控制 Yaw 定义 W/S 前后、A/D 左右，Y 保持不变。
镜头输入先于移动执行，轨道和移动共用同一份本帧朝向。
不将上一帧输出相机的阻尼结果反馈给移动，避免转镜头时角色朝向落后一帧；镜头俯仰不参与水平移动。
镜头转动后移动方向随之改变；相反方向抵消，斜向归一化，镜头俯仰不改变移动速度。
角色朝向始终与本帧的实际移动方向一致，包括后退、侧移和斜向移动；不移动时保留最后朝向。
按住鼠标右键后锁定并隐藏指针，左右拖动调整 Yaw，上下拖动调整 Pitch；鼠标向上移动时视线抬高，松开右键或按 Escape 恢复指针。
俯仰角限制为 -20°～80°，水平角可连续环绕；镜头转角独立于角色朝向，角色在后续移动时按本帧镜头控制角转向。
CameraGameSystem.MouseSensitivity 控制每单位 Mouse X / Y 输入对应的角度，默认 3；相对鼠标位移不乘 deltaTime，静止鼠标不会因镜头变化而继续自转。
滚轮向前拉近、向后拉远，无需按住右键；CameraGameSystem.ZoomSensitivity 默认为每单位滚轮输入改变 2 个距离单位。
本人镜头初始距离为 10，最小 2、最大 15；缩放由 CameraRig 统一限制，不改变移动方向和高度。
锁定和相对位移同样经过 PlayerInputGameSystem / UIManager；禁用输入、失焦、切图或退出时释放指针，恢复后重新按下右键才开始转向。
移动只更新本人 Root 的本地表现姿态，不修改 TransformCmpt 的服务器同步属性，也不发送 RPC。其他客户端和服务器不会看到这次移动。
组件仅在当前空间加载完成且本人模型就绪后工作；切图暂停，每次入场重新采用恢复的 Root 姿态，不处理地形、碰撞或动画。

## 3D URP 与 Demo 资源

项目默认使用 3D 模式和 `Assets/Settings/Renderer3D.asset`，由现有 `UniversalRP.asset` 引用。
Runtime 场景使用透视相机和有阴影的方向光；新场景模板为 `Lit 3D (URP)`。
原有 Renderer2D 保留为可选 Renderer，项目不再依赖 2D Feature 包。

### 摄像机

底层采用 Cinemachine 3.1.8（最低 Unity 2022.3），依赖通过 Package Manager 解析。
`DE.Client.Foundation/Framework/Camera` 中的 CameraSystem 是 Application 级模块，生命周期由 ApplicationRoot 驱动。
ApplicationRoot 默认通过 Camera.main 获取输出相机；场景必须存在启用且标记为 MainCamera 的相机，原有 URP 和 AudioListener 继续由场景配置。
CameraSystem 在 GameInstance 前初始化，在玩法和实体清理后释放；镜头位于持久化的 CameraSystem 根节点下。
退出时 ApplicationRoot 在 OnApplicationQuit 提前执行统一清理，OnDestroy 作为兜底，同一实例不会重复或重入清理。
CameraRig 的归属与底层 Unity 组件存活分别检查；停用、解除目标和销毁可处理退出时已被 Unity 销毁的组件。
Brain 完全由 CameraSystem 创建、管理和销毁，输出相机不预挂 CinemachineBrain；初始化发现已有 Brain 时直接报错。
模块在 ApplicationRoot.LateUpdate 手动更新一次 Brain，晚于网络和游戏逻辑。

通用能力由 CameraSystem、CameraRig 和 CameraSettings 提供：

- CreateCamera / DestroyCamera 管理镜头；ActivateCamera 通过 Cinemachine 优先级和平滑混合切换，时长为 0 时重置镜头。
- CameraRig.SetTargets 分别设置跟随和观察目标，省略观察目标时观察跟随目标；SetPose 清除目标并设置固定机位。
- CameraSettings 配置视野角、位置及旋转阻尼、初始偏航／俯仰、距离和限制；Rotate / Zoom / SetFieldOfView 提供调整入口。
- 跟随使用 CinemachineOrbitalFollow 的球形轨道，观察使用 CinemachineRotationComposer；RotationDamping 分别控制水平和垂直旋转的平滑响应。
- Rotate 直接驱动轨道水平／垂直轴，Zoom 调整轨道半径，不挂载设备输入控制器，也不启用轴自动回中。
  原生轨道组件补偿主动绕转引起的观察角度变化，避免将鼠标绕转再次作为观察阻尼处理；目标移动仍保留跟随与观察阻尼。
- TargetOffset 在跟随位置中按世界坐标使用，在观察点中按目标本地坐标使用；默认 Y 轴偏移用于观察角色上半身。
- NotifyTargetWarped 用于同空间瞬移；SnapToTarget 清除旧混合和阻尼，在下一次 LateUpdate 更新输出，IsReady 用于等待镜头就绪。
- DeactivateCamera 停止控制并冻结当前画面；CameraRig.VirtualCamera 可供特殊玩法添加 Cinemachine 扩展。

通用模块不读取设备输入；后续鼠标、手柄等输入应通过统一输入入口并遵守 UIManager.CanPlayerInput，再调用镜头调整接口。
Demo 的 CameraGameSystem 位于独立业务目录，持有镜头输入灵敏度，处理旋转、缩放及鼠标捕获，并负责入场、退出与连续切图的目标交接。
输入不可用、本人或镜头未就绪、切图及退出时，由镜头系统释放鼠标捕获；Movement 仅依赖镜头提供的控制角计算移动方向。
本人镜头通过 RotatePlayerCamera 改变独立的轨道 Yaw / Pitch，通过 ZoomPlayerCamera 调整距离，并继续通过 RotationComposer 观察角色。
玩家镜头将 RotationDamping 设为 0，使观察目标即时回到构图位置；保留 PositionDamping 平滑跟随目标移动，避免观察层再次滞后追赶。
每次入场先按恢复后的角色朝向初始化镜头 Yaw，此后角色转身不会带动镜头。

该组合遵循 Cinemachine 3.1 的 [FreeLook 示例](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/FreeLookCameras.html)。
[ThirdPersonWithAimMode](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/ThirdPersonCameras.html) 演示另一种过肩瞄准方式：
旋转独立的瞄准目标，由 ThirdPersonFollow 同时控制位置和朝向，不能将两种方式的输入与朝向控制混用。
DemoGameInstance 依次注册 PlayerInputGameSystem、CameraGameSystem、SpaceSceneGameSystem，保证旧镜头在旧模型释放前解除绑定。
Loading DAG 在成员加载和连续切图检查后执行 PrepareSpaceCamera，绑定本人的实体 Root，并等待输出就绪后关闭 Loading、恢复输入。
本人 Root 跨空间保留，镜头不会绑定到会被重新创建的 Model；过期 DAG 的中断只能解除自身 ClientSpaceTransition 绑定的镜头。

`Assets/Demo/Asb` 下的资源按以下目录组织，Unity 中 1 单位对应 1 米，Y 向上、Z 为角色前方：

| 目录 | 内容 |
| --- | --- |
| `SceneItem` | 每个物件一个同名目录和 Prefab；`Common` 保存共享材质和网格。白盒场景仅复用 `WhiteboxCube`、`WhiteboxPlane` |
| `Scene` | `Scene1001_01/Scene1001_01.prefab`、`Scene1002_01/Scene1002_01.prefab`，每个场景区域一个目录 |
| `Character` | Warrior、Archer、Mage、Merchant 各占一个目录，分别包含自己的 Prefab、Controller、Animations、Materials、Meshes 和 Icon.png 头像 |

两张白盒地图均为 128 × 128 米，采用连续单块 Plane 地面与少量 Cube 占位，原点在地面中心，并提供 `SpawnPoint`。
城镇仅保留主路、广场、建筑体块与边界；野外仅保留道路、河流和桥、农田、森林体块、瀑布与猎人营地。
场景目录目前仅保存同名 Prefab 及其 meta，后续 NavMesh、流式加载后处理数据随区域扩展；物件的私有资源与 LOD 随物件目录扩展。
空间编号以 `Data/Excel/SpaceData.xlsx` 的 Id 为准，`ScenePrefabPath` 明确指定客户端静态场景 Prefab：

| SpaceNo | Name | ScenePrefabPath |
| --- | --- | --- |
| 1001 | MainCity | `Demo/Asb/Scene/Scene1001_01/Scene1001_01.prefab` |
| 1002 | Arena | `Demo/Asb/Scene/Scene1002_01/Scene1002_01.prefab` |

Arena 当前复用 Outskirts 静态地图。资源路径相对于 Assets，使用 `/` 并包含 `.prefab` 扩展名。
SpaceSceneGameSystem 按 SpaceNo 查表并异步加载 ScenePrefabPath；新增空间只需配置对应行，不再修改编号分支。
ApplicationRoot 负责初始化和关闭 DataRuntime；Inspector 中的 Data Root 默认为 `../../../Data/Excel`，相对 Application.dataPath 解析，
也支持绝对路径。独立客户端需部署配置表并设置对应目录，当前不会自动把仓库 Excel 打入客户端资源包。
Space 的表现资源以地图 Prefab 提供，不生成对应的 `.unity` 文件，也不使用 Unity SceneManager 管理空间切换。
SpaceSceneGameSystem 只管理空间切换和静态场景子模块；每个非 Space 实体自动装配 ClientModelComponent，独立持有自己的模型资源和加载状态。
GameSystem 基类统一维护 GameSystemState（Created / Initializing / Running / Stopping / Stopped），派生系统通过 State 读取生命周期状态。
GameInstance 仅更新 Running 系统，初始化和清理入口负责状态转换，派生系统不再保存额外的停止标记。
GameSystem 下边界明确的常驻模块统一称为 GameSubsystem，使用 AddGameSubsystem / GetGameSubsystem<T> 挂载和查询，
由所属系统驱动 Initialize / Update / UnInitialize，按注册顺序初始化和更新、逆序清理。
业务系统位于 Demo.Client/GameSystems，每个系统一个目录；SpaceSceneGameSystem 下包含主文件、Loading 和 Streaming 子目录。
SpaceLoadingSubSystem 和 SpaceStaticSceneStreamingSubSystem 均继承 GameSubsystem，由 SpaceSceneGameSystem 持有；前者管理切图流程、UI 和输入。
后者整张加载 ScenePrefabPath 指定的 Prefab，实例化到 Space.Root/StaticScene 下；后续流式策略在此模块扩展。
实体模型通过 ModelCmpt.LoadAsync(path) 异步加载，返回并通过 LoadHandle 公开 AssetLoadHandle；调用方使用 RegisterCompleted 订阅完成。
组件只管理加载、实例替换和资源释放，不引用 ClientSpaceEntity，不提供空间相关的 Prepare / Load / IsReady / Show / Release 重载。
Root 位于对应 Entity.Root/Model 下，IsLoaded 表示当前有已实例化并挂接的可用模型；连续加载时保留旧模型，IsLoaded 继续为 true，释放模型后为 false。
LoadHandle 表示最新请求，ModelHandle 表示当前模型所持有的资源句柄；最新模型就绪要求 IsLoaded 为 true 且两个句柄引用一致。
不再维护 ModelLoad 或 Prepared / Loading 等状态枚举。
新模型实例化成功后才销毁上一次模型并释放其资源，尚未完成的旧请求在再次加载时取消；加载失败保留旧模型。
新实例的初始状态由 ClientModelComponent._OnLoadCompleted 决定：模型根节点默认启用，Prefab 保留自身初始状态；组件清理统一释放模型和句柄。
每个非 Space Entity 只装配一个 ModelCmpt，并由该组件维护唯一当前模型；组件集合会拒绝重复装配同一组件类型。
加载句柄和模型的资源所有权均归组件；Loading 中断只使旧回调失效并停止调度，不直接释放模型或请求句柄。
旧图实体销毁通过 UnInitializeEntity 驱动组件清理；复用的本人实体由组件下一次加载接管请求，并在替换成功后释放旧模型。
ClientModelComponent 显式不参与属性树，不标记 EntityComponent；组件的本地状态不会写入同步协议。
Avatar 的 ClientAvatarBasicInfoComponent 按 CharacterID 计算 PrefabPath；Npc 的纯客户端 ClientNpcBasicInfoComponent 当前提供 Merchant 的 PrefabPath。
BasicInfo 只提供路径，不在生命周期中发起模型加载；Loading 等上层流程读取路径并直接调用 ModelCmpt.LoadAsync，不再定义模型加载接口。
LoadingInstance 位于 Demo.Client/GameSystems/SpaceSceneGameSystem/Loading，代表一次完整的切换空间流程，保存旧新空间及其全部成员的引用快照。
SpaceLoadingSubSystem 是常驻子系统，LoadingInstance 是其中的一次切图实例；LoadingInstance.Entities.cs 检查最新 LoadHandle 成功、模型可用且 ModelHandle 与其一致后判定就绪，不维护模型或句柄集合。
模型对象和资源归组件持有；本人切图时先隐藏旧模型，直到新模型加载成功再替换，旧空间清理不提前释放本人的模型。
RPC 先建立新逻辑并更新 CurrentSpaceEntity；旧空间和观察者的完整逻辑销毁由业务 DAG 执行，本人逻辑对象保留。
DAG 节点通过 DependsOn 声明依赖，Kahn 算法计算拓扑顺序；主线程执行节点，成员 Prefab 可以同时发起异步加载，不引入多线程。
_BuildGraph 将阶段声明与主干依赖分开，成员并行加载在独立方法中组织。
Graph.Statistics 保存整图、编译、准备、执行、中断清理和业务阶段的计时，以及所有节点的开始、结束和耗时。
计时使用 UTC 时间戳和 Stopwatch 耗时；并行阶段按实际时间跨度统计，中断清理单独记录，默认不自动打印日志。
节点 OnPrepare 在正式调度前无视依赖发起资源请求，正式执行仍等待依赖；OnInterrupt 按正向拓扑顺序覆盖所有节点且只执行一次。
旧成员、旧空间节点在 OnInterrupt 完成必要销毁，由实体生命周期清理成员模型和请求；场景资源节点释放自己持有的句柄。
流程为打开 Loading 并锁输入、清理旧成员、清理旧空间、加载新场景、加载全部新成员表现、检查连续切图、准备镜头、关闭 Loading 并解锁输入。
连续入场立即停止旧调度，由中断钩子完成必要清理；最新流程也持有完整旧空间快照，覆盖未启动的连续切图。过期回调失效，中途不归还控制权。
模型路径由各自 BasicInfo 组件提供并由 Loading 传入模型组件；没有模型路径及加载句柄的实体只保留逻辑 Root。
`Data/Excel/CharacterData.xlsx` 包含 CharacterID、PrefabPath、IconPath；1001～1004 分别对应 Warrior、Archer、Mage、Merchant。
Demo Avatar BasicInfo 的同步属性仅包含广播的 Name、CharacterID；新建角色默认 Warrior，名称为 Player- 加 Guid 的前六位，迁移恢复已有身份。
名字和角色编号暂按初始化后固定处理。MainPanel 在左上角显示本人的名字和配置头像，仅在显示或更换本人对象时读取，不监听身份属性变化。
ClientAvatarTransformComponent 在初始化、坐标 setter 和完整属性包应用后更新 Avatar Root；模型组件不依赖坐标组件。
当前 Npc 没有坐标属性，其模型使用默认坐标。
地图 Prefab 仅包含静态场景内容，相机和光照由客户端统一管理。
角色不预置在静态地图内，按需实例化。各角色以单个约 1.9 米高的胶囊同时表示头部与身体，不另设头部；胶囊正面有两个眼睛，顶部保留职业帽子。
球形双手与胶囊保持少量距离，无腿脚和手臂模型，武器随对应手部锚点放置。

角色之间不共用 Mesh、材质、动画或 Controller，也不引用 SceneItem 中的资源。
每个角色分别保存 Idle、Run、Hit（受击）、Jump、Death、Attack 六个动画；职业以头盔与剑盾、猎人帽与弓、法师帽与法杖、便帽与交易木锤区分。六种动作已适配悬浮球形手，Controller 与参数保持兼容。
动画统一绑定 `Visual/BodyPivot/LeftHandPivot`、`RightHandPivot`；双手和武器按同一手部枢轴运动，不再绑定腿脚。
Animator 的 `Speed` 大于 0.1 时跑步，小于 0.1 时待机；`Attack`、`Hit`、`Jump`、`Death` 为 Trigger。
死亡状态没有出口；重生时由业务显式重置 Animator。动画不驱动实体根位移，Jump 只抬升 Visual，实际移动和碰撞由业务控制。

现有编辑器菜单 `DEGF/Demo/Generate Geometry Assets` 属于旧版资源生成工具，会生成旧目录和完整四肢。
当前白盒 Prefab 直接作为资源维护，不使用该工具覆盖。

实体框架从 `DE.Client.Foundation/Entities/ClientEntity` 开始派生，组件从 `ClientEntityComponent` 派生。
客户端独立维护生命周期、组件集合和 EntitySerializer。
GameInstance.Root 下建立 EntityRoot，所有实体 Root 按 `[实体实际类型名][Guid]` 命名并平铺挂载，身份恢复后刷新名称。
ClientEntityFactory 初始化时接收 EntityRoot.transform，并在创建本人和观察者时传入实体；实体自行创建和销毁 Root，GameInstance 不维护根节点实体集合。
空间成员关系不改变实体根节点父级；地图表现由 GameSystem 挂在对应 Space.Root 下，资源仍由系统管理。
框架在鉴权初始化前反射扫描 `ApplicationRoot.RegisterGameplay` 注册的业务程序集，自动发现 Avatar、PlayerAvatar、Space 和 Npc。
`DemoClientAvatarEntity : ClientAvatarEntity` 对应 `DemoServerAvatarEntity`，用于观察者实体。
`DemoClientPlayerAvatarEntity : ClientPlayerAvatarEntity` 仅由登录流程创建本人，两个业务分支通过相同的 BasicInfo 组件属性复用协议。
Space 对应 `DemoClientSpaceEntity` / `DemoServerSpaceEntity`；本人直接处理逻辑入场，表现加载由 GameInstance 下的 GameSystem 负责。
普通 Avatar 与 PlayerAvatar 分别从 ClientAvatarEntity、ClientPlayerAvatarEntity 发现，普通分支排除本人类型；没有业务类型时回退到对应框架类型。
`ClientEntityFactory` 按客户端类名中的 `Client` → `Server` 建立服务器名称映射，排除 PlayerAvatar 分支。
Npc 使用 `DemoClientNpcEntity` / `DemoServerNpcEntity` 对应。
DemoGameInstance 不再手动注册实体，反射构造的业务类型使用 Preserve 保留；会话重置及鉴权清理时清空类型注册。
EntityPropertyAttribute、EntityComponentAttribute 和 EntityPropertyFlag 统一定义在 `DE.Share/Entities`，双端通过 `DE.Share.Entities` 使用。
服务器在 DE.Server.Entities 内实现对应类型，双端使用版本 4 的属性树协议。
实体是根节点，`Guid` 是根叶属性；`[EntityComponent]` 标记实体持有组件的属性，如 `TransformCmpt`，组件内再声明 `[EntityProperty]`。
节点路径使用各级属性名的 UTF-8 FNV-1a 64 位哈希；组件类名、装配顺序和继承层级不参与协议标识，继承属性平铺在所在节点。
组件通过 `AddComponent(component)` 装配；SG 生成组件引用到持有属性名哈希的路由，并串接基类路由，不在组件保存名称。
业务在 partial 类内的私有 `__` 字段上声明 `[EntityProperty]`，生命周期和回调保留在手写文件；SG 在 `.g.cs` 中生成访问器、强类型编解码和服务端脏标记。
客户端不维护脏属性集合或生成 Patch，setter 只负责赋值和业务回调。
服务器由 `AutoSyncProperty` 控制追踪及自动同步，默认关闭，仅 ServerAvatarEntity 开启；脏集合由 `ServerEntity.AutoSyncProperties.cs` 按需创建。
各 ServerSpaceEntity 每 50 ms 驱动本空间成员 Avatar 同步；空间清理时停止定时器，Space 自身不自动同步，仍通过入场快照传递状态。
不创建运行时属性 metadata、反射或读写委托；暂不支持数组、List、Dictionary 等容器属性，不支持的字段类型在编译期报错。
Profile 区分 Owner、Observer、Migration；Mode 区分 Snapshot、Patch。Owner 同时接收 ClientServer 和 AllClients，Observer 接收 AllClients。
Snapshot 恢复状态；服务器 setter 仅按属性路径标脏，发送时由 SG 读取当前字段，每个属性只发送最新值，发送后清空脏集合，暂不处理发送失败或重试。
不记录中间值，不保证跨属性变化顺序；本地回调仍逐次执行。RPC 与属性同步不保证相互顺序，服务器没有接收 Patch 的入口。
客户端依赖有序传输按包和记录的接收顺序应用，不维护同步基线，不去重或检查序号缺口；Owner 快照在入场 RPC 中建立空间引用后应用。
接收端先完整校验，再重新解析并直接赋值后备字段，不触发属性回调；业务通过 `OnPropertiesApplied` 读取本次属性状态更新，不将其作为逐次变化事件。
Owner / Observer 跳过未知节点；`Guid` 必须存在，Migration 严格要求完整且兼容的服务端状态。
双端 Transform 组件直接操作 `Position` 和 `Rotation` 属性，使用共享数学类型，属性访问器由 SG 生成。
