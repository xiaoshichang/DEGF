# MMO Demo

MMO 保留 `Demo.*` 程序集名。客户端打开 [Runtime 场景](../Client/MMO/Assets/Scenes/Runtime.unity)，服务端构建 [mmo-server.sln](../Server/MMO/mmo-server.sln)。
本地配置见 [local-dev.json](../Server/MMO/Config/local-dev.json)，登录端口为 4100，GM HTTP 端口为 5101。

## 从登录到入场

1. [DemoBootstrap](../Client/MMO/Assets/Demo/Scripts/Demo.Client/Application/DemoBootstrap.cs) 注册业务程序集和实例工厂。
2. [DemoGameInstance](../Client/MMO/Assets/Demo/Scripts/Demo.Client/Application/DemoGameInstance.cs) 挂载输入、镜头、场景和实体更新系统，打开登录界面。
3. 登录时若尚无空间，先应用本人快照并开启 Owner 属性同步，再自动请求登录地图。等待入场期间本人仍可接收属性补丁。
   入场通知下发空间和可见实体。客户端先更新逻辑空间，再由场景系统加载表现。
4. [LoadingInstance](../Client/MMO/Assets/Demo/Scripts/Demo.Client/GameplaySystems/Scene/Loading/LoadingInstance.cs) 按依赖组织切图。
   切图中断时，旧回调失效，资源仍由所属组件释放。详细规则见[实体与空间切换](Client/ClientEntities.md)。

## 玩家输入

[MMO 动作配置](../Client/MMO/Assets/Demo/Asb/Input/DemoInputActions.inputactions) 分别配置 Gameplay 和 Debug。登录页独占输入，进入游戏后常驻 HUD 与移动、镜头共存。
展开地图列表时暂停玩法并释放鼠标捕获，点击列表外关闭。反引号打开或关闭 GM 面板。

## 画质和目标帧率

仅在登录页可调整。点击 `Quality` 按钮循环切换 Low、Medium、High、Ultra，点击帧率按钮循环切换目标帧率。点击 `Recommended` 同时恢复两项推荐值。每次点击立即生效并保存在本机。

[DemoBootstrap](../Client/MMO/Assets/Demo/Scripts/Demo.Client/Application/DemoBootstrap.cs) 向[公共画质模块](../Client/README.md#应用画质) 注册推荐策略。
Android 提供 30、60 FPS，Windows 提供 30、60、120 FPS 和 VSync。各档位使用 MMO 工程内的 [Unity Quality](../Client/MMO/ProjectSettings/QualitySettings.asset) 和 [URP 资源](../Client/MMO/Assets/Settings)。

## MMO 实体扩展

`ServerMMOAvatar` 和 `ServerMMOSpace` 分别继承 `ServerAvatarWithMovement` 和 `ServerSpaceWithMovement`。
角色的公开属性和移动广播按 [AOI 可见性](ServerArchitecture.md#空间成员和-aoi) 分发，空间公开属性发给全部已入场成员。
每个 Game 统一调度属性同步，各移动空间单独调度移动广播，周期均为 100 ms。
客户端本人、其他玩家和场景分别继承 `ClientPlayerAvatarWithMovement`、`ClientAvatarWithMovement` 和 `ClientSpaceWithMovement`。

## 修改入口

| 改动 | 对应位置 |
| --- | --- |
| 角色身份、名称和职业编号 | [服务端 Avatar][server-avatar] 和 [客户端 Avatar][client-avatar] |
| 角色、物品配置行 | [Demo.Share.Data](../Client/MMO/Assets/Demo/Scripts/Demo.Share.Data) 由两端编译，表格放在 [Data/MMO/Excel](../Data/MMO/Excel) |
| 本人移动与动画 | `ClientPlayerAvatarMovementComponent` 处理移动，`ClientAvatarAnimationComponent` 根据实际水平位移更新动画 |
| 玩家镜头 | [PlayerFirstPersonCamera](../Client/MMO/Assets/Demo/Scripts/Demo.Client/GameplaySystems/Camera/PlayerFirstPersonCamera.cs) 负责输入和避障 |
| 场景和碰撞 | [Scene](../Client/MMO/Assets/Demo/Asb/Scene) 引用 [SceneItem](../Client/MMO/Assets/Demo/Asb/SceneItem) 中的物件，分层见 [Unity Layer](Client/ClientLayers.md) |

## 角色与场景资源

角色表 `CharacterData.xlsx` 中的 1001～1004 分别对应 Warrior、Archer、Mage、Merchant。角色跑步使用原地动画，位移由移动逻辑控制。
调整骨架或模型缩放时检查整个 Idle 循环的脚底高度。角色控制器、镜头和动画参数见[客户端说明](../Client/README.md)。

空间编号与角色编号各自独立。`SpaceData.xlsx` 的 `ScenePrefabPath` 指定场景，1001 为主城，1002 为使用郊外资源的 Arena。
路径以 `Assets` 为根，包含 `.prefab` 扩展名。

- `Assets/Demo/Asb/Scene` 下每个区域一个目录，按 `Scene[场景ID]_[区域]/Scene[场景ID]_[区域].prefab` 命名，当前区域均为 `01`。
- `Assets/Demo/Asb/SceneItem` 下物件按 `[物件名]/[物件名].prefab` 组织。私有纹理、网格、材质和 LOD 随物件保存。
  MMO 物件间共用的资源放在该目录的 `Common` 中，仅供 MMO 使用。

[server-avatar]: ../Server/MMO/Demo.Server/ServerMMOAvatar
[client-avatar]: ../Client/MMO/Assets/Demo/Scripts/Demo.Client/Entities/ClientMMOAvatar
