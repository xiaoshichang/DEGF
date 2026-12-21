# 客户端架构与生命周期

首次打开前从仓库根目录执行 `python Client/setup_links.py`，详见[双 Demo 使用说明](../README.md)。
`MMO` 和 `MOBA` 分别用 Unity 打开。两者的 `Assets/DEFramework/Scripts` 都链接到 `Client/Shared/DEFramework/Scripts`。
MOBA 的 [Moba.Shared.Battle](MOBA/Assets/Moba/Scripts/Moba.Shared.Battle) 由 Unity 和服务端直接[编译同一份源码](../Docs/Infrastructure.md#moba-战斗逻辑库)。
两个工程分别维护 `Assets/Plugins`、Packages、场景、渲染配置、UI 和业务资源。
每个工程的 `Assets/Plugins/ThirdParty/Kcp2k` 通过本地 `.asmref` 编入 `DE.Client.Foundation`，以保留网络模块对 Kcp 内部成员的访问。
MMO 和 MOBA 在编辑器与开发构建中登录后可执行 `net.debug.stats on`，查看[网络链路统计](../Docs/Client/NetworkStatistics.md)。Gate 在 dev 环境响应本连接的查询。

两个客户端在编辑器与开发构建中共用[弱网模拟器](../Docs/Client/NetworkSimulation.md)，可通过 `net.debug` 为当前连接独立配置上下行 UDP 延迟、抖动、丢包和突发事件。

## 客户端打包与构建报告

打开任一原始工程，在 `DEGF → Build` 中选择 `Build Android Debug`、`Build Android Release`、`Build Windows Debug` 或 `Build Windows Release`。
也可以从仓库根目录调用该工程下的 BAT。两个参数依次为目标平台和构建模式。Android 构建可以保留原工程的编辑器窗口，Windows BAT 仍需先关闭对应工程。

```bat
Client\MOBA\build_client.bat Android Debug
Client\MOBA\build_client.bat Android Release
Client\MOBA\build_client.bat Windows Debug
Client\MOBA\build_client.bat Windows Release

Client\MMO\build_client.bat Android Debug
Client\MMO\build_client.bat Android Release
Client\MMO\build_client.bat Windows Debug
Client\MMO\build_client.bat Windows Release
```

首次构建前按上文建立共享源码链接。BAT 读取工程的 Unity 版本，默认查找 Unity Hub 在 Program Files 下安装的编辑器，
通过 `-batchmode -executeMethod` 调用与菜单相同的 `ClientBuilder.Build<平台><模式>` 方法并返回 Unity 退出码。
自定义安装可设置环境变量 `UNITY_EDITOR` 指向 Unity.exe。Android 需要安装对应的 Android Build Support、SDK、NDK 和 OpenJDK。
Debug 启用 Development Build 与脚本调试。Release 关闭两者。Windows 使用 Mono x64，Android 使用 IL2CPP，在同一个 APK 中包含 ARMv7 和 ARM64，并在核对产物时检查两种架构的原生库。
HTTP 仅在开发包允许。真机需要为场景登录 URL 和服务端 Gate 的公开地址配置可达主机，Release 登录需 HTTPS。

Windows 编辑器使用 Windows x64 构建目标。旧工程若停在 Android，编辑器加载脚本并退出 Play 后会自动切回 Windows x64。

Android 客户端和 Android AssetBundle 都通过 [AndroidBuild](Shared/DEFramework/Scripts/DE.Client.Editor/Editor/Build/AndroidBuild.cs) 在独立 Unity 进程中构建。Android BAT 使用 .NET 10 SDK 运行同一份 C# 入口。构建前请保存要打包的场景和资源。启动器将磁盘上的 `Assets`、`Packages`、`ProjectSettings` 同步到 `Client/.local/Android/<工程名>/`，展开共享脚本链接。这个目录由启动器维护，首次构建需要完整导入，此后复用独立的 Android 缓存。构建图启动前的错误可查看该目录下的 `Unity.log`。

每次从菜单或 BAT 构建都会在原工程的 `Builds/<平台>-<模式>-<产品名>-<yyyyMMdd-HHmmss-ffffff>/` 中独立保存日志和产物。
时间戳取本次构建的本地启动时间。以 MOBA 的 Android Debug 构建为例，APK 文件名保持不变。

```text
Builds/Android-Debug-DEGFMOBA-20261219-202834-526212/
├── log/
│   ├── BuildReport.html
│   └── Unity.log
└── output/
    ├── DEGFMOBA.apk
    ├── AssetBundles/Android/
    └── StreamingAssets/
```

下表路径相对单次构建目录。完整打包按依赖顺序执行，遇错中止，命令行返回非零退出码。

| 阶段 | 输入与输出 |
| --- | --- |
| 场景 | 读取 Build Settings 中已启用的场景，保持原有顺序 |
| 配置 | 从 `Data/<工程名>` 复制 `Excel` 内的 .xlsx 和可选 `Json` 内的 .json 到 `output/StreamingAssets` 对应子目录，跳过锁文件 |
| Asb | 收集各 `Assets/**/Asb/` 下的源资源，排除 StreamingAssets，按目标平台生成 `output/AssetBundles/<平台>/degf_client_assets` 和 Unity 清单 |
| 随包清单 | 在 `output/StreamingAssets/files.txt` 中记录本次配置和资源包的包内相对路径 |
| Player | 通过 BuildPlayerProcessor 将清单和对应文件加入 `StreamingAssets/DEGF`，APK 或 EXE 位于 `output/` |
| 报告 | Unity 生成 `log/BuildReport.html`，批处理模式下还将截至构建结束的编辑器日志保存到 `log/Unity.log` |

单独构建资源可用 `DEGF → Asset → Build AssetBundle`，目录中的模式为 `AssetBundle`，与完整打包共用收集和构建节点。
Windows 编辑器切换到 AssetBundle 模式时，从本工程最近生成了 Windows 资源包的构建目录加载。
Windows Player 直接使用随包文件。Android 启动时按清单将文件释放到 `persistentDataPath/DEGF`，完成后初始化数据和资源模块。

构建入口、资源包构建、依赖图与报告模板集中在 [Unity 编辑器构建目录](Shared/DEFramework/Scripts/DE.Client.Editor/Editor/Build/)。
每个节点开始时，C# 会将进度写入同一份 HTML。构建中刷新页面可查看最新进度，若 Unity 意外退出，报告保留最后进入的节点并显示“未完成”。
浏览器离线打开 HTML 即可查看依赖图。箭头由依赖指向使用它的步骤，同层节点依次执行。
点击节点或耗时条可查看输入、输出、错误和跳过原因。报告默认选中失败步骤，成功时选中耗时最长的步骤。
报告从 Unity 进入构建方法时开始记录。若启动或脚本编译失败，尚未进入构建方法，请查看对应的启动日志
`%TEMP%\DEGFMOBA-Unity.log` 或 `%TEMP%\DEGFMMO-Unity.log`。同一工程下次调用 BAT 时会覆盖该临时文件。

## 业务入口和程序集

两个工程都由各自的 Bootstrap 注册业务程序集和 `GameInstance` 工厂。[MMO](../Docs/MmoDemo.md) 接入登录、输入和场景系统。
[MOBA](../Docs/MobaDemo.md#客户端逻辑帧与表现插值) 由 `MobaGameInstance` 管理房间，每局创建一个 `ClientBattle` 驱动共享模拟和表现。下文的 `Demo.*` 示例针对 MMO。

| 程序集 | 职责 | 依赖方向 |
| --- | --- | --- |
| `DE.Client.Foundation` | 与游戏类型无关的核心功能：应用架构、资源、日志、网络、UI、输入、Entity、鉴权、GM 和摄像机 | 依赖共享程序集、Cinemachine 和 Input System，不依赖 Features 或 Demo |
| `DE.Client.Features` | 某一类游戏可以复用的功能，例如移动控制、特定类型的镜头策略 | 依赖 Foundation 和双端共享程序集 |
| `DE.Client.Editor` | 框架的 Unity 编辑器工具 | 依赖 Foundation，仅在 Editor 编译 |
| `Moba.Shared.Battle` | 定点数、碰撞、随机数、固定帧时钟、战斗实例与导航移动 | 仅依赖标准类库 |
| `Moba.Share.Data` | 双端英雄 JSON 定义与加载 | 依赖 DE.Share.DataFramework |
| `Moba.Client` | 登录、大厅、房间和战斗面板，[地图与英雄表现](../Docs/MobaNavigation.md)、输入和表现插值 | 依赖 Foundation、共享程序集、Moba.Share.Data 和 Moba.Shared.Battle |
| `Demo.Client` | MMO 业务逻辑及启动注册 | 依赖 Foundation、Features、共享程序集、Input System 和 Cinemachine |

## 对象生命周期

`GameInstance` 持有本人和当前逻辑空间。客户端按业务程序集发现实体，客户端类型名中的 `Client` 对应服务端的 `Server`。
MOBA 业务类型直接继承通用基类，MMO 业务类型继承相应的移动扩展类。通用基类和移动扩展类都在客户端框架中定义。

| 通用基类 | 移动扩展类 | MMO 业务类 | MOBA 业务类 |
| --- | --- | --- | --- |
| `ClientSpace` | `ClientSpaceWithMovement` | `ClientMMOSpace` | `ClientMOBASpace` |
| `ClientPlayerAvatar` | `ClientPlayerAvatarWithMovement` | `ClientMMOPlayerAvatar` | `ClientMOBAPlayerAvatar` |
| `ClientAvatar` | `ClientAvatarWithMovement` | `ClientMMOAvatar` | `ClientMOBAAvatar` |

`ModelCmpt` 管理模型资源，MMO 的 `TransformCmpt` 驱动实体 Root，场景表现和旧空间清理由业务系统负责。
修改实体、模型或切图前，先阅读[实体与空间切换约定](../Docs/Client/ClientEntities.md)和[客户端启动顺序](../Docs/Client/ClientStartup.md)。
原 `DE.Client` 程序集改名为 `DE.Client.Features`，当前仅保留程序集说明，后续按需添加可复用功能。

迁移保留现有类型命名空间和脚本 `.meta` GUID。程序集边界由目录下的 `.asmdef` 决定。
Foundation 保留原程序集 GUID，Features 沿用原 Client 的程序集 GUID；引用核心类型的程序集需要直接引用 Foundation。

Application 层常驻子模块统一使用 Module 命名：UIModule、AssetModule、NetworkModule、AuthModule、GMModule、CameraModule、InputModule。
System 表示 GameInstance 下的玩法模块，例如 Demo 的 CameraSystem、InputSystem、SpaceSceneSystem 和框架的 EntityUpdateSystem。
Foundation 的 `Gameplay` 目录集中保存 GameInstance 及其 partial 文件；`Gameplay/Systems` 保存 GameplaySystem、GameSubsystem 和通用玩法系统。
ApplicationRoot 及应用 Module 保留在 `Framework` 或其原有模块目录，GameInstance 的重新登录重建不会重建这些应用 Module。

Demo 通过 `ApplicationRoot.RegisterGameplay` 注册业务程序集和 `GameInstance` 工厂，Foundation 不引用 Demo 类型。
新增游戏类型相关的通用功能放入 Features，具体游戏业务放入对应游戏的程序集。

### 应用画质

需要设备分级的工程在 Bootstrap 调用 `QualityModule.RegisterRecommendation`，传入从设备信息到推荐画质和帧率的函数。应用加载业务资源前为已注册的工程创建 [QualityModule](Shared/DEFramework/Scripts/DE.Client.Foundation/Framework/Quality/QualityModule.cs)。

[MMO](../Docs/MmoDemo.md#画质和目标帧率) 和 [MOBA](../Docs/MobaDemo.md#画质和目标帧率) 各自维护登录页的画质控件。两者都只能在登录页调整画质和目标帧率。

启动时在日志中搜索 `QualityModule` 可查看设备信息、分级依据、Unity 画质和 URP 参数。`Startup source` 为 `Recommended` 时使用本次推荐组合，为 `PlayerPrefs` 时沿用本地保存的组合，为 `ProjectDefault` 时使用工程默认配置。帧率参数是目标值，实际帧率需在运行中测量。

| 控制方 | 职责 |
| --- | --- |
| 公共框架 | [采集硬件并估算设备等级](Shared/DEFramework/Scripts/DE.Client.Foundation/Framework/Quality/DeviceInfo.cs)，按平台和档位名称选择 Unity Quality，设置限帧或垂直同步，按应用和平台保存选择，配置改变时触发 `Changed` |
| 各 Demo | 定义推荐组合，维护各档位的 Unity Quality 和 URP 资源，提供设置界面和业务表现。例如 [MOBA](../Docs/MobaDemo.md#画质和目标帧率) 的模拟阴影由英雄视图创建 |

首次启动保存推荐值，后续启动优先使用本地选择。重设时取当前版本的推荐值。画质和帧率分别选择，不随账号和对局变化。每个平台的档位名由 `Android` 或 `Windows` 加 `Low`、`Medium`、`High` 或 `Ultra` 组成。

Windows 编辑器的 Play 模式使用本机设备信息、Windows 画质预设和桌面帧率选项。Android 客户端在手机启动时按真机硬件分级，并单独保存画质和帧率选择。

在 Unity 中刷新资源并重新生成 IDE 项目文件后，可分别构建 `MMO/MMO.sln` 和 `MOBA/MOBA.sln`。
启动注册的回归验证位于 Unity Test Runner 的 EditMode 测试 `Demo.Client.Tests.GameplayRegistrationTests`。

## Login 接入

AuthModule 默认向 `http://127.0.0.1:4100/api/auth` 提交带 GUID `requestID` 的鉴权请求。
唯一 Login 进程完成鉴权、固定 Account → Gate 路由和 Gate 会话预留，返回公开 KCP 地址、SessionId、conv 及一次性 admissionToken。
客户端携带 32 字节令牌执行 v2 握手，随后发送不含账号的 4 字节 v2 LoginReq；Gate 从预留中取得账号，继续既有 Avatar 登录及接管流程。
LoginUrl 可配置，客户端不再枚举 Gate 或访问 Gate 的 HTTP 鉴权端口。协议、超时和集群开放顺序见 [客户端启动注册](../Docs/Client/ClientStartup.md)。

## Loading 与玩家输入

新增页面、弹窗或 HUD 前，请先看[客户端输入系统与 UI 开发规范](../Docs/Client/ClientInput.md)，了解输入优先级、动作绑定和持续操作的清理方式。

`UIModule.Loading.cs` 管理 Loading 实例。`LoadingLayer` 的排序为 350，位于 NotificationLayer（300）上方、ScreenTransferLayer（400）下方；
转场遮罩可以覆盖 Loading。每次打开的视图直接挂在 LoadingLayer 下，不增加 LoadingRoot 或 InputBlocker，不参与 Panel 栈。

`ShowLoading(LoadingRequest request)` 同步取得 Prefab 并创建实例，返回 `ILoadingView`。
请求包含 `ResourcePath` 和可选的 `object Args`；资源路径沿用 AssetModule 的逻辑路径，业务可为 Args 定义专用类型。
Prefab 的根节点必须有 RectTransform，且恰好有一个实现 ILoadingView 的 MonoBehaviour。

```csharp
// 先在此路径制作业务 Prefab，并在根节点挂载 LoadingViewBase 或业务派生视图。
var request = new LoadingRequest("Demo/Asb/UI/Loading/Loading.prefab");
ILoadingView view = UIModule.Instance.ShowLoading(request);
view.SetProgress(0.5f);
view.SetProgress(1.0f);
UIModule.Instance.CloseLoading(view);
```

`ILoadingView` 只定义 Show(args)、SetProgress(progress)、Hide()，没有 Loading 过程事件。
`LoadingViewBase` 提供可复写的默认实现：显示时重置进度，更新可选的 Slider 和百分比 Text，隐藏时停用节点。
自定义视图可覆写 Show 解析 Args，覆写 SetProgress 更新自己的文本、图片或动画；调用基类行为时使用对应的 base 方法。
进度限制在 0～1，到达 100% 不自动关闭。实例、资源句柄及退出时的清理由 UIModule 管理，业务统一通过 CloseLoading 结束实例。
多个视图可以同时打开，同一路径也可创建多个实例；不互斥、不排队、不自动替换，显示关系由业务保证。

玩家输入许可独立放在 `UIModule.PlayerInput.cs`，不与 Loading、转场或进度绑定。
`SetPlayerInputEnabled(uint source, bool enabled)` 的 source 为 0～63 的位索引，通常由业务层的 uint 枚举转换得到；
不同业务枚举需避免数值重叠，不使用 Flags 位值作为 source。
内部用一个 ulong 记录禁止输入的 source，默认全允许；任意一个 source 为 false 时 CanPlayerInput 为 false，
只有全部限制解除才恢复。重复设置同一 source 不累计次数，越界 source 抛出 ArgumentOutOfRangeException。

```csharp
// source 由业务枚举提供；一个业务来源只解除自己设置的限制。
uint source = 0;
UIModule.Instance.SetPlayerInputEnabled(source, false);
try
{
    // 业务组织加载、转场以及 Loading 的打开、进度更新和关闭。
}
finally
{
    UIModule.Instance.SetPlayerInputEnabled(source, true);
}
```

MMO 和 MOBA 的 Runtime 场景只保留 EventSystem。UIModule 在初始化时安装继承自 InputSystemUIInputModule 的 PlayerInputModule，
用 Input System 的默认 UI 动作分发触摸、鼠标和键盘／手柄导航。PlayerTextInput 为 UGUI 和 TMP 输入框提供触屏检测、输入法组合文本和候选窗口位置。
禁止输入或失焦时停用 UI 动作，清空指针和选中状态。若正在分发事件，则在本次分发结束后清理。
重新允许输入并获得焦点后，等触点和鼠标左键释放再接收新操作。
输入许可由底层输入模块统一检查，业务消费经过筛选的输入，不在各个按钮、GM 命令或游戏逻辑中独立判断。
其他底层输入模块可订阅 PlayerInputEnabledChanged 清理持续输入状态。
InputModule 由 ApplicationRoot 在 UIModule 之后初始化，封装 UI 输入许可、窗口焦点及鼠标捕获；Demo 不引用 UIModule 的读取许可。
MMO 玩法动作通过 `InputSystem → InputModule / PlayerInputActions → Unity Input System` 查询。
独占界面挂载 [UIActionSet](Shared/DEFramework/Scripts/DE.Client.Foundation/UI/UIActionSet.cs)，借用本项目的动作绑定快捷键与按钮。常驻 HUD 和纯展示层不入栈。独占弹窗需遮挡下层 HUD 的点击。
动作集随界面显隐登记和移除。InputModule 只启用最上层动作集，下层动作和对应的 CanvasGroup 暂停接收输入。切换时清除旧指针和选中项，全局禁用及窗口失焦仍然优先。所有界面动作集退出后，默认玩法动作按原许可恢复。
UGUI 或 TMP 输入框编辑时暂停玩法和普通快捷键，保留点击和原生文本提交。玩法失去控制权时由 PlayerInputActions.Cancelled 通知业务立即释放持续操作。
两个工程都使用 Input System 1.11.2，Active Input Handling 设为 Input System Package (New)。
安装或修改 Active Input Handling 后需要重启 Unity 编辑器；刷新资源并重新生成 IDE 工程后再执行客户端编译。
`DE.Client.Foundation/Framework/PlayerInput` 与 Camera 同级；InputModule 管理动作实例集合和应用级输入状态，PlayerInputActions 复制业务模板并消费应用输入许可。
禁用或失焦立即停用动作，恢复后连续轴按当前设备状态读取，不回放禁用期间的事件；InputSystem 不依赖鉴权状态。
[MMO 动作配置](MMO/Assets/Demo/Asb/Input/DemoInputActions.inputactions) 和 [MOBA 动作配置](MOBA/Assets/Moba/Asb/Input/MobaInputActions.inputactions) 分别在各自的 Unity 工程中编辑，通过 AssetModule 加载和释放。
创建会话动作副本时，MMO 指定玩法组 Gameplay，MOBA 指定 Battle。界面快捷键从该副本获取，界面关闭时解除订阅。
MMO 的 Move 绑定 WASD 和手柄左摇杆，MouseLook 绑定鼠标位移，StickLook 绑定右摇杆，Scroll 绑定滚轮，LookHold 绑定鼠标右键，Cancel 绑定 Escape。
通用 HID 手柄可能被 Input System 识别为 Joystick，而不是 Gamepad；Move 同时绑定 `<Joystick>/stick`。
当前北通 `HID::BETOP CONTROLLER` 的右摇杆采用 Z / Rz 双轴，使用模拟 2DVector 组合（Right=Z、Down=Rz）及摇杆死区。
该双轴映射只匹配这一设备布局，不将其他 Joystick 的附加轴假定为右摇杆；其他型号需按 Input Debugger 暴露的控件补充绑定。
摇杆使用 Input System 的默认死区，移动保留模拟幅度；同时输入时由 Move 动作选择幅度较大的绑定，不将两种设备输入相加。

InputSystem 位于 Demo.Client/GameplaySystems/Input，只提供 Move、MouseLook、StickLook 等动作查询。
InputSystem 初始化时启用动作，动作查询直接使用 PlayerInputActions 的统一许可；UI 限制和焦点由 InputModule 管理。
系统清理时释放动作和鼠标捕获，登录及退出状态不参与动作启用判断。
初始化及调用顺序由所属玩法流程保证，资源加载失败和部分初始化清理仍保留必要处理。
GM 开关由各 Demo 绑定到独立调试动作。GM 面板打开时优先于业务界面，命令由输入框提交。网络、加载和战斗逻辑继续运行。

Demo 本人的 MovementCmpt 为纯客户端组件，消费 Move 动作处理位移和角色朝向，不参与属性树，也不处理镜头输入或鼠标捕获。
CameraSystem.Update 消费 InputSystem 的镜头动作；最后注册的 EntityUpdateSystem 通过实体自身 Update 驱动移动。
移动满幅默认速度为每秒 5 单位，由 TransformCmpt.MoveSpeed 控制；使用镜头控制 Yaw 定义前后左右，Y 保持不变。
EntityUpdateSystem 对当前空间、观察者和本人建立帧快照，跳过已移除或已清理实体，回调中新增成员下帧生效；不更新待销毁的旧空间。
ClientEntity.UpdateEntity 只进入已初始化实体的 Update；ClientAvatarWithMovement 驱动观察者插值，ClientMMOPlayerAvatar 驱动本人移动组件。
GameInstance 不再包含 Movement 更新分支，DemoGameInstance 也不直接调用移动组件。镜头输入先于移动执行，轨道和移动共用同一份本帧朝向。
不将上一帧输出相机的阻尼结果反馈给移动，避免转镜头时角色朝向落后一帧；镜头俯仰不参与水平移动。
镜头转动后移动方向随之改变；键盘相反方向抵消，斜向限制为单位长度，摇杆轻推按幅度减速，镜头俯仰不改变移动速度。
角色朝向始终与本帧的实际移动方向一致，包括后退、侧移和斜向移动；不移动时保留最后朝向。
按住鼠标右键后锁定并隐藏指针，左右拖动调整 Yaw，上下拖动调整 Pitch；鼠标向上移动时视线抬高，松开右键或按 Escape 恢复指针。
俯仰角限制为 -20°～80°，水平角可连续环绕；镜头转角独立于角色朝向，角色在后续移动时按本帧镜头控制角转向。
PlayerFirstPersonCamera.MouseSensitivity 控制每像素鼠标位移对应的角度，默认 0.3；相对鼠标位移不乘 deltaTime，静止鼠标不会因镜头变化而继续自转。
右摇杆无需按住鼠标右键，按 StickLookSpeed（默认 180 度／秒）乘摇杆幅度和 deltaTime 旋转镜头。
滚轮向前拉近、向后拉远，无需按住右键；ZoomSensitivity 默认为原始滚轮单位的 2/120，Windows 常见的一格 120 单位对应 2 个距离单位。
本人镜头初始距离为 10，最小 2、最大 15；缩放由 CameraRig 统一限制，不改变移动方向和高度。
鼠标捕获由 InputModule 管理，动作读取经过 InputSystem / PlayerInputActions；禁用输入、失焦、切图或退出时释放指针，恢复后重新按下右键才开始转向。
本人移动组件在实体 Root 上创建 CharacterController，高 2 米、半径 0.4 米，坡度上限 45°，台阶高度上限 0.3 米。
胶囊中心高度取半高加 `skinWidth`，当前为 1.04 米。平地落地时，4 厘米的碰撞余量位于胶囊底部与实体原点之间，实体原点与地面齐平。
当前空间和模型就绪后，每帧合并镜头相对移动与重力，调用 Move 处理地面和障碍物。UI 限制输入时仍处理重力。
移动上报和跑步动画读取碰撞后的实际姿态。沿用 AvatarMovement 协议及既有 100 ms 最小上报间隔和姿态阈值，服务器仍按距离预算校验。
切图时停用控制器，入场快照和位置纠正重置下落速度。若新地图物件包住入场坐标，允许本人先走出该物件，脱离后恢复阻挡。
四个角色的模型胶囊仅作触发器，角色之间不互相阻挡。观察者继续插值追赶服务器姿态。
新增地面、建筑或空气墙时，参见 [Unity Layer 用途与碰撞配置](../Docs/Client/ClientLayers.md)。

## 3D URP 与 Demo 资源

项目默认使用 3D 模式和 `Assets/Settings/Renderer3D.asset`，由现有 `UniversalRP.asset` 引用。
Runtime 场景使用透视相机和有阴影的方向光；新场景模板为 `Lit 3D (URP)`。
原有 Renderer2D 保留为可选 Renderer，项目不再依赖 2D Feature 包。

### 摄像机

底层采用 Cinemachine 3.1.8（最低 Unity 2022.3），依赖通过 Package Manager 解析。
`DE.Client.Foundation/Framework/Camera` 中的 CameraModule 是 Application 级模块，生命周期由 ApplicationRoot 驱动。
ApplicationRoot 默认通过 Camera.main 获取输出相机；场景必须存在启用且标记为 MainCamera 的相机，原有 URP 和 AudioListener 继续由场景配置。
CameraModule 在 GameInstance 前初始化，在玩法和实体清理后释放；镜头位于持久化的 CameraModule 根节点下。
退出时 ApplicationRoot 在 OnApplicationQuit 执行统一清理，OnDestroy 同样释放剩余持有资源；正常释放后的模块引用置空。
ApplicationRoot 不维护关闭或待返回登录标记，流程正确性由业务保证；AuthModule 使用既有退出状态，在网络回调退栈后的 Tick 通知应用重建 GameInstance。
GameInstance 不维护退出、清理中或清理失败等保护状态，不发布会话结束通知；logout 和清理顺序暂由业务保证，清理异常直接外抛。
CameraRig 的归属与底层 Unity 组件存活分别检查；停用、解除目标和销毁可处理退出时已被 Unity 销毁的组件。
Brain 完全由 CameraModule 创建、管理和销毁，输出相机不预挂 CinemachineBrain；初始化发现已有 Brain 时直接报错。
模块在 ApplicationRoot.LateUpdate 手动更新一次 Brain，晚于网络和游戏逻辑。

通用能力由 CameraModule、CameraRig 和 CameraSettings 提供：

- CreateCamera / DestroyCamera 管理镜头；ActivateCamera 接收 BlendParam，通过 Cinemachine 优先级和指定曲线切换；Cut 清除旧混合和阻尼。
- CameraRig.SetTargets 分别设置跟随和观察目标，省略观察目标时观察跟随目标；SetPose 清除目标并设置固定机位。
- CameraSettings 配置视野角、位置及旋转阻尼、初始偏航／俯仰、距离和限制；Rotate / Zoom / SetFieldOfView 提供调整入口。
- 跟随使用 CinemachineOrbitalFollow 的球形轨道，观察使用 CinemachineRotationComposer；RotationDamping 分别控制水平和垂直旋转的平滑响应。
- Rotate 直接驱动轨道水平／垂直轴，Zoom 调整轨道半径，不挂载设备输入控制器，也不启用轴自动回中。
  原生轨道组件补偿主动绕转引起的观察角度变化，避免将鼠标绕转再次作为观察阻尼处理；目标移动仍保留跟随与观察阻尼。
- TargetOffset 在跟随位置中按世界坐标使用，在观察点中按目标本地坐标使用；默认 Y 轴偏移用于观察角色上半身。
- NotifyTargetWarped 用于同空间瞬移；SnapToTarget 清除旧混合和阻尼，在下一次 LateUpdate 更新输出，IsReady 用于等待镜头就绪。
- DeactivateCamera 停止控制并冻结当前画面；CameraRig.VirtualCamera 可供特殊玩法添加 Cinemachine 扩展。

通用模块不读取设备输入；后续鼠标、手柄等输入应通过统一输入入口并遵守 UIModule.CanPlayerInput，再调用镜头调整接口。
Demo 的 CameraSystem 位于独立业务目录，通过 Stack<CameraStackItem> 管理镜头模式，仅提供 Push、Pop、Clear 和栈顶查询，不订阅业务事件或创建默认模式。
CameraStackItem 提供初始化、激活、停用、更新和清理通知；只有栈顶模式消费输入。
Push / Pop 接收 BlendParam：Cut 不使用时长；Linear、EaseInOut、EaseIn、EaseOut 必须指定有限的正数 Duration（秒）。
覆盖保留模式状态，弹出的镜头保留到混合结束后销毁；Clear 立即销毁全部模式，空栈冻结当前输出。
当前唯一实现 PlayerFirstPersonCamera 由业务通过构造参数传入 Transform 目标，保留现有玩家轨道镜头表现，持有输入灵敏度并处理旋转、缩放及鼠标捕获。
玩家模式通过 InputSystem.CanReadInput 控制输入消费，输入禁用、失去控制及清理时释放鼠标捕获；Movement 依赖栈顶镜头提供的控制角计算移动方向。
玩家模式通过 RotateCamera 改变独立的轨道 Yaw / Pitch，通过 ZoomCamera 调整距离，并继续通过 RotationComposer 观察角色。
玩家镜头将 RotationDamping 设为 0，使观察目标即时回到构图位置；保留 PositionDamping 平滑跟随目标移动，避免观察层再次滞后追赶。
每次入场先按恢复后的角色朝向初始化镜头 Yaw，此后角色转身不会带动镜头。

PlayerFirstPersonCamera 在虚拟相机上添加 CinemachineDeoccluder，沿角色观察点到镜头的方向检测遮挡。
遇到遮挡时，PullCameraForward 立即拉近镜头，遮挡解除后平滑退回。滚轮设定距离仍为 2 到 15 米，避障时实际距离可以小于 2 米。

镜头检测 SceneCollider 和 CameraCollider，忽略角色、河道阻挡和地图边界。各层对移动、镜头和渲染的影响见 [Unity Layer 用途与碰撞配置](../Docs/Client/ClientLayers.md)。

该组合遵循 Cinemachine 3.1 的 [FreeLook 示例](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/FreeLookCameras.html)。
[ThirdPersonWithAimMode](https://docs.unity3d.com/Packages/com.unity.cinemachine@3.1/manual/ThirdPersonCameras.html) 演示另一种过肩瞄准方式：
旋转独立的瞄准目标，由 ThirdPersonFollow 同时控制位置和朝向，不能将两种方式的输入与朝向控制混用。
DemoGameInstance 依次注册 InputSystem、CameraSystem、SpaceSceneSystem、EntityUpdateSystem，保证镜头先消费本帧输入，再更新实体。
SpaceLoadingSubSystem 在新入场和离开当前空间时调用 CameraSystem.Clear；Loading DAG 在成员加载和连续切图检查后创建玩家模式，传入本人 Root.transform，调用 Push(item, BlendParam.Cut)。
随后关闭 Loading、恢复输入；本帧 LateUpdate 在渲染前写入镜头输出。
本人 Root 跨空间保留，镜头绑定实体 Root；目标选择和切图时机均由上层业务控制，CameraSystem 和 CameraStackItem 不依赖空间或实体。
PrepareSpaceCamera 是业务 DAG 节点名，开始时只压栈一次，中断时调用 Clear；镜头输入在下一次 CameraSystem.Update 消费。

`Assets/Demo/Asb` 下的资源按以下目录组织，Unity 中 1 单位对应 1 米，Y 向上、Z 为角色前方：

| 目录 | 内容 |
| --- | --- |
| `SceneItem` | 每个物件一个同名目录和 Prefab，`Common/Kingdom` 保存角色与场景共享的材质、贴图及地形调色板 |
| `Scene` | `Scene1001_01/Scene1001_01.prefab`、`Scene1002_01/Scene1002_01.prefab`，每个场景区域一个目录 |
| `Character` | Warrior、Archer、Mage、Merchant 各占一个目录，分别包含自己的 Prefab、Controller、Animations、Meshes 和 Icon.png 头像 |

角色和场景直接维护 Unity 资源及其 `.meta`。两张地图均为 128 × 128 米，原点在地面中心，并提供 `SpawnPoint`。
主城围绕十字街和喷泉广场布置建筑与摊位，郊外通过两座石桥连接河流两岸的环路。
场景物件的碰撞体随 SceneItem Prefab 维护，地形包含路面和地图边界。主城原点留作出生区域，郊外河道仅有两座桥可通行。
场景目录目前仅保存同名 Prefab 及其 meta，后续 NavMesh、流式加载后处理数据随区域扩展；物件的私有资源与 LOD 随物件目录扩展。
空间编号以 `Data/MMO/Excel/SpaceData.xlsx` 的 Id 为准，`ScenePrefabPath` 明确指定客户端静态场景 Prefab：

| SpaceNo | Name | ScenePrefabPath |
| --- | --- | --- |
| 1001 | MainCity | `Demo/Asb/Scene/Scene1001_01/Scene1001_01.prefab` |
| 1002 | Arena | `Demo/Asb/Scene/Scene1002_01/Scene1002_01.prefab` |

Arena 当前复用 Outskirts 静态地图。资源路径相对于 Assets，使用 `/` 并包含 `.prefab` 扩展名。
SpaceSceneSystem 按 SpaceNo 查表并异步加载 ScenePrefabPath；新增空间只需配置对应行，不再修改编号分支。
ApplicationRoot 负责初始化和关闭 DataRuntime；MMO 的 Runtime 场景将 Data Root 设为 `../../../Data/MMO/Excel`，相对 Application.dataPath 解析，
也支持绝对路径。独立客户端需部署配置表并设置对应目录，当前不会自动把仓库 Excel 打入客户端资源包。
Space 的表现资源以地图 Prefab 提供，不生成对应的 `.unity` 文件，也不使用 Unity SceneManager 管理空间切换。
SpaceSceneSystem 只管理空间切换和静态场景子模块；每个非 Space 实体自动装配 ClientModelComponent，独立持有自己的模型资源和加载状态。
GameSystem 基类统一维护 GameSystemState（Created / Initializing / Running / Stopping / Stopped），派生系统通过 State 读取生命周期状态。
GameInstance 仅更新 Running 系统，初始化和清理入口负责状态转换，派生系统不再保存额外的停止标记。
GameSystem 下边界明确的常驻模块统一称为 GameSubsystem，使用 AddGameSubsystem / GetGameSubsystem<T> 挂载和查询，
由所属系统驱动 Initialize / Update / UnInitialize，按注册顺序初始化和更新、逆序清理。
业务系统位于 Demo.Client/GameSystems，每个系统一个目录；SpaceSceneSystem 下包含主文件、Loading 和 Streaming 子目录。
SpaceLoadingSubSystem 和 SpaceStaticSceneStreamingSubSystem 均继承 GameSubsystem，由 SpaceSceneSystem 持有；前者管理切图流程、UI 和输入。
后者整张加载 ScenePrefabPath 指定的 Prefab，实例化到 Space.Root/StaticScene 下；后续流式策略在此模块扩展。
实体模型通过 ModelCmpt.LoadAsync(path) 异步加载，返回并通过 LoadHandle 公开 AssetLoadHandle；调用方使用 RegisterCompleted 订阅完成。
组件只管理加载、实例替换和资源释放，不引用 ClientSpace，不提供空间相关的 Prepare / Load / IsReady / Show / Release 重载。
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
LoadingInstance 位于 Demo.Client/GameSystems/SpaceSceneSystem/Loading，代表一次完整的切换空间流程，保存旧新空间及其全部成员的引用快照。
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
`Data/MMO/Excel/CharacterData.xlsx` 包含 CharacterID、PrefabPath、IconPath；1001～1004 分别对应 Warrior、Archer、Mage、Merchant。
Demo Avatar BasicInfo 的同步属性仅包含广播的 Name、CharacterID；新建角色默认 Warrior，名称为 Player- 加 Guid 的前六位，迁移恢复已有身份。
名字和角色编号暂按初始化后固定处理。MainPanel 在左上角显示本人的名字和配置头像，仅在显示或更换本人对象时读取，不监听身份属性变化。
ClientAvatarTransformComponent 在初始化、坐标 setter 和完整属性包应用后更新 Avatar Root；模型组件不依赖坐标组件。
当前 Npc 没有坐标属性，其模型使用默认坐标。
地图 Prefab 仅包含静态场景内容，相机和光照由客户端统一管理。
角色按需实例化，使用 `Visual/KingdomRig` 下的蒙皮骨骼。每个角色独立保存 Controller 和 Idle、Run、Hit、Jump、Death、Attack 六段动画。
Idle 根据各角色的鞋底高度调整 Hips 局部 Y 曲线，在平地上保持双脚着地。替换模型或调整骨架缩放时需重新检查整个待机循环。
跑步采用原地循环，角色位移由实体移动逻辑控制。ClientAvatarAnimationComponent 按本人移动或观察者插值后的水平位移更新 `Speed`。
Animator 的 `Speed` 大于 0.1 时跑步，小于 0.1 时待机；`Attack`、`Hit`、`Jump`、`Death` 为 Trigger。
死亡状态没有出口；重生时由业务显式重置 Animator。动画不驱动实体根位移，Jump 只抬升 Visual，实际移动和碰撞由业务控制。

实体框架从 `DE.Client.Foundation/Entities/ClientEntity` 开始派生，组件从 `ClientEntityComponent` 派生。
客户端独立维护生命周期、组件集合和 EntitySerializer。
GameInstance.Root 下建立 EntityRoot，所有实体 Root 按 `[实体实际类型名][Guid]` 命名并平铺挂载，身份恢复后刷新名称。
ClientEntityFactory 初始化时接收 EntityRoot.transform，并在创建本人和观察者时传入实体；实体自行创建和销毁 Root，GameInstance 不维护根节点实体集合。
空间成员关系不改变实体根节点父级；地图表现由 GameSystem 挂在对应 Space.Root 下，资源仍由系统管理。
框架在鉴权初始化前反射扫描 `ApplicationRoot.RegisterGameplay` 注册的业务程序集，自动发现 Avatar、PlayerAvatar、Space 和 Npc。
`ClientMMOAvatar : ClientAvatarWithMovement` 对应 `ServerMMOAvatar`，用于观察者实体。
`ClientMMOPlayerAvatar : ClientPlayerAvatarWithMovement` 仅由登录流程创建本人，两个业务分支通过相同的 BasicInfo 组件属性复用协议。
`ClientMMOSpace` 继承 `ClientSpaceWithMovement`，对应 `ServerMMOSpace`。本人直接处理逻辑入场，表现加载由 GameInstance 下的 GameSystem 负责。
普通 Avatar 与 PlayerAvatar 分别从 ClientAvatar、ClientPlayerAvatar 发现，普通分支排除本人类型；没有业务类型时回退到对应框架类型。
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
`ServerAvatar` 和 `ServerSpace` 默认开启 `AutoSyncProperty`。每个 Game 统一按 100 ms [同步脏属性](../Docs/ServerArchitecture.md#快照增量同步与存档)。
会话就绪后，本人无需进入 Space 即可接收 Owner 补丁。其他 Avatar 的公开属性按可见性分发，空间公开属性对全部已入场成员可见。
不创建运行时属性 metadata、反射或读写委托；暂不支持数组、List、Dictionary 等容器属性，不支持的字段类型在编译期报错。
Profile 区分 Owner、Observer、Migration；Mode 区分 Snapshot、Patch。Owner 同时接收 ClientServer 和 AllClients，Observer 接收 AllClients。
Snapshot 恢复状态；服务器 setter 仅按属性路径标脏，发送时由 SG 读取当前字段，每个属性只发送最新值，发送后清空脏集合，暂不处理发送失败或重试。
不记录中间值，不保证跨属性变化顺序；本地回调仍逐次执行。RPC 与属性同步不保证相互顺序，服务器没有接收 Patch 的入口。
客户端依赖有序传输按包和记录的接收顺序应用，不维护同步基线，不去重或检查序号缺口。
无空间时直接应用本人快照并接收 Owner 补丁。真正入场时先建立空间引用，再应用入场 RPC 中的 Owner 快照。
接收端先完整校验，再重新解析并直接赋值后备字段，不触发属性回调；业务通过 `OnPropertiesApplied` 读取本次属性状态更新，不将其作为逐次变化事件。
Owner / Observer 跳过未知节点；`Guid` 必须存在，Migration 严格要求完整且兼容的服务端状态。
双端 Transform 组件直接操作 `Position` 和 `Rotation` 属性，使用共享数学类型，属性访问器由 SG 生成。
