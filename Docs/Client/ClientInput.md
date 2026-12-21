# 客户端输入系统与 UI 开发规范

新增界面时，先判断**界面显示期间，玩家能否继续移动或控制镜头**。需要独占输入的界面挂 `UIActionSet`，允许操作角色的 HUD 保持普通 UGUI 组件。是否需要快捷键是另一个独立的选择。

| 界面 | 在哪里挂 `UIActionSet` | 交互方式 | 现有示例 |
| --- | --- | --- | --- |
| 独占页面 | 页面根节点，即使没有快捷键也要挂 | 按钮、输入框，按需绑定快捷键 | [MMO 登录页](../../Client/MMO/Assets/Demo/Scripts/Demo.Client/UI/Panel/Login/LoginPanel.cs)、[MOBA 大厅](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/LobbyPanel.cs) |
| 独占弹窗 | 仅挂在弹窗根节点，随弹窗一起启停 | 背景拦截点击，弹窗内处理确认和关闭 | [MMO 地图列表](../../Client/MMO/Assets/Demo/Scripts/Demo.Client/UI/Panel/Main/MainPanel.cs)、[MOBA 画质弹窗](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/GraphicsDialog.cs) |
| 常驻 HUD | 不挂。需要独占的子菜单单独挂 | 按钮走 UGUI，摇杆等持续操作交给玩法控制器 | [MOBA 战斗面板与离房菜单](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattlePanel.cs) |
| 纯展示层 | 不挂 | 装饰图片和文字关闭 `raycastTarget`，保留底层操作 | 角色头顶信息、性能读数 |

## 输入从哪里来

两个工程都使用 Unity Input System。公共层管理输入许可、焦点、动作副本和指针。MMO、MOBA 各自维护界面、动作资源、默认按键和业务回调，互不引用。

| 输入来源 | 处理路径 | 适用场景 |
| --- | --- | --- |
| 鼠标、触摸、键盘或手柄导航 | `EventSystem` → `PlayerInputModule` → UGUI 控件或指针事件 | 点击、滚动、文本提交、拖动 |
| 界面快捷键 | 项目动作 → 栈顶 `UIActionSet` → 与按钮相同的回调 | 刷新列表、确认、准备 |
| 玩法动作 | 项目动作 → `PlayerInputActions` → 项目输入系统或控制器 → 移动、镜头 | 持续移动、旋转、缩放 |
| 调试开关 | `Debug/ToggleGM` → `InputModule` → GM 面板 | 在页面或玩法期间打开、关闭控制台 |

[PlayerInputModule](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/UI/PlayerInputModule.cs) 由 `UIModule` 安装，使用默认 UI 动作分发事件。业务页面沿用场景的 `EventSystem`，无需额外创建输入模块或为每个按钮配置动作。

### 动作、动作组与绑定

**动作**表达玩家意图，例如刷新房间列表。**动作组**（Action Map）组织相关动作，代码用 `组名/动作名` 定位，例如 `Lobby/Refresh`。**绑定**把设备控件映射到动作，例如 F5。修改默认按键时，在所属工程的 Input Actions 编辑器中修改绑定。

| 项目 | 动作资源与代码入口 | 启用时机 |
| --- | --- | --- |
| MMO | [DemoInputActions](../../Client/MMO/Assets/Demo/Asb/Input/DemoInputActions.inputactions) · [InputSystem](../../Client/MMO/Assets/Demo/Scripts/Demo.Client/GameplaySystems/Input/InputSystem.cs) | 初始化时允许 `Gameplay`，登录页和地图弹窗显示时暂停。当前 UI 使用原生控件事件 |
| MOBA | [MobaInputActions](../../Client/MOBA/Assets/Moba/Asb/Input/MobaInputActions.inputactions) · [MobaInputSystem](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Input/MobaInputSystem.cs) | `Login`、`Graphics`、`Lobby`、`Room` 中的快捷键由界面逐个绑定。本地战斗控制器启停 `Battle` |

两个项目都单独绑定 `Debug/ToggleGM`。MOBA 的 F5 同时绑定了 `Login/SignIn`、`Lobby/Refresh`、`Room/ToggleReady`。同一时刻只有栈顶界面订阅并启用自己的快捷键，所以 F5 在这三个页面分别执行登录、刷新、切换准备状态。

### 谁持有动作

1. 应用启动时，`ApplicationRoot` 先初始化 `UIModule`，再初始化 [InputModule](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Framework/PlayerInput/InputModule.cs)。后者跟踪窗口焦点、独占界面和鼠标捕获。
2. 每次创建游戏会话，项目输入系统通过 `AssetModule` 加载本项目的动作模板，调用 `CreateActions(template, gameplayMap)` 创建 [PlayerInputActions](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Framework/PlayerInput/PlayerInputActions.cs) 运行时副本。项目指定玩法组，调用 `BindGM` 绑定调试开关。
3. 界面借用副本中的动作。项目输入系统或战斗控制器用 `SetEnabled` 表达玩法是否需要输入。界面无需手动启停玩法组，也不负责销毁动作。
4. 退出会话时，先关闭面板、解除业务订阅并结束持续操作，再由项目输入系统 `Dispose` 动作副本，最后释放模板句柄。新会话重新取动作，禁止把旧动作或回调缓存到静态字段。

## 当前谁能接收输入

[面板栈](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/UI/UIModule.PanelLayer.cs) 管理页面的显示、隐藏和返回。[输入栈](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/UI/UIActionSet.cs) 只登记已启用的独占界面。一个 HUD 可以在面板栈顶，同时让输入栈保持为空。一个弹窗也可以留在当前页面上方，独立接管输入。

| 条件 | 框架行为 |
| --- | --- |
| 窗口失焦或任一来源禁止全局输入 | 暂停 UI 分发和玩法动作，释放鼠标捕获。GM 开关也受限 |
| GM 面板打开 | GM 保持栈顶，即使网络回调切换了下层页面。编辑 GM 命令时仍可用反引号关闭面板 |
| 普通独占界面打开 | 栈顶启用快捷键和自身 `CanvasGroup` 的交互与射线检测。下层动作集停用，玩法暂停 |
| UGUI 或 TMP 输入框正在编辑 | 保留控件交互和原生提交，暂停玩法与普通快捷键，不能从业务输入框打开 GM。仅选中输入框不等于正在编辑 |
| 没有独占界面，也没有编辑文本 | 全局允许且窗口有焦点时，按业务许可恢复玩法。常驻 HUD 仍能接收点击 |

**区分三个许可。** [UIModule.CanPlayerInput](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/UI/UIModule.PlayerInput.cs) 只汇总全局限制。`InputModule.CanReadInput` 还要求窗口有焦点、输入栈为空且没有编辑文本。`PlayerInputActions.CanReadInput` 再要求动作副本有效、业务已启用玩法。移动和镜头从项目输入入口读取最终结果。

切图等需要同时禁止 UI 和玩法的流程使用 `SetPlayerInputEnabled(source, false)`。每个来源占用独立的 0～63 位索引，重复设置同一来源不计数。完成或中断时只解除自己的限制。显示 Loading 本身不会锁输入，详见[全局许可与释放示例](../../Client/README.md#loading-与玩家输入)。普通弹窗使用输入栈，全局禁用会连弹窗本身一起禁用。

### 移动时打开地图，再打开 GM

| 操作 | 输入栈（从底到顶） | 结果 |
| --- | --- | --- |
| 进入 MMO 主界面 | 空 | HUD 按钮和角色移动可同时使用 |
| 点击 Map | 地图列表 | 暂停移动和镜头，释放鼠标捕获，列表外的点击由遮罩接收 |
| 按反引号 | 地图列表 → GM | 地图列表保留显示，GM 接收命令 |
| 关闭 GM | 地图列表 | 恢复地图交互，玩法仍暂停 |
| 点击列表外关闭地图 | 空 | 若其他许可满足，恢复玩法。转动镜头需要重新按下右键 |

切换输入层时，框架清理旧指针和选中项。若正在分发事件，清理推迟到本次分发结束。恢复 UI 分发前会等待主触点和鼠标左键释放。键盘或手柄自动导航把焦点移到独占界面之外时，`PlayerInputModule` 会在本轮分发后清除该选中项。

暂停期间的按键事件不会补发，连续轴恢复后读取设备当前值。暂停玩家操作期间，网络、加载和对局逻辑继续运行。

## 新界面接入步骤

### 1. 确定独占范围和生命周期

- [PanelBase](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/UI/PanelBase.cs) 在 `Awake` 中调用一次 `Bind()`。在这里查找控件、添加一次 `UIActionSet`、绑定固定按钮和快捷键。预制体已有组件时直接获取。
- `OnShow` 刷新数据和按钮可用状态。返回旧页面会再次调用它，重复执行 `Bind` 会让一次操作多次触发。按显示周期订阅的业务事件在 `OnHide` 对应解除。
- `UIActionSet.OnEnable` 自动入栈，`OnDisable` 自动退出。弹窗用 `SetActive` 控制显隐。仅把透明度设为零会继续占用输入。动态弹窗关闭时先停用再销毁，所属页面隐藏时同步关闭。
- 弹窗覆盖 HUD 时提供铺满交互区域、开启 `raycastTarget` 的背景。透明背景也能拦截点击。输入栈只管理注册的动作集，普通 HUD 仍需要遮挡。
- 如果底层页面本身独占输入，把新弹窗放到独立层，例如 `DialogLayerNode`。底层 `CanvasGroup` 停用后，其子节点也会失去交互。普通 HUD 可直接挂载独占子菜单。

### 2. 选择按钮、快捷键或文本提交

只需点击的按钮直接使用 `onClick.AddListener`。需要快捷键时，先在本项目的界面动作组增加 Button 动作，再由项目输入系统通过 `FindAction("组名/动作名")` 暴露具名属性。界面调用 `UIActionSet.Bind(action, button, execute)`，一次绑定同时覆盖点击和快捷键。

例如，MOBA 在 `MobaInputSystem` 中提供刷新动作。

```csharp
internal InputAction Refresh => Actions.FindAction("Lobby/Refresh");
```

以下片段摘自 MOBA 大厅的 `Bind()`，省略其他控件。刷新按钮和 F5 共用同一条请求路径，创建房间只接受按钮操作。

```csharp
_layout = PanelLayout.Attach(gameObject);
var actions = gameObject.AddComponent<UIActionSet>();
_roomName = _layout.Find<TMP_InputField>("RoomName");

_layout.Find<Button>("Create").onClick.AddListener(
    () => _layout.ShowResult(Player.CreateRoom(_roomName.text)));
actions.Bind(Game.Input.Refresh, _layout.Find<Button>("Refresh"),
    () => _layout.ShowResult(Player.RequestRoomList()));
```

- `Bind` 已注册按钮点击，无需再为同一操作添加 `onClick`。快捷键会检查按钮是否启用、可交互以及当前是否正在编辑文本。请求中或条件不足时更新按钮的 `interactable`。
- 文本提交用输入框的 `onSubmit`，与提交按钮调用同一业务方法。该方法要检查提交条件，因为输入框提交不经过按钮。例如大厅的 `Rename()` 会检查 `_rename.interactable`。
- 一个界面内避免给同一按键配置多个同时生效的操作。界面快捷键与玩法动作分组维护，避免随玩法组一起启停。面板中不轮询物理按键、不临时创建 `InputAction`、不自行启用整个动作资源。
- 页面负责显示和收集用户意图。房间请求交给[玩家对象](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/ClientMOBAPlayerAvatar.Room.cs)，由业务层处理身份、状态和 RPC。

### 3. 持续操作要有取消路径

摇杆、拖动和小地图观察可能在抬手之前失去输入。MOBA 的 [BattleGestures](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleGestures.cs) 和 [BattleInputController](../../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/BattleInputController.cs) 分别处理手势和玩法控制。

1. 按下时检查控制器许可，记录负责该操作的 `pointerId`。拖动和抬起只处理对应指针，允许摇杆与小地图分别使用不同触点。
2. UI 处理坐标、触点和视觉反馈。控制器计算移动方向、死区和镜头操作，业务输入系统负责生成移动指令。
3. 控制器订阅 `PlayerInputActions.Cancelled`。已启用的玩法组失去许可时，停止镜头拖动并通知手势层清除指针、复位摇杆、结束观察。界面停用和解绑也要释放仍在进行的操作，不能只依赖 `OnPointerUp`。
4. 解除绑定时移除订阅，确保再次进场不会操作上一局的控制器。MMO 的鼠标锁定与释放统一走项目输入系统的 `SetMouseLookEnabled`。

## 提交前自查

- [ ] 页面类型与独占范围一致。HUD 不抢占玩法，弹窗能挡住下层点击，关闭上层后只恢复当前应接收输入的界面。
- [ ] 动作资源和界面都属于当前 Demo。按钮与快捷键共用业务入口，按钮不可用时快捷键也不可用。
- [ ] 输入文字时不会触发页面快捷键或角色操作，回车只提交一次。页面反复显示不会积累监听。
- [ ] 打开 GM、失焦、切图或退出会话时，拖动、摇杆、镜头捕获和业务订阅都有对应的清理路径。
