# 客户端程序集

Unity 工程位于 `Demo`，框架源码位于 `Demo/Assets/DEFramework/Scripts`。

| 程序集 | 职责 | 依赖方向 |
| --- | --- | --- |
| `DE.Client.Foundation` | 与游戏类型无关的核心功能：应用架构、资源、日志、网络、UI、输入、Entity、鉴权、GM 和摄像机 | 依赖共享程序集、Cinemachine 和 Input System，不依赖 Features 或项目业务 |
| `DE.Client.Features` | 某一类游戏可以复用的功能，例如移动控制、特定类型的镜头策略 | 依赖 Foundation 和双端共享程序集 |
| `DE.Client.Editor` | 框架的 Unity 编辑器工具 | 依赖 Foundation，仅在 Editor 编译 |

`Demo` 是保留的 Unity 工程目录名。`Assets/Scenes/Runtime.unity` 只放置框架入口、相机、光照和 EventSystem。
默认 `FrameworkGameInstance` 注册 `EntityUpdateSystem`，不打开业务界面，不发起登录，不加载具体的模型或场景。

项目可在 `BeforeSceneLoad` 时调用 `ApplicationRoot.RegisterGameplay`，提供自己的程序集和 `GameInstance` 工厂。
自定义实例负责注册所需系统和处理旧空间清理，详见[客户端启动](../Docs/ClientStartup.md)。
业务资源和程序集应独立于 `Assets/DEFramework`，保留框架依赖方向和脚本 GUID。
修改程序集后在 Unity 刷新资源并重新生成 IDE 工程，再构建 `Demo/Demo.sln`。

## Login 接入

AuthModule 默认向 `http://127.0.0.1:4100/api/auth` 提交带 GUID `requestID` 的鉴权请求。
唯一 Login 进程完成鉴权、固定 Account → Gate 路由和 Gate 会话预留，返回公开 KCP 地址、SessionId、conv 及一次性 admissionToken。
客户端携带 32 字节令牌执行 v2 握手，随后发送不含账号的 4 字节 v2 LoginReq；Gate 从预留中取得账号，继续既有 Avatar 登录及接管流程。
LoginUrl 可配置，客户端不再枚举 Gate 或访问 Gate 的 HTTP 鉴权端口。协议、超时和集群开放顺序见 [客户端启动注册](../Docs/ClientStartup.md)。

## Loading 与玩家输入

`UIModule.Loading.cs` 管理 Loading 实例。`LoadingLayer` 的排序为 350，位于 NotificationLayer（300）上方、ScreenTransferLayer（400）下方；
转场遮罩可以覆盖 Loading。每次打开的视图直接挂在 LoadingLayer 下，不增加 LoadingRoot 或 InputBlocker，不参与 Panel 栈。

`ShowLoading(LoadingRequest request)` 同步取得 Prefab 并创建实例，返回 `ILoadingView`。
请求包含 `ResourcePath` 和可选的 `object Args`；资源路径沿用 AssetModule 的逻辑路径，业务可为 Args 定义专用类型。
Prefab 的根节点必须有 RectTransform，且恰好有一个实现 ILoadingView 的 MonoBehaviour。

```csharp
// 先在此路径制作业务 Prefab，并在根节点挂载 LoadingViewBase 或业务派生视图。
var request = new LoadingRequest("Project/Asb/UI/Loading/Loading.prefab");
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

UIModule 在项目的 EventSystem 上安装 PlayerInputModule，并保留原 StandaloneInputModule 的输入配置；清理时恢复原来启用的模块。
Awake 阶段只记录旧模块，接管延后到 PlayerInputModule.Start，确保场景模块已完成 OnEnable 并缓存 EventSystem。
只有 EventSystem 已激活的旧模块才执行 DeactivateModule，清理时仅恢复实际由本次接管禁用的模块。
该模块约束触屏、鼠标和键盘／手柄导航，禁止输入时清理按下、拖动、悬停和选中状态，不补发点击或提交。
禁用期间的输入不排队，尚未抬起的触屏输入需先释放再接受新触摸。
输入许可由底层输入模块统一检查，业务消费经过筛选的输入，不在各个按钮、GM 命令或游戏逻辑中独立判断。
其他底层输入模块可订阅 PlayerInputEnabledChanged 清理持续输入状态。
InputModule 由 ApplicationRoot 在 UIModule 之后初始化，封装 UI 输入许可、窗口焦点及鼠标捕获。
玩法动作通过 `InputModule / PlayerInputActions → Unity Input System` 查询，不直接读取设备。
Input System 使用 1.11.2，以兼容当前 Cinemachine 3.1.8 使用的输入 API；Active Input Handling 设为 Both，保留旧 UI 模块和 GM 输入。
安装或修改 Active Input Handling 后需要重启 Unity 编辑器；刷新资源并重新生成 IDE 工程后再执行客户端编译。
`DE.Client.Foundation/Framework/PlayerInput` 与 Camera 同级；InputModule 管理动作实例集合和应用级输入状态，PlayerInputActions 复制业务模板并消费应用输入许可。
禁用或失焦立即停用动作，恢复后连续轴按当前设备状态读取，不回放禁用期间的事件。

具体动作和绑定由业务层提供。创建的 `PlayerInputActions` 应在所属系统清理时释放。

## 摄像机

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
