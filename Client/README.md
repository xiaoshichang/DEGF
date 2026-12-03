# 客户端程序集

Unity 工程位于 `Demo`，框架源码位于 `Demo/Assets/DEFramework/Scripts`。

| 程序集 | 职责 | 依赖方向 |
| --- | --- | --- |
| `DE.Client.Foundation` | 与游戏类型无关的核心功能：应用架构、资源管理、日志、网络、UI、Entity、鉴权和 GM | 依赖双端共享程序集，不依赖 Features 或 Demo |
| `DE.Client.Features` | 某一类游戏可以复用的功能，例如移动控制、相机控制 | 依赖 Foundation 和双端共享程序集 |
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
当前接入范围为 EventSystem；UnityEngine.Input 的直接查询不会被引擎停用，GM 原有的直接键盘读取保留原行为。
后续游戏、相机等设备输入应经过统一的底层输入模块，再在该模块接入总开关。网络、加载、UI 动画及已开始的业务流程继续运行。

## 3D URP 与 Demo 资源

项目默认使用 3D 模式和 `Assets/Settings/Renderer3D.asset`，由现有 `UniversalRP.asset` 引用。
Runtime 场景使用透视相机和有阴影的方向光；新场景模板为 `Lit 3D (URP)`。
原有 Renderer2D 保留为可选 Renderer，项目不再依赖 2D Feature 包。

`Assets/Demo/Asb` 下的资源按以下目录组织，Unity 中 1 单位对应 1 米，Y 向上、Z 为角色前方：

| 目录 | 内容 |
| --- | --- |
| `StaticSceneItem` | 共用材质、基础 Mesh，以及房屋、树、岩石、长椅、路灯、货箱、栅栏、摊位、喷泉和小桥 Prefab |
| `StaticScene` | 可供实例化的 `City.prefab`、`Outskirts.prefab` 静态地图 |
| `Character` | Warrior、Archer、Mage、Merchant 各占一个目录，分别包含自己的 Prefab、Controller、Animations、Materials 和 Meshes |

两张静态地图的地面均为 100 × 100 米，原点在地面中心，并提供 `SpawnPoint`。
空间编号以 `Data/Excel/SpaceData.xlsx` 的 Id 为准，`ScenePrefabPath` 明确指定客户端静态场景 Prefab：

| SpaceNo | Name | ScenePrefabPath |
| --- | --- | --- |
| 1001 | MainCity | `Demo/Asb/StaticScene/City.prefab` |
| 1002 | Arena | `Demo/Asb/StaticScene/Outskirts.prefab` |

Arena 当前复用 Outskirts 静态地图。资源路径相对于 Assets，使用 `/` 并包含 `.prefab` 扩展名。
DemoSpaceGameplaySystem 按 SpaceNo 查表并异步加载 ScenePrefabPath；新增空间只需配置对应行，不再修改编号分支。
ApplicationRoot 负责初始化和关闭 DataRuntime；Inspector 中的 Data Root 默认为 `../../../Data/Excel`，相对 Application.dataPath 解析，
也支持绝对路径。独立客户端需部署配置表并设置对应目录，当前不会自动把仓库 Excel 打入客户端资源包。
Space 的表现资源以地图 Prefab 提供，不生成对应的 `.unity` 文件，也不使用 Unity SceneManager 管理空间切换。
DemoSpaceGameplaySystem 独立持有 LoadingInstance、地图对象及句柄，在逻辑空间变化或系统清理时释放；Entity 不持有表现资源。
地图 Prefab 仅包含静态场景内容，相机和光照由客户端统一管理。
角色不预置在静态地图内，按需实例化。各角色采用一致的约 2 米高主体设计、胶囊身体、球形双手与方形双脚，配饰可能略高于头顶。

角色之间不共用 Mesh、材质、动画或 Controller，也不引用 StaticSceneItem 中的资源。
每个角色分别保存 Idle、Run、Hit（受击）、Jump、Death、Attack 六个动画；攻击分别表现剑击、拉弓、施法和挥动货包。
Animator 的 `Speed` 大于 0.1 时跑步，小于 0.1 时待机；`Attack`、`Hit`、`Jump`、`Death` 为 Trigger。
死亡状态没有出口；重生时由业务显式重置 Animator。动画不驱动实体根位移，Jump 只抬升 Visual，实际移动和碰撞由业务控制。

编辑器菜单 `DEGF/Demo/Generate Geometry Assets` 可重新生成上述资源并恢复 3D URP 配置。
执行前保存当前场景并退出 Play Mode；重新生成会覆盖生成器负责的资源内容，已有资源 `.meta` GUID 保留。
工具同时将场景与五种动作的预览输出到不纳入版本控制的 `Library/DemoGeometryPreview`。

实体框架从 `DE.Client.Foundation/Entities/ClientEntity` 开始派生，组件从 `ClientEntityComponent` 派生。
客户端独立维护生命周期、组件集合和 EntitySerializer。
GameInstance.Root 下建立 EntityRoot，所有实体 Root 按 `[实体实际类型名][Guid]` 命名并平铺挂载，身份恢复后刷新名称。
ClientEntityFactory 初始化时接收 EntityRoot.transform，并在创建本人和观察者时传入实体；实体自行创建和销毁 Root，GameInstance 不维护根节点实体集合。
空间成员关系不改变实体根节点父级；地图表现由 GameplaySystem 挂在对应 Space.Root 下，资源仍由系统管理。
框架在鉴权初始化前反射扫描 `ApplicationRoot.RegisterGameplay` 注册的业务程序集，自动发现 Avatar、PlayerAvatar、Space 和 Npc。
`DemoClientAvatarEntity : ClientAvatarEntity` 对应 `DemoServerAvatarEntity`，用于观察者实体。
`DemoClientPlayerAvatarEntity : ClientPlayerAvatarEntity` 仅由登录流程创建本人，两个业务分支通过相同的 BasicInfo 组件属性复用协议。
Space 对应 `DemoClientSpaceEntity` / `DemoServerSpaceEntity`；本人直接处理逻辑入场，表现加载由 GameInstance 下的 GameplaySystem 负责。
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
