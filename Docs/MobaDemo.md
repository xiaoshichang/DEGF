# MOBA Demo

MOBA 已接入登录、大厅和 5v5 自定义房间。房主开局时，服务器将空位补为 AI，所有客户端按同一个 `BattleId` 和十席阵容运行战斗驱动。
开局后进入[单路地图](MobaNavigation.md)。双方共用固定视角，蓝方基地在左下，红方基地在右上。金色外圈标记本人，蓝红内圈表示阵营。真人可以控制自己的英雄，AI 当前在出生点待机。

启动 [MOBA 集群](../README.md) 后，打开 [Runtime 场景](../Client/MOBA/Assets/Scenes/Runtime.unity) 登录。
本地配置关闭数据库时，账号和密码都需非空。登录后可在大厅顶部的 `Player Name` 输入名字，点击 `Rename` 或按回车提交。
房主创建房间后，其他玩家可用不同账号登录、刷新列表并加入。
每位真人都要选角并就绪，包括房主。只有房主一人时也能开局，其余 9 席由 AI 补齐。

## 真机登录

MOBA 只启用 Input System Package (New)。UGUI 通过共享的 PlayerInputModule 分发事件，摇杆和小地图各自跟踪按下时的指针。
Android Debug 包在登录页的 `Login server` 中预填场景地址。手机与电脑在同一局域网时，填入运行集群的电脑 IP 即可。
也可填写 `主机:端口` 或完整的 HTTP / HTTPS 鉴权 URL。只填主机会沿用场景的协议、端口和路径，默认是 HTTP、14100 和 `/api/auth`。
清空输入框后登录会恢复场景地址。手动指定的地址仅用于当前登录请求，不写入场景或本地配置。Release 包需使用 HTTPS。

手动覆盖登录地址时，若 Login 返回回环 Gate 地址，客户端使用本次登录主机和服务端分配的 KCP 端口。
其他 Gate 地址仍按服务端返回值连接。默认本地集群需要手机能访问电脑的 TCP 14100 及 UDP 14000、14001。

## 画质和目标帧率

仅在登录页可点击右下角 `GRAPHICS` 或按 F2 打开设置。选择画质和帧率后点 `Apply` 或按 F10 保存，`Cancel` 或 Esc 放弃修改。`Reset` 将待应用选项恢复到推荐值。

[公共画质模块](../Client/README.md#应用画质) 应用 [MOBA 推荐策略](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/MobaQuality.cs)。硬件分级是初始估计，尚未逐机校准。未识别的 GPU 默认按 Medium 推荐。Android 可选 30、60 FPS，Windows 可选 30、60、120 FPS 或 VSync。仅渲染帧率受设置影响，战斗逻辑保持 30 Hz。

| 设备等级 | Android 首选 | Windows 首选 |
| --- | --- | --- |
| Low | Low 30 | Low 60 |
| Medium | Medium 30 | Medium 60 |
| High | High 60 | High 60 |
| Ultra | High 60 | Ultra 120 |

[画质档位](../Client/MOBA/ProjectSettings/QualitySettings.asset) 对应各自的 [URP 配置](../Client/MOBA/Assets/Settings)。下表的缩放指 3D 渲染比例，纹理限制为全局 Mipmap 跳过的最高层数。Android 各档关闭实时阴影、HDR 和附加光源，Windows 各档保留实体实时阴影。

| 画质 | Android 缩放 / MSAA | Windows 缩放 / MSAA | 纹理限制 Android / Windows |
| --- | --- | --- | --- |
| Low | 0.65 / 关闭 | 0.8 / 关闭 | 2 / 1 |
| Medium | 0.8 / 关闭 | 0.9 / 2× | 1 / 1 |
| High | 0.9 / 2× | 1.0 / 4× | 1 / 1 |
| Ultra | 1.0 / 4× | 1.0 / 4× | 0 / 0 |

编辑器和开发包可随时用 `quality.info` 查看设备、分级依据和当前设置。`quality.level High`、`quality.fps 60` 和 `quality.reset` 仅在登录页可用，执行后立即应用并保存。桌面端 `quality.fps 0` 表示跟随显示器。

Android 玩家和 AI 英雄共用 [HeroShadow 材质](../Client/MOBA/Assets/Moba/Asb/Map/HeroShadow.mat)。
脚底的柔边椭圆随英雄根节点移动，位于阵营圈内。进行真机性能对比时，在相同镜头和阵容下查看 Profiler 的整帧耗时和 `MainLightShadow` 阶段。

## 操作配置

[MOBA 动作资源](../Client/MOBA/Assets/Moba/Asb/Input/MobaInputActions.inputactions) 由 [MobaInputSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Input/MobaInputSystem.cs) 随会话加载和释放。
登录、画质弹窗、大厅和房间各自绑定快捷键。编辑文本时保留输入框提交，暂停普通快捷键。大厅和房间按钮通过玩家对象发起请求。
战斗 HUD 与 Battle 动作组共存。展开离房菜单或 GM 面板会立即取消当前技能手势、松开摇杆、结束小地图观察并停止镜头拖动，对局继续运行。

## 编辑器手游操作

[M5-01～09](MobaDevelopmentPlan.md#m5-手游化与流畅移动) 已接入横屏战斗界面、摇杆移动和镜头观察。在 Unity Game 视图选择 16:9 或更宽的横屏比例，登录和房间文本仍用键盘输入。

| 操作 | 效果 |
| --- | --- |
| F5 | 登录界面提交登录，大厅刷新房间列表，房间内切换准备状态 |
| Page Up / Page Down | 在大厅翻页 |
| 左键在左下区域按住并拖动 | 按下处为摇杆中心。拖出死区后按屏幕方向全速移动。回中、释放或失焦时停止，恢复焦点后重新按下 |
| 左键按住或拖动小地图 | 小地图紧贴安全区左上角。蓝、红框头像区分阵营，本人头像用金框置顶，浅色框表示镜头视口。按住查看对应位置，松手后用 0.15 秒平滑回到正在移动的本人。再次按下可中断回跟 |
| 按住小地图右侧的本人头像 | 显示[自身属性](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleAttributePreview.cs)，松开原触点或失焦即收起。生命和法力显示当前值与上限，其余 12 项显示有效值，时间为秒，距离为米 |
| 右下角 `ATK` | 松手提交普攻，服务器保留有效锁定或自动选敌。直接点击英雄不会发起普攻 |
| 右下角 `1`、`2`、`3` | 按[各槽操作提示](#战斗技能操作)点按、拖动或按住。一次只处理一个技能手势，可同时使用移动摇杆 |
| 右上角 `MENU` → `Leave Room` | 结束当前对局并离房 |

[触点处理](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleGestures.cs)按落指区域分配手势，拖过其他区域不换手。
[战斗输入控制器](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/BattleInputController.cs) 按镜头朝向换算摇杆方向，写入 `CurrentBattle.Input.StickDirection`。起步、转向和停止才提交[移动指令](Protocol/MobaBattleInput.md#移动与停止)。小地图观察不改变移动方向。
[战斗镜头](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Camera/BattlePresentationCamera.cs)偏航 45°、俯角 55°。沿世界 X 轴的单路在画面中由左下通向右上，切换阵营不翻转。
[战斗面板](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattlePanel.cs)在镜头更新后刷新[英雄头顶状态牌](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleHeroBillboards.cs)。本人名字为金色、血条为绿色，其他英雄的名字和血条按阵营显示蓝色或红色。所有英雄的血条下方都有一条蓝色法力条，按当前法力与法力上限的比例显示。死亡时两条资源条一起切换为复活倒计时。状态牌和属性详情不拦截触摸。

头顶血条与头像详情使用相同的分段显示。生命右侧依次是灰白色通用盾、橙色物理盾、紫色魔法盾。同类护盾合并显示，分段位置固定，吸收顺序仍由结算系统决定。整条以最大生命和当前生命加护盾总量中的较大值为刻度上限。联机和回放都按当前播放时刻的快照刷新。
[小地图](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleMinimap.cs)按局从 [MNAV v2](MobaNavigation.md) 的原始地形和净空面采样绘制，按相同的偏航角旋转。双方英雄头像裁成圆形并保持正向，跟随场景中的显示位置，靠近时允许重叠。头像、镜头四角的地面投影和按住观察共用底图坐标。

没有触控手势且菜单关闭时，滚轮缩放，中键拖动镜头，空格恢复跟随。右键点地和 S 键不再控制英雄。
斜推向墙时英雄面朝摇杆方向沿墙滑动。正顶墙或卡角时停住，转离即可继续。摇杆回中时允许[自动追击](#追击与移动控制)。
联机战斗默认开启[本人移动预测](MobaNetworkTiming.md#本人寻路与移动预测)和[本人表现平滑修正](MobaNetworkTiming.md#本人表现平滑修正)。
Unity 编辑器或开发构建中可通过[战斗 GM 指令](#战斗-gm-指令)控制预测、平滑、自适应缓冲大小调节和网络面板。

## 战斗 GM 指令

进入联机战斗，按反引号（` BackQuote `）打开客户端 GM 控制台，输入 `battle.debug.net on` 后按回车，再按反引号收起控制台。输入 `search battle.debug.` 可查看可用命令。

| 指令 | 默认 | 作用 |
| --- | --- | --- |
| `battle.debug.prediction on` / `off` | 开 | 本人移动预测和普攻起手预演。关闭后本人按权威状态播放，建议执行帧为 0 |
| `battle.debug.smoothing on` / `off` | 开 | 本人表现平滑修正。关闭可直接观察预测校正跳变，逻辑仍立即校正 |
| `battle.debug.Adaptive on` / `off` | 开 | 自适应缓冲大小调节。关闭后上下行目标固定为各 1 帧，继续统计 |
| `battle.debug.net on` / `off` | 关 | 显示或隐藏全屏半透明网络面板。关闭只释放面板和曲线历史 |
| `battle.debug.trace on` / `off` | 关 | 在当前对局记录本人移动，关闭时导出最近 8192 个表现样本的 CSV。离开战斗前执行关闭 |
| `battle.debug.properties` | 手动 | 发起一次属性同步检查。需要编辑器或开发包连接 Debug 服务端，并已收到本人所在对局的权威帧 |

### 实际属性与资源修改

以下命令需要 Unity 编辑器或开发包连接 Debug 服务端。执行 `search battle.attr.` 或 `search battle.resource.` 查看命令。
服务器从当前对局和发起者的主控关系取得英雄。[修改命令](../Server/MOBA/Moba.Server/Battle/BattleAttributeCommands.cs)调用正式属性和资源接口。控制台回执只提供结果，客户端通过下一次权威快照获得变化。

| 示例 | 效果 |
| --- | --- |
| `battle.attr.add MaxHealth AddBase 500` | 增加 500 最大生命，不补当前生命。回执给出新句柄，例如 `Handle=1` |
| `battle.attr.add MaxHealth MultiplyAdditive 0.03` | 最大生命提高 3%，先加固定值再计算百分比 |
| `battle.attr.add MoveSpeed MultiplyAdditive 0.3` | 加速 30%，静止期间也同步新移速 |
| `battle.attr.add MoveSpeed MultiplyCompound 0.55` | 减速 45%，多个减速取最低的剩余倍率 |
| `battle.attr.add AttackRange AddBase 1.5` | 普攻射程增加 1.5 米，联动攻击圈与追击停步距离 |
| `battle.attr.add CollisionRadius MultiplyAdditive 0.3` | 战斗碰撞半径和模型体型增加 30%，寻路半径保持不变 |
| `battle.attr.add AttackSpeedBonus AddBase 0.3` | 攻速加成增加 30 个百分点，联动普攻间隔 |
| `battle.attr.update 1 MaxHealth AddBase 800` | 将句柄 1 的修正替换为增加 800 最大生命，保留其他句柄 |
| `battle.attr.remove 1` | 撤销句柄 1 的修正 |
| `battle.attr.list` | 查询该英雄的 16 项实际属性与生效修正，区分 GM 与玩法句柄 |
| `battle.resource.damage 100` | 直接扣除 100 生命，不经过抗性和护盾 |
| `battle.resource.heal 100` | 按受治疗倍率结算，回执显示实际治疗与溢出 |
| `battle.resource.spendMana 100` | 尝试消耗 100 法力，不足则整笔失败 |
| `battle.resource.restoreMana 30` | 回复 30 法力，最多到上限 |

`battle.attr.add` 参数依次为属性名、运算名和数值，每次添加独立的一组修正。`update` 和 `remove` 用回执或列表中的实际编号，只能操作本局当前主控英雄上由 GM 创建的句柄。无效编号直接报错。
数值最多四位小数，允许的属性与运算组合见[属性写入规则](MobaHeroAttributes.md#运行时读写)。资源命令使用正整数。直接扣至 0 生命后普通治疗和回蓝均停止，8 秒后复活。

### 生命结算与普通复活

[结算系统](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/BattleSettlementSystem.cs)在移动后按入队顺序逐笔结算。来源可在命中前死亡。伤害类型决定抗性与护盾，`Damage.*` 标签标识本次伤害的来源和特征。免疫先于格挡，格挡消耗首个匹配项。空过滤条件命中所有伤害，多个条件中任一匹配即生效，父标签可匹配子标签。

1. 物理取护甲，魔法取魔抗，本次有效抗性最低为零。原始量乘 100 再除以 100 加有效抗性，向下取整。真实伤害直接向下取整。
2. 先消耗对应类型盾，再消耗通用盾。真实伤害仅消耗通用盾。同类按到期秒数、加入次序消耗。结果保留每个盾的句柄、来源、吸收量和破碎标记。
3. 剩余伤害最多扣到零。普通治疗按受治疗倍率修正后向下取整，分别记录实得和溢出。待死亡和死亡目标不再接受伤害或治疗。
4. 首次致死先检查[回生灵幡](#华佗)。未被拦截时立即锁定来源，队列结束后只确认一次死亡。清除当前动作、方向、按住、追击、护盾、临时防御和其他英雄对该单位的锁定，关闭碰撞。8 秒后沿用原实体、席位、主控和 GM 修正，在出生位置与朝向恢复到当前生命和法力上限。复活不触发普通治疗或回蓝飘字。

以下 Debug GM 使用局内实体 ID，来源为当前主控英雄。修改在下一逻辑步结算。输入伤害量或治疗量最多四位小数，时长单位为秒。用 `battle.life.show` 查看最近一次伤害和治疗结果。

| 命令 | 作用 |
| --- | --- |
| `battle.damage 7 physical 155 10` | 物理伤害 155，穿透 10。类型可用 physical、magical 或 true，穿透默认 0 |
| `battle.damage 7 physical 90 0 Damage.Source.BasicAttack` | 传入普攻标签，多个标签用英文逗号分隔 |
| `battle.defense.add 7 State.Block 3 Damage.Source.BasicAttack` | 3 秒内格挡下一次普攻。使用 State.DamageImmune 可持续免疫，省略过滤条件则匹配所有来源 |
| `battle.heal 7 119.5` | 按命中时受治疗倍率计算 |
| `battle.buff.list 7` | 按持有者的局内实体 ID 查询生效中的 Buff，包含实例 ID、来源、技能、动作、起止时间和层数 |
| `battle.shield.add 7 magical 60 5` | 增加 5 秒的 60 点魔法盾。类型可用 physical、magical 或 universal |
| `battle.shield.list 7`、`battle.shield.remove 7 1` | 查看明细、移除目标上指定局部句柄的盾 |
| `battle.life.show 7`、`battle.life.kill 7`、`battle.life.respawn 7` | 查询生命阶段及结果、直接致死、提前复活 |

### 资源反馈验收

在两端都能看到同一英雄时，用 [GM 命令](#实际属性与资源修改)依次执行 `battle.resource.damage 200`、`battle.resource.heal 100`、`battle.resource.spendMana 100` 和 `battle.resource.restoreMana 30`。两端各按实际变化显示一次红色扣血、绿色治疗和蓝色回蓝数字。扣蓝和整秒自然回蓝只更新蓝条与法力值。所有飘字跟随英雄移动。扣血和护盾吸收的数字向右下方弹出，治疗和主动回蓝的数字向右上方弹出。再执行 `battle.debug.properties`，检查主动作开始、阶段切换、再次开始、空差异和结束，探针不会提交技能。

[同一步扣血回满](../Server/MOBA/Moba.Battle.Tests/Cases/Events/SameStepLossAndHealing.json)可以从 REPLAYS 打开。第 0.5 秒两个英雄的血条都保持满值，第一席有三条反馈，第二席有两条。拖过该时刻不补播，退回之前再播放应重新出现。暂停时反馈保持原进度，重开后旧局反馈应全部消失。

### 战斗技能操作

[按钮](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleAbilityButton.cs)按槽位读取本局技能配置。[本地控制器](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/BattleAbilityInputController.cs) 保存手势和预览，确认后提交[标准战斗指令](Protocol/MobaBattleInput.md#客户端发送)。本机预览施法范围，提交后显示服务器锁定和追击状态。张飞、太史慈、张角、贾诩、徐晃和左慈的十八个主动技能均已接入[技能节点图](#技能节点图)，其他英雄的主动技能目前只提交请求。

| 按钮提示 | 操作 |
| --- | --- |
| TAP、TOGGLE | 松手提交一次自身请求。独立开关以绑定的 Buff 是否存在表示开关状态 |
| MOVE | 松手使用当前摇杆方向，回中时沿本人逻辑朝向 |
| ENEMY、ALLY | 点击技能后点击场景英雄或头顶状态牌。选择友方时可以点击本人头像，平时按住头像仍查看属性 |
| PAIR | 依次选两名不同敌人。首个目标失效或离开射程时重新选择，第二个无效时保留第一个 |
| PLACE | 点击技能后点击地面。左下区域轻点选位置，拖过摇杆起步阈值改为移动，保留待选技能 |
| AIM | 拖动轮盘瞄准，松手提交。落点距离随拖动比例增加到技能射程。未拖出死区则放弃 |
| HOLD | 按下时锁定英雄朝向并提交开始，松手提交结束 |
| CHARGE | 按下开始，拖动调整目标，松手携带开始序号和最终目标提交。目标无效时取消，满蓄自动提交留给后续执行系统 |

拖入 CANCEL 后松手放弃，移出可继续调整。等待点选时可点 CANCEL 或原键退出，点其他键可切换。失焦、进入后台、设备断开和关闭面板会收回手势。只有已发出开始指令的操作需要向服务器发送取消。

[单位拾取](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/BattleAbilityTargetPicker.cs) 优先命中状态牌，再按屏幕距离和局内实体编号选取合法候选。场景按住时持续更新候选，拖动可调整选择，松手确认。超距单体按技能配置拒绝或追击，允许限制落点的技能预览有效点，提交原始请求点。

[目标标记](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Indicators/BattlePresentationIndicators.Targets.cs)跟随模型的最终显示位置。四角弧线表示候选，断续圆环表示本机已选或等待确认，实线圆环和向内箭头表示服务器锁定。双目标按 1、2 标出，确认后虚线改为实线。FAR 表示距离不足，CHASE 表示已由自动追击控制。数值为按权威位置计算的剩余直线距离，虚线只提示目标方向。按住 ATK 显示当前攻击距离，松手仍由服务器选敌。

[技能范围](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Indicators/BattlePresentationIndicators.cs)只随本机操作绘制。蓝色表示正常预览，琥珀色表示需要追击，红色表示非法或取消。位移、回旋和击退画理论路径，霹雳炮按本地蓄力进度扩大预览射程。实际射程按服务器确认的起蓄和松手时刻计算。

### 选敌 GM

使用 Unity 编辑器或开发包连接 Debug 服务端。进入联机战斗后，输入 `search battle.target.` 查看[命令](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Diagnostics/BattleDebugCommands.Targeting.cs)。先用 `show` 查看自己，再用 `list` 查看附近敌人。示例的实体编号和开始序号均需换成本局实际值。

| 示例 | 用途 |
|---|---|
| `battle.debug.ability` | 查看本机操作阶段、未确认队列长度和最近成功发出的能力指令、序号及参数。`AttackSeq`、`Target`、`Paused` 和 `ConfirmedAction` 分别表示预演输入、目标、本地停步和已确认的动作序号。打开 GM 面板会取消正在进行的手势 |
| `battle.target.show` | 查询主控实体、位置、射程、搜索半径、意图、移动控制、运动状态及追击失败原因。地面目标同时显示请求点和当前有效点 |
| `battle.target.list` | 按距离和 ID 列出普攻搜索圈内的合法敌人。远处已锁定的目标可能只在 show 中出现 |
| `battle.target.attack` / `battle.target.attack 7` | 自动普攻或点选局内实体 7，传入的编号不是英雄配置 ID |
| `battle.target.cast 1 7` / `battle.target.cast 2` | 提交技能 1 的单体目标或技能 2 的自身请求。独立技能只看本次回执，不占用待处理槽 |
| `battle.target.pair 3 7 8` | 貂蝉的连环计按顺序选择两个不同敌人 |
| `battle.target.point 2 10 5` | 太史慈的北海箭雨请求世界坐标 (10, 5) |
| `battle.target.direction 1 1 0` | 太史慈发起方向请求，张飞则按下据水横盾，记录回执中的开始序号 |
| `battle.target.begin 3` → `battle.target.point 3 10 5 100` | 诸葛亮按下霹雳炮，再用实际开始序号替换 100 松手提交落点 |
| `battle.target.release 1 100` / `battle.target.cancel 3 100` | 松开按住维持的技能，或取消指定开始序号的维持、蓄力请求 |

查询通过本人 Avatar 的只读 RPC 获取。其他指令使用正式 `ClientBattleInput.SendCommand` 和服务端输入队列。客户端的 `Submitted` 只表示已发送。Debug 服务端在处理非移动指令后向本人回送序号、指令结果和本次目标解析结果。按下蓄力、取消和结束维持不解析施法目标。请求被仲裁拒绝时，以 `Result` 为准。查询与排队输入并非同一时序，需要查看操作后的意图时先等对应序号回执。

指定远处敌人后用 `battle.target.show` 观察 `MovementControl=Chase`、路径编号、剩余拐点和距上次规划的秒数。到达后应为 `Status=Ready` 且意图序号不变。追击中推动摇杆，默认取消普攻，松手后不再追击。若先推动摇杆再发起普攻，转向应保留请求，松手后才追击超距目标。

### 同步机制检查

属性检查通过本人 Avatar 发送 `RequestBattlePropertyCheck`。服务端只接受对局 ID 和请求编号，主控英雄由会话解析，每局同时只执行一轮。
客户端收到起始帧后，检查一份 Full 和六份连续 Delta，再回读前六份历史，并检查每次预测校正或代理恢复后的本机组件。
控制台输出 `PASS` 或 `FAIL`、席位、起始帧、已收到的样本数和比较次数。请求超时、快照停止、帧类型错误或值不符会报告失败。
运行 `battle.debug.prediction off` 后可以再执行一次，检查本人按代理方式恢复的结果。

检查只写入调试专用属性，完成后还原默认值。离开对局或主控变更时终止。普通发行包和 Release 服务端不含调试字段，双端需使用匹配的[协议布局](Protocol/MobaBattleFrameSnapshot.md#玩法接入约定)。

摇杆半径为 88，起步半径为 14，回中半径为 9。与上次接受的方向夹角不足 1° 时只更新摇杆图形。慢转会累积角度，回中和松手始终立即提交零方向。

[开关指令](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Diagnostics/BattleDebugCommands.cs)也接受 `1` / `0`。重复设置相同值不重置当前状态。只影响当前客户端的本局战斗，局外执行不会改变下局默认值。普通发行构建不包含这些调试命令和面板。

[网络面板](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleNetworkPanel.cs)挂在 `DebugInfoLayer` 的第一个子节点位置，覆盖业务 UI，位于性能读数和 GM 控制台下方。面板使用独立透明度，不拦截鼠标。
[BattlePanel](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattlePanel.cs) 按需创建网络面板，在执行 `battle.debug.net off` 或战斗面板隐藏时销毁它。
八组曲线随画布宽度排成双列或单列，共用最近 12 秒的时间轴，每秒采样 10 次。各字段、曲线升降和排查示例见[战斗网络面板读图指南](MobaNetworkPanel.md)。
通过公共[弱网模拟器](Client/NetworkSimulation.md)的 `net.debug` 指令配置当前连接。模拟器和[链路统计](Client/NetworkStatistics.md)按连接管理，战斗面板、移动录制和校正统计按局管理。登录后用 `net.debug.stats on` 查看底层链路，战斗中用 `battle.debug.net on` 切回战斗页。操作顺序与对照场景见[弱网与移动联调](MobaNetworkTiming.md#弱网与移动联调)。

## 已有流程

1. [MobaBootstrap](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/MobaBootstrap.cs) 在场景加载前注册 `Moba.Client` 和游戏实例工厂。
2. [MobaGameInstance](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/MobaGameInstance.cs) 通过 `UIModule.PushPanel` 打开登录面板。
   [四个面板](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI) 继承 `PanelBase`，用 `PanelMeta` 绑定各自的 [UGUI 预制体](../Client/MOBA/Assets/Moba/Asb/UI)。
   登录成功后打开大厅，世界初始化完成后查询目录。入房后打开房间面板，离房弹出面板并刷新大厅，退出登录后清理整个面板栈。
3. 游戏实例通过 `SpaceEntered` 和 `CurrentSpaceChanged` 管理当前房间。换房先结束上一局，再释放旧房间。
   登录、大厅、房间和战斗面板使用英文文案与 TextMesh Pro 自带的 Liberation Sans SDF，无需加载系统字体。房间面板通过 `AssetModule` 加载头像，关闭时释放句柄。

## 业务边界

DEGF 的 Space 表示房间，Avatar 表示房间成员。进房建立成员关系，开局才创建独立的局内状态，结束对局后可以保留房间。
局内实体使用独立的 `BattleEntityId`、属性描述和组件。[英雄创建](#局内系统与实体)只依赖共享战斗库，房间成员与局内英雄分别管理。
下表为局外[客户端实体](../Client/MOBA/Assets/Moba/Scripts/Moba.Client) 与[服务端实体](../Server/MOBA/Moba.Server) 的类型配对。

| 角色 | 客户端 | 服务端 |
| --- | --- | --- |
| 本人 | `ClientMOBAPlayerAvatar` | `ServerMOBAAvatar` |
| 其他玩家 | `ClientMOBAAvatar` | `ServerMOBAAvatar` |
| NPC | `MobaClientNpcEntity` | `MobaServerNpcEntity` |
| 空间 | `ClientMOBASpace` | `ServerMOBASpace` |

服务端房间和成员分别继承 `ServerSpace` 和 `ServerAvatar`。客户端房间、本人和其他成员分别继承
`ClientSpace`、`ClientPlayerAvatar` 和 `ClientAvatar`。MOBA 直接复用框架的会话、空间关系和属性同步。
房间成员默认互见。入房快照包含其他成员，后续通过实体出现和消失通知更新列表。
每个 Game 统一按 100 ms [驱动属性同步](ServerArchitecture.md#快照增量同步与存档)。本人会话就绪即可收到 Owner 补丁。
成员公开属性按可见性发送，空间自身的公开属性按 Observer 权限发给全部已完成入场的成员。局内状态仍走战斗帧同步。
局外 Avatar 没有姿态组件，房间没有 AOI 和移动广播定时器。双端均忽略 MMO 移动消息，局内位置由战斗模拟维护。

本人和观察者使用不同客户端类型。新增客户端业务实体时保留 `[Preserve]`，以便反射创建。
MOBA 自行维护插件、场景和 UI，避免引用 MMO 的 `Demo.*` 类型和资源路径。

## 大厅与动态房间设计

[M3-02](MobaDevelopmentPlan.md#m3-moba-基础工程与地图寻路) 复用通用属性同步与无空间登录。
配置 `"architecture": "MOBA"` 后，`SpaceStub` 启动时不读取空间表或预建房间。无房间的玩家登录后只初始化本人。

| 阶段 | 本人 Avatar | 当前 Space | CurrentBattle | 可执行的操作 |
| --- | --- | --- | --- | --- |
| 未登录 | 无 | 无 | 无 | 登录 |
| 大厅 | 有 | 无 | 无 | 刷新列表、创建或加入房间、退出登录 |
| 等待房间 | 有 | 有 | 无 | 聊天、选择英雄、就绪、离房，房主可请求开局 |
| 战斗中 | 有 | 有 | 有 | 控制英雄移动或停止、调整镜头、离房。对局结束后留在房内的成员回到等待状态 |

### 登录与大厅

登录与退出使用 `AuthModule`。登录地址取自 Runtime 场景的 `ApplicationRoot`，本地使用 `http://127.0.0.1:14100/api/auth`。
创建或恢复 Avatar 后，框架允许只初始化本人并完成会话就绪，也支持恢复已有房间的完整快照。
客户端区分 `IsClientWorldInitialized` 和 `IsSpaceEntryComplete`。前者允许大厅 RPC、本人属性同步和校时，后者允许房间操作。
大厅由已登录且没有 Space 的状态表示。离房保留 Avatar 和连接，退出登录才清理本人。

### 房间目录与成员

- 玩家通过本人 Avatar 请求建房。全局唯一的 [MobaRoomStub](../Server/MOBA/Moba.Server/MobaRoomStub.cs) 分配房间 ID，
  创建者所在 Game 使用房名和十人容量创建 `ServerMOBASpace`。房名去除首尾空白后限 1～24 个字符。
  `RoomID` 直接使用空间 Guid。创建者成为房主。创建者成功进房后才公开房间，进房失败回收未使用的空间。
- Stub 维护房间 ID、服务端 MailBox、名称、房主、当前人数、容量和状态。客户端主动刷新公开摘要，MailBox 仅用于服务端路由。
  房间是权威数据源，成员、房主或开局状态变化时更新目录。跨 Game 操作沿用 Gate 路由。
- 加入请求携带房间 ID。服务端检查当前会话、已有房间和在途请求，取得目标 MailBox 后复用空间进入与迁移流程。
  每个 Avatar 同时只保留一个目录寻址请求，5 秒超时，回调同时核对请求 ID 和会话。目标空间最终校验状态和人数。
  客户端完成入场后直接读取 `ClientSpace.Entities`，成员由快照和出现、消失通知维护。
- 等待阶段主动离房或断线后释放席位。房主离开时转交给剩余成员，空房注销目录并销毁空间。战斗中的断线恢复另行设计。
- MMO 继续按 `SpaceData.xlsx` 管理常驻地图。MOBA 动态房间使用创建参数，战斗地图独立配置，不以房间实例代替地图。

### 大厅与房间 RPC

[服务端入口](../Server/MOBA/Moba.Server/ServerMOBAAvatar.Room.cs) 由当前登录 Avatar 处理。
[客户端回调](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/ClientMOBAPlayerAvatar.Room.cs) 在本人实体上接收结果。

| 操作 | 请求 | 返回与状态来源 |
| --- | --- | --- |
| 进入大厅、手动刷新 | `RequestRoomList()` | `ReceiveRoomList(byte[][])` 替换当前目录摘要 |
| 大厅改名 | `Rename(name)` | 服务端通过 `Name` 属性同步结果，失败走 `ReceiveRoomError` |
| 建房、加入 | `CreateRoom(name)`、`JoinRoom(roomId)` | 成功走框架入场快照，失败走 `ReceiveRoomError` 或 `NotifySpaceEnterFailed` |
| 离房 | `LeaveRoom(roomId)` | 本人走 `OnLeaveSpace`，其余成员收到消失通知 |
| 聊天 | `SendRoomChat(roomId, text)` | `ReceiveRoomChat(roomId, sender, text)`，发送者取自当前 Avatar |
| 选座 | `ChooseSeat(roomId, seatId)` | 仅等待阶段可移到空位，换座取消就绪 |
| 选角、就绪 | `SelectHero(roomId, heroId)`、`SetReady(roomId, 0或1)` | `HeroId`、`Ready` 的权威补丁 |
| 开始战斗 | `RequestStartBattle(roomId)` | `OnBattleStarted(roomId, battleId, data)` 启动客户端，`OnBattleEnded(roomId, battleId)` 结束对应局 |

每条目录摘要按 `Guid` 房间 ID、`string` 房名、`Guid` 房主 ID、`string` 房主显示名、`int` 人数、`int` 容量、`Guid` 对局 ID 的顺序使用框架 RPC 编解码。
对局 ID 为空表示等待中。刷新只返回当前目录，进房以目标 Game 当时的准入结果为准。

### 房间内操作与开局

| 数据或操作 | 负责对象 | 同步方式 |
| --- | --- | --- |
| 房间名称、房主、容量与状态 | `ServerMOBASpace` | 入房快照及空间公开属性补丁 |
| 玩家名称、席位、所选英雄与就绪状态 | `ServerMOBAAvatar` | Avatar 公开属性，选角和就绪不持久化 |
| 成员增减 | 空间成员管理组件 | 进入快照和实体出现、消失通知 |
| 聊天 | 当前房间 | 校验成员身份、长度和频率后通过 RPC 向房内广播，不保存聊天历史 |
| 开局和结束 | 房主请求，服务端房间裁决 | 按房间和 `BattleId` 匹配开局与结束通知 |

角色名 `Name` 默认为 Avatar 的完整 GUID（32 位，无连字符）。仅允许在大厅改名，建房或加入请求处理期间也不能修改。
服务端去除首尾空白后要求 1～32 个字符，禁止控制字符。名字随 Avatar 跨 Game 迁移，启用数据库时随角色存档。
开局时客户端按席位的 `AvatarId` 从房间快照取得真人名字，AI 使用 `AI-01` 到 `AI-10` 对应的席位名。会话接管也先恢复房间再获取阵容。
聊天去除首尾空白后限 1～120 个字符，每人至少间隔 500 ms。
服务器不保存消息，客户端仅保留当前房间最近 32 条。

### 英雄配置与资源

[英雄配置目录](../Data/MOBA/Json/Hero) 中每个英雄使用一份 `<id>.json`。双端和英雄编辑器共用 [HeroConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/HeroConfig.cs) 与 [SG 生成的 HeroConfigLoader](Data/DataProjects.md#json-配置与生成的-loader)。
[英雄专属校验](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/HeroConfig.Validation.cs) 检查属性范围、槽位和资源路径。错误配置会阻止整批加载。编辑器在列表中标出错误文件，选中后显示原因，源文件修正后可重新扫描。表单输入无效时禁止保存。
文件名与正整数 `id` 一致，0 保留给未选角状态。`name` 是房间与回放显示的三国人物拼音名，`title` 和 `role` 记录中文人名与职业。`presentation.prefabPath` 和 `presentation.iconPath` 使用相对 Assets 的逻辑路径。
十个角色的 `attributes.collisionRadius` 均为 0.5 米。双端各自将本地属性转换成定点数。
选角按钮按英雄 ID 升序排列，每行五个。服务器检查 ID 是否存在，允许重复选角。更换英雄取消就绪。战斗中禁止换座、选角和修改就绪。

| HeroID | 角色 | 本工程资源 |
| --- | --- | --- |
| 1001 | 张飞（Zhang Fei） · 守护坦克 | [Warrior](../Client/MOBA/Assets/Moba/Asb/Character/Warrior) |
| 1002 | 太史慈（Taishi Ci） · 游击射手 | [Archer](../Client/MOBA/Assets/Moba/Asb/Character/Archer) |
| 1003 | 张角（Zhang Jiao） · 连锁法师 | [Mage](../Client/MOBA/Assets/Moba/Asb/Character/Mage) |
| 1004 | 贾诩（Jia Xu） · 炼金药商 | [Merchant](../Client/MOBA/Assets/Moba/Asb/Character/Merchant) |
| 1005 | 徐晃（Xu Huang） · 处决斗士 | [Headsman](../Client/MOBA/Assets/Moba/Asb/Character/Headsman) |
| 1006 | 左慈（Zuo Ci） · 诡术刺客 | [Jester](../Client/MOBA/Assets/Moba/Asb/Character/Jester) |
| 1007 | 诸葛亮（Zhuge Liang） · 阵地工程师 | [Engineer](../Client/MOBA/Assets/Moba/Asb/Character/Engineer) |
| 1008 | 华佗（Hua Tuo） · 祈愈祭司 | [Priest](../Client/MOBA/Assets/Moba/Asb/Character/Priest) |
| 1009 | 貂蝉（Diao Chan） · 梦境术士 | [Oracle](../Client/MOBA/Assets/Moba/Asb/Character/Oracle) |
| 1010 | 许褚（Xu Chu） · 破阵武僧 | [Monk](../Client/MOBA/Assets/Moba/Asb/Character/Monk) |

`attributes` 保存 [11 项基础属性](MobaHeroAttributes.md) 和静态寻路半径 `pathingRadius`，普攻间隔和前摇分别为 `attackIntervalSeconds` 和 `attackWindupSeconds`。英雄移动使用本单位的有效移速。

[技能配置目录](../Data/MOBA/Json/Ability) 中的 43 份 [AbilityConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/AbilityConfig.cs) 由 SG 生成的 `AbilityConfigLoader` 加载。十名英雄各有一份默认普攻和三份主动技能。其余三份分别为太史慈的强化普攻、左慈的返回技能和诸葛亮的弩机普攻。
默认四个槽位的技能 ID 按英雄 ID 后接 `00`～`03` 编号，`00` 表示默认普攻。英雄的 `abilities` 按 `slot` 绑定 `abilityId`。`BasicAttack`、`Skill1`、`Skill2`、`Skill3` 各一个，数组顺序无关。同一英雄的四个 ID 须互异且存在。只有普攻定义填写 `attackType`，取值为 `Melee` 或 `Ranged`，只能绑定到 `BasicAttack`。
技能操作方式由四个必填字段独立配置。普攻和自身技能的 `castRange` 填 0，其他技能使用正数米。

| 字段 | 用途 | 示例 |
| --- | --- | --- |
| `targetType` | 施法需要的目标 | 自身、方向、落点、敌方单体、友方单体、两个敌方目标 |
| `inputMode` | 玩家如何提交本次施法 | 点击、移动定向、点选目标、按住维持等，见下表 |
| `indicatorType` | 瞄准时显示的预览样式 | 方向箭头 `DirectionArrow`、扇形 `Sector`、落点圆形 `GroundCircle`、双目标连线 `TargetPair` |
| `outOfRangePolicy` | 超出施法距离时的处理方式 | 拒绝 `Reject`、追击单体 `Chase`、限制落点 `ClampToRange` |

| 输入方式 | 玩家操作 | 技能 |
| --- | --- | --- |
| 点击释放 `Tap` | 点击技能键提交一次 | 当阳怒喝、幻身遁影 |
| 点击开关 `Toggle` | 点击开启，再次点击关闭 | 浴血长驱 |
| 移动定向点击 `MoveTap` | 点击时取移动摇杆方向，摇杆回中时取角色当前朝向 | 驰步连珠、开山横斩、虎痴连拳 |
| 按住维持 `Hold` | 按下时锁定朝向，前摇结束后生效。松手结束，据水横盾可因破盾或达到 5 秒上限而结束 | 据水横盾、空手夺刃 |
| 点选单体 `SelectTarget` | 点击技能后点选单位或头像 | 连环落雷、太平禁咒、毒发攻心、斧下授首、青囊回春、刮骨疗毒、倾城一舞、撼军飞踢 |
| 点选双目标 `SelectPair` | 点击技能后依次点选两名不同的敌人 | 连环计 |
| 点击地面 `TapPoint` | 点击技能后点选场景中的放置位置 | 元戎连弩、八阵伏钉、回生灵幡 |
| 拖动瞄准 `Aim` | 拖动技能轮盘预判方向或落点，松手确认 | 燕人破阵、贯阵神箭、北海箭雨、黄天雷阵、鸩毒入骨、疑兵迷烟、回风仙刃、缩地成寸、闭月惊梦 |
| 按住蓄力 `Charge` | 按住蓄力并调整瞄准，松手或满蓄时释放 | 霹雳炮 |

`inputMode` 描述首次施法的操作。黄天雷阵确认落点后的引导、缩地成寸的二段返回由技能行为处理。蓄力和可用次数的充能分开配置。
新增选项时，在 [AbilityOperationOptions](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/AbilityOperationOptions.cs) 中为对应维度补充枚举值、中文标题和适用的目标类型，输入方式另附操作说明。编辑器和双端加载器共用这些规则。目标类型和超距策略进入战斗定义，指示器留在数据层。输入方式映射为 `AbilityInputTrigger`，Hold、Charge 各自保留，其余和普攻使用 Instant。

`manaCost` 为首次施放消耗，开关每次续费也使用该值，不能超过英雄最大法力。`cooldownSeconds`、`castPointSeconds`、`recoverySeconds` 分别表示冷却、前摇和后摇。
`maxCharges` 和 `rechargeSeconds` 表示充能上限和每层恢复时间，未启用充能时两项都为 0。技能距离与时长最多保留四位小数。

`shape` 的距离单位为米。自身圆、地面圆和放置范围填写 `radius`，直线箭头、回旋箭头、矩形和击退填写完整宽度 `width`。击退另填 `distance`，扇形以施法距离为半径，填写完整夹角 `angleDegrees`（0 到 360 度，不含 0）。圆形和扇形可选 `innerRadius` 标出中心区或外圈分界。未使用的尺寸省略或填零。几何尺寸进入共享定义和开局摘要，指示器样式留在本地。
已明确的消耗与充能沿用[英雄属性设计](MobaHeroAttributes.md)，其余距离、时序和消耗为首轮配置值，待技能接入时调整。

客户端启动和服务端首次建房时分别通过 [BattleConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/BattleConfig.cs) 校验引用并创建 `HeroDefinition` 和只读 `Ability`。名称、描述和美术信息留在数据层。
以太史慈为例，`hero.Abilities[AbilitySlot.BasicAttack]` 取得远程普攻（ID 100200），`hero.Abilities[AbilitySlot.Skill1]` 取得贯阵神箭（ID 100201）。重复选角时各实体拥有独立的 `AbilitySpec`，共享只读的 [Ability](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/InitData/Ability.cs)。

普攻以敌方单体为目标，超距策略为 `Chase`，激活策略为 `Repeat`，法力消耗为零。三个主动技能按 `Once` 激活。运行时通过 `AbilitySpec.CastRange` 和 `CastPointSeconds` 取得有效射程与前摇。普攻实时读取该单位的属性，主动技能取自身定义。`AbilitySpec.AttackIntervalSeconds` 仅普攻有值，按[出手到出手](MobaHeroAttributes.md)计算，与技能冷却分开。

[普攻与走 A](MobaBasicAttack.md) 的起手和出手由权威端推进。接受新普攻时记录手动方向是否非零，非零时只在成功出手后消费该请求。同目标重复点按沿用原请求。每次起手创建一个 `AbilityInstance`，用新动作序号记录本击目标和来源指令。前摇、后摇的起点和时长取自 `BattleEntityActionComponent.Current`。

普攻槽在当前时间加前摇达到 `NextAttackTime` 时允许起手。出手复核通过后，按当时的有效间隔登记下一次最早出手时间。取消、换目标或随后变速都不会回算该时间。`BattleAbilitySystem.Released` 在权威端通知一次出手，`BasicAttackReleased` 通过当步事件交付给客户端。前摇朝向目标并保留摇杆，出手后可在同一步恢复最新方向。快照分别还原普攻请求、动作目标、攻击时钟和在途弹道。

[普攻出手](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/BasicAttackInstanceHandler.cs)时采样有效攻击力。普攻图在 `AbilityWindupEndSeq` 通过只读的 `AttackDamage` 取得出手时的攻击力。失明或攻击力为零仍登记间隔并消费强化，跳过本击的前摇结束序列。

- [张飞的近战普攻 100100](../Data/MOBA/Json/Ability/100100.json) 用 `Damage` 对 `Target1` 结算 `AttackDamage`，当步入队。同一步出手可以互杀。
- [太史慈的远程普攻 100200](../Data/MOBA/Json/Ability/100200.json) 仅用 #03 `CreateProjectile` 发射追踪弹，将 `AttackDamage` 复制到 `Input.BaseDamage`，命中时 #04 `Damage` 对 `HitTarget` 造成伤害。

[驰步连珠 100203](../Data/MOBA/Json/Ability/100203.json) 滑步落地后重置攻击时钟，#04 `CreateBuff` 引用[强化普攻 Buff](../Data/MOBA/Json/Buff/10020301.json)。效果持续 5 秒，Buff 图的 `OnCreate` 连接 #05 `AddAbilityOverride`，将普攻覆盖为[驰步强化普攻 100204](../Data/MOBA/Json/Ability/100204.json)。`OnBasicAttackRecoveryStart` 连接 #06 `Sequence`，由 #07 `Condition` 检查 `IsOverride`，通过后执行 #08 `RemoveSelf`。强化普攻由自己的 #01 发射追踪箭，#02 命中时按 `Input.BaseDamage * 1.5` 结算物理伤害。普通攻击图无需判断强化状态。

两种普攻都以 `SkillHit` 通知接触，并给伤害请求附加 `Damage.Source.BasicAttack`。接触后可能被免疫、格挡或护盾吸收，实际扣血看 `HealthLost`。

追踪弹在本局按发射顺序编号，发射当步停在出手位置。下一步起，在英雄移动完成后按弹速追踪原目标的中心。它不再检查射程，不受墙体、其他英雄、来源死亡、解除主控或换目标影响。目标死亡当步清除指向该目标的所有在途弹。命中时由[结算系统](#生命结算与普通复活)读取当前护甲、护盾、免疫和格挡。

[AbilityInstanceHandler](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/AbilityInstanceHandler.cs) 推进普攻和配置了节点图的主动技能。动作流程负责扣蓝、登记槽位冷却和出手提交。普通复活保留冷却。

MOBA 编辑器使用三栏布局。左侧按 ID 或名称筛选并切换条目，中间编辑当前内容，右侧 Inspector 显示选中条目的属性。全局战斗规则按规则键选择。场景编辑器列出地形实例，战斗回放按实体 ID 选择英雄。

在 Unity 的 **MOBA → 英雄编辑器** 打开[英雄窗口](../Client/MOBA/Assets/Moba/Editor/HeroEditorWindow.cs)，按 ID、名字或职业搜索。中间编辑头像、模型和技能槽，右侧编辑英雄信息、基础属性、移动和普通攻击。普通攻击栏编辑射程、间隔和前摇。在技能槽中选择或编辑 `BasicAttack`，技能编辑器中的 `recoverySeconds` 控制后摇，追踪弹节点的 `speed` 控制弹速。

- 点击槽位中的“选择技能”打开[技能选择器](../Client/MOBA/Assets/Moba/Editor/AbilityPicker.cs)。仅按 ID、名称和描述模糊搜索，可用空格组合关键词。例如“贯箭”可匹配“贯阵神箭”。点击结果或用方向键和回车确认，Esc 取消。更换槽位后在英雄窗口保存。
- 点击槽位的“编辑技能”直达[技能编辑器](../Client/MOBA/Assets/Moba/Editor/AbilityEditorWindow.cs)，也可从 **MOBA → 技能编辑器** 打开。左侧选择技能 ID，在中间上方切换页签。右侧 Inspector 可编辑名称、标签和描述，进入技能行为页后显示选中节点或图的属性。配置字段沿用 JSON 键名，枚举选项保留代码原名，例如 `manaCostTiming` 的 `WindupStart` 和 `WindupEnd`。“基础配置”可编辑法力、前后摇、冷却和充能，可分别选择扣蓝时机和冷却起算时机。在“操作方式”中编辑以上四项、施法距离与对应的几何尺寸。切换目标后，不兼容的值会保留并报错，手动修正后才能保存。“技能行为”页签编辑[技能节点图](#技能节点图)。
- 两个窗口分别保存对应的 JSON，ID 与文件名固定。修改共享技能会影响所有引用它的英雄。技能保存后英雄窗口刷新预览，并保留正在编辑的英雄内容。若磁盘文件已被外部修改，需先重新加载。

保存只更新源文件。客户端重新进入运行模式、服务端重启后加载新值，已发布的客户端需重新打包。

MOBA 独立维护模型、材质和动画。十张 512×512 头像取自各自预制体的待机姿势，选角、席位和小地图共用同一张图。新增角色沿用 Polygon Fantasy Kingdom 骨架，祭司和术士共用 Mage 控制器，其他四名新增角色共用 Warrior 控制器。
[技能美术资源](../Client/MOBA/Assets/Moba/Asb/SkillArt) 中的 Props 放置手持物、投射物、战旗和器械，Effects 存放基础粒子。道具使用本工程的角色材质，部分网格与英雄共用。粒子中的循环、范围与节奏需由后续技能表现接入时调整，命中判定由战斗逻辑负责。

### 技能表现

**MOBA → 技能编辑器 → 技能表现** 设置技能、位移与引导的表现。Buff 表现在 **MOBA → Buff 编辑器** 中设置。点击绑定字段打开 Cue 选择器，按 Cue ID、触发阶段、动作类型或资源名搜索已保存的 Cue。搜索忽略大小写，允许跳过中间字符，用空格组合关键词。例如 `proj dmsh` 可匹配 `Cue.Projectile.DreamShard`。可用项排在前面，不适用的条目会注明原因。用 ↑ / ↓ 切换，回车确认，Esc 取消。选择“无”清空绑定，点击字段旁的“编辑”打开对应资源。

**弹道与区域配置**　**MOBA → 弹道编辑器** 管理 [Projectile](../Data/MOBA/Json/Projectile) 的飞行参数和表现。**MOBA → 区域编辑器** 管理 [Area](../Data/MOBA/Json/Area) 的半径、持续时间和表现。在技能图中选中 `CreateProjectile` 或 `CreateArea`，选择配置后可点击“编辑”直接打开。保存会校验关联技能与 Cue。

- [贯阵神箭](../Data/MOBA/Json/Ability/100201.json) 通过 [弹道 10020101](../Data/MOBA/Json/Projectile/10020101.json) 设置飞行速度、宽度、穿透上限、飞行与命中特效。诸葛亮和弩机共用 [弹道 10070001](../Data/MOBA/Json/Projectile/10070001.json)，各自的技能图决定命中结算。
- [幻身遁影](../Data/MOBA/Json/Ability/100602.json) 通过 [区域 10060201](../Data/MOBA/Json/Area/10060201.json) 定义替身。区域回调内的圆形查询省略半径时取当前区域半径。技能的 `shape` 仍用于施法指示器。
- 技能图节点编号只供编辑和编译时解析连线、定位错误。运行时用配置 ID 找到定义，用局内实例 ID 区分多次创建。旧的内联弹道和区域配置需要迁移。

**MOBA → 表现 Cue 编辑器** 维护共用的[特效目录](../Client/MOBA/Assets/Moba/Asb/SkillArt/Cues/PresentationCues.asset)。新增 Cue 后按需在 `OnActive`、`WhileActive`、`Executed`、`Removed` 中添加和排列动作。点击动作编号旁的“编辑”，在右侧 Inspector 设置该动作的挂点、时长和资源。飞行拖尾用 `WhileActive → PlayEffect`，命中火花用 `Executed → PlayEffect`。选择 Prefab 并保存目录，再回技能编辑器绑定并保存技能。删除或改名时，先在引用它的技能、Buff 和状态规则中解除绑定。各触发时机、挂点和播放时钟见[技能特效](MobaPresentation.md#技能特效)。

### 技能节点图

在 **MOBA → 技能编辑器** 选择[贯阵神箭](../Data/MOBA/Json/Ability/100201.json)，再打开中间上方的“技能行为”。
选中 `AbilityGraphConfig` 入口或画布空白处，在右侧声明局部变量。选中节点时，右侧显示该节点的属性。

| 画布操作 | 效果 |
| --- | --- |
| 左键拖动卡片或空白处 | 移动节点或平移画布 |
| 画布内滚动鼠标滚轮 | 以鼠标位置为中心缩放，范围为 35%～150%。也可按住 Alt 在空白处上下拖动缩放 |
| 右键菜单 | 自动排列、添加节点。选中节点后可删除该节点 |
| 从右侧出端口拖到目标的左侧进端口 | 建立连线。回调和 `Sequence` 按执行顺序从左向右串联。在中间插入新节点时保留后续节点 |
| 从出端口拖到空白处松开 | 直接选择节点类型，创建节点并接到该位置。取消菜单保留原连线 |
| 从已连接的进端口拖到空白处 | 断开该引用。顺序链的前后节点自动接续 |
| 从已有进端口拖到另一个节点 | 改接目标。真、假分支、弹道事件和 Buff 回调分别使用独立端口 |

事件和单个分支各引用一个节点。在这类节点后继续串联时，编辑器会用 `Sequence` 包含原节点和新节点。
弹道事件从弹道创建节点的黄色端口引出。Buff 的生命周期回调在[独立 Buff 图](#独立-buff-配置)的根节点上连接。
悬停根节点的回调名称、节点事件名称或对应的连线点，可查看触发时机、参数名称、类型和含义。Buff 提示分开列出本次回调的临时参数和通用属性。例如 `OnDamageTaken` 的 `HealthLost` 是实际扣血，护盾全额吸收时为 0。

**节点卡片**　标题采用 `#08 [CreateProjectile]` 格式。选中后，右侧按字段上的 `NodeField` 标注反射生成参数和变量选择控件。连线只在画布中编辑。
每个节点可单独填写“卡片摘要”，留空时按类型生成。摘要可用面板列出的字段名作为占位符。
例如 `穿透箭 · {Speed} m/s · 最多 {Limit} 人` 随弹速和命中上限变化。摘要与画布坐标只影响编辑器显示。

**求值上下文**　每次施法、每枚弹道和每个 Buff 都有自己的 `GraphContext`。弹道事件沿用技能图的画布，Buff 事件使用独立画布。进入子序列时沿用当前上下文。

| 数据 | 声明和使用 | 写入权限 |
| --- | --- | --- |
| `Input` | 弹道在 `CreateProjectile` 声明参数。Buff 在独立定义中声明，`CreateBuff` 按名传值。用 `Input.BaseDamage` 读取创建时的快照 | 只读 |
| `Variables` | 技能和 Buff 在各自图入口配置局部变量，弹道在 `CreateProjectile` 上配置。`HitDamage` 和 `Variables.HitDamage` 等价 | 当前实例可读写 |
| 内置属性 | 引擎提供 `Caster`、施法目标 `Target1` 和 `Target2`、瞄准向量或落点 `CastVector`、弹道发射方向 `Direction` 等。命中时额外提供 `HitTarget`、`HitPosition` 和 `HitIndex` | 只读 |

`OwnerAbility.变量名` 直接访问创建弹道或 Buff 的那次施法的局部变量。例如两枚箭都执行 `Set(OwnerAbility.Count, OwnerAbility.Count + 1)` 会共同累加，写 `Count` 只影响本箭。箭先按发射顺序推进，各自按接触顺序触发命中。后摇结束、被打断或同一英雄再次施法都不会改变旧箭的 `OwnerAbility`。同一实例的多个事件可以共用局部变量，事件输入仅在对应回调内可读。

每个上下文的输入和局部变量合计最多 64 项，同一上下文内不能重名。编辑器根据节点入口和类型过滤候选，输出只能选择可写变量。共享子图在每个入口分别编译变量绑定。修改名称或类型后需同步修改引用和表达式，校验通过后点“保存 JSON”。

| 类型 | 初值 | 用途 |
| --- | --- | --- |
| `Number` | 定点数零 | 属性、计数器和定点表达式 |
| `Vector` | 二维零向量 | 位置等二维定点数据 |
| `Target` | 空实体 ID | 施法者、选中目标或本次命中目标 |

每份 [AbilityGraphConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/AbilityGraphConfig.cs) 随技能保存。
加载时编译为只读的 [AbilityGraphDefinition](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/AbilityGraphDefinition.cs)。
每次起手由 `AbilityInstance` 管理一个 [AbilityGraph](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/AbilityGraph.cs)
及其 [AbilityContext](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/AbilityContext.cs)。
局部变量按声明顺序分配在本次上下文中。重复选角、同一英雄再次施法均使用不同上下文。图仅在权威模拟与权威回放中执行。
客户端可预演起手和暂停移动，正式扣蓝、发射和命中等待服务器结果。支持独占、普通冷却、单次释放、按住维持和持续引导的技能。

| 入口 | 调用时机 |
| --- | --- |
| `AbilityInitSeq` | 实例创建后初始化局部数据 |
| `AbilityWindupStartSeq` | 起手进入前摇，前摇计时开始 |
| `AbilityWindupEndSeq` | 必填。前摇到期且动作系统提交成功后，开始执行技能主体。跨帧恢复时从挂起位置继续 |
| `AbilityRecoveryStartSeq` | 技能主体返回成功或失败后进入后摇。打断走中断入口 |
| `AbilityRecoveryEndSeq` | 后摇自然结束，随后清除主动作 |
| `AbilityAbortSeq` | 初始化或提交前失败、动作被打断或失去控制权时触发一次。已经发射的箭继续飞行 |

**固定阶段**　动作系统按 `castPointSeconds` 和 `recoverySeconds` 推进前后摇。阶段时长为零时，开始与结束在同一逻辑步依次触发。
中断后不补发尚未发生的阶段回调。前摇结束时复核失败会触发中断，不进入后摇。

**扣蓝与冷却**　在技能基础配置中分别设置 `manaCostTiming` 和 `cooldownStartTiming`。两者使用 `AbilityCastTiming` 枚举，省略时均按 `WindupEnd` 处理。
起手时统一检查法力和槽位冷却。两个时机由动作系统各处理一次，与节点图的连线、循环次数无关。

| 时机 | 固定流程 |
| --- | --- |
| `WindupStart` 前摇开始 | 初始化成功后，先处理选在此时机的扣蓝和冷却，再执行 `AbilityWindupStartSeq` |
| `WindupEnd` 前摇结束 | 复核状态和目标，处理选在此时机的扣蓝和冷却。成功后记录出手来源，发布 `SkillCommitted`，再执行 `AbilityWindupEndSeq` |

同一时机先扣蓝。法力不足时中断，不登记该时机的冷却。已经扣除的法力与已经起算的冷却在后续中断时保留。
例如起手扣蓝、出手起算冷却时，前摇被打断会消耗法力，槽位不会进入冷却。出手后的节点失败不会回滚提交。
客户端预演在前摇结束起算冷却时通过槽位时钟确认出手。在前摇开始起算冷却时，通过后摇或匹配施法者和动作序号的提交事件确认出手。

**组装节点**　`AbilityGraphConfig` 的六条回调序列分别保存有序的节点 ID。序列按顺序执行，遇到失败停止，允许多个入口复用同一段逻辑。
例如贯阵神箭的 `abilityInitSeq` 为 `[2]`，`abilityWindupEndSeq` 为 `[5, 6, 7, 8]`，依次获取施法者、读取攻击力、计算原始伤害并发射箭。
将需要在起手时保存的数据写入前摇开始流程，将需要在出手时读取的属性放入前摇结束流程。
禁止回边。循环用 `Loop` 显式表达。

**跨帧执行**　独占主动作的主动技能允许在 `AbilityWindupEndSeq` 主流程中挂起。节点返回 `Success`、`Failure` 或 `Running`。同一逻辑帧持续执行到整个流程结束或所有未完成分支都需要等待。恢复时保留变量和各执行位置的进度，不重复提交、扣蓝或发送出手事件。例如顺序连接 `CreateProjectile → Wait(0.2) → CreateProjectile`，第一枚弹道在提交帧生成，第二枚在等待到期帧生成，各自从发射的下一帧开始移动。

普攻、独立开关、其他技能入口、范围遍历体和所有事件回调都同步执行。编译器从第一个需要结算的入口节点起，将剩余序列作为整体交给结算队列。该节点的整个子树和后续节点均不能挂起。需要等待后再读取 Buff 时，将 `Wait` 和 `ReadBuff` 直接按顺序连接到提交入口，避免将二者包在同一个 `Sequence` 内。

按住技能以绑定 `Action` 的自身 `CreateBuff` 开始，编译后由维持节点等待松手、盾破或到期。引导和冲刺各自保留专用的动作阶段及表现。每个技能只配置一个维持、引导或冲刺节点，可以在它后面连接其他节点。冲刺落地、维持结束和引导最后一跳均在当帧继续执行。主动作被打断时只中断尚未完成的分支并清理动作绑定，已发射的弹道继续运行。

| 节点 | 规则 |
| --- | --- |
| `Sequence` / `Selector` | 按连线顺序执行。顺序遇失败停止，选择遇成功停止。两者遇到等待均保留当前子节点，恢复后继续 |
| `Parallel` | 同一逻辑步启动所有分支，按连线顺序读写共享局部变量，各分支独立等待，完成的分支不会重跑。全部结束后，任一分支失败则返回失败 |
| `Condition` / `Branch` / `Loop` | 表达式非零为真。条件返回真假，分支选定后保持到执行结束，循环仅在进入新一轮时重算条件，最多 1～64 次，子节点失败即停止 |
| `Wait` | 等待正数 `duration` 秒，按战斗逻辑时间计时。到期当帧继续，普通等待时动作阶段为 `Executing` |
| `GetTarget` | 读取当前可见的目标或用 `NearestEnemy`、`NearestAlly` 查找最近目标，写入目标变量。最近目标从施法者位置按当前图的搜索距离查找，距离相同取较小实体 ID。取不到时清空并返回失败 |
| `ReadAttribute` | 读取目标当前的 `BattleAttributeId` 属性并写入数值变量，例如选择 Target1 后将 AttackDamage 写到 ATK1 |
| `ReadPosition` | 读取 `Target` 变量所指单位的当前位置，写入 `Vector` 变量 |
| `VectorLength` | 读取 `Vector` 变量的长度，写入 `Number` 变量，可继续参与定点表达式 |
| `Set` | 将定点表达式写入数值变量，例如 `ATK1 + 10` 或 `Count + 1`。支持括号、加减乘除、比较、逻辑与或非、二元函数 `min(a, b)`、`max(a, b)` 及向量点积 `dot(A, B)`，除零和溢出返回失败 |
| `SpawnUnit` | 前摇结束时读取 `position` 和 `attributeOverrides`，按 `summonId` 创建单位。`duration` 为存续秒数，`maxCount` 限制同一主人、同一模板的在场数量，`removeOnOwnerDeath` 决定主人死亡时是否撤销。详见[召唤物](#召唤物) |
| `CreateProjectile` | 在前摇结束入口或父弹道的 `OnHit`、`OnDestroy` 创建弹道。节点以 `projectileId` 引用独立弹道，配置本次发射的输入、局部变量与回调。弹道配置定义 `type` 和 `speed`（米/秒）。`Linear` 另设 `range`、`width`（完整宽度）、`limit`（命中人数上限）。`Tracking` 用于远程普攻与单体 `Enemy` 技能，首个目标为 `Target1`。技能的追踪弹可以同时设置 `bounceRadius` 和含首击的 `limit` 来弹射。`Returning` 去程直飞，回程追踪施法者当前位置，两段独立去重，命中时可读 `IsReturning` |
| `ForEachEnemyInSector` | 沿 `CastVector` 查询扇形。默认以自身为圆心，使用技能射程和 `shape.angleDegrees`。`OnTarget` 逐个写入目标 `output` 和可选的距离 `distanceOutput`。前摇结束入口可读取 `InnerRadius` 做分区 |
| `ForEachEnemyInCircle` | 默认在移动后以落点或自身及 `shape.radius` 查询，支持指定向量 `center`、正数 `radius` 和排除目标 `exclude`。逐个写入 `output` 与可选的中心距离 `distanceOutput` 并执行 `OnTarget`。可从前摇结束、引导周期、区域进入或区域销毁回调调用，结算中触发的查询在当步直接执行 |
| `CheckTeam` | 读取 `source` 指向的单位，按与施法者的关系返回成功或失败。`team` 可选 `Ally`（包含自己）或 `Enemy` |
| `CreateArea` | 在前摇结束时以 Point 落点或 Self 施法位置为固定中心，通过 `areaId` 引用独立区域，半径和持续时间取自该配置的 `radius` 和 `duration`。移动后对中心在圆内的存活单位逐个执行 `Condition`，成功时计入成员，未连接时接受全部候选。首次符合和失去资格时 `OnEnter`、`OnExit` 可读 `AreaTarget` 和 `AreaCenter`。区域结束时先清理成员再执行 `OnDestroy`。可只配置销毁回调，通过 `AreaCenter` 读取中心 |
| `ReadBuff` | 按持有者 `source`、施加者 `caster`（默认 `Caster`）和 `buffId` 读取独立 Buff。`attribute` 支持 `StackCount`，层数写入 Number 变量 `output`，无实例时写入 0 |
| `RemoveBuff` | 按相同条件移除一份 Buff，撤销实例持有的修正和控制并以 `Consumed` 触发 `OnRemove`。无实例时继续执行。Buff 图中移除自身仍使用 `RemoveSelf` |
| `Channel` | 带 `Ability.Skill.Channel` 标签的主动技能，扣蓝和冷却均在 `WindupEnd` 提交。进入引导时执行 `OnStart`，每满 `tickInterval` 秒调用 `OnTick`，仅此回调提供从 1 开始的 `TickIndex`。达到 `tickCount` 次执行 `OnComplete`。引导被打断时执行 `OnInterrupt` 和技能中断入口，取消后续周期 |
| `Blink` | 瞬移到 `source` 指向的位置。沿直线按寻路半径检测墙体，遇墙停在可达位置。贴墙时允许原地完成施法 |
| `Dash` | 方向技能的跨帧位移。沿导航直线按 `speed` 移动，最远 `castRange`。开始执行 `OnStart`，连接 `OnHit` 时只对最先接触的敌方英雄触发并提供 `HitTarget`，同刻按实体 ID 排序。落地可执行 `OnLand`。要求位移标签，扣蓝和冷却均设为 `WindupEnd` |
| `ResetAttack` | 将本人的 `NextAttackTime` 设为当前时间，允许下一击立即起手。普攻仍按原规则选择目标和完成前摇 |
| `CreateLink` | 双目标技能在结算队列中给两端同时创建 `buffId`，以 `linkRange` 限制两端的距离。使用独立、定时、无控制的 Buff，唯一输入 `Partner` 的类型为 `Target`。距离超限或任意一端移除时同时清除另一端 |
| `CreateBuff` | 给存活的 `source` 施加 `buffId` 指定的效果，`inputs` 传入参数。`lifetimeBinding` 选 None、Action、Area 或 Toggle。Toggle 绑定独立开关，按 Buff 时长续费。Action 随按住或冲锋结束移除。Area 在 `OnEnter` 绑定 `AreaTarget`，离开或区域结束时仅移除该区域创建的实例 |
| `Damage` 的 `damageKind` | 技能伤害默认 Direct。Periodic 标记周期伤害，Derived 标记派生伤害。普攻和护盾反伤沿用各自标签 |
| `AddBlock` | 在 Buff 的 `OnCreate` 注册一次格挡。`Condition` 和 `OnBlock` 均可读 `Attacker`、受击时指向攻击者的 `IncomingDirection`、`IsHero`、`IsBasicAttack`、`IsDerived`、`RawDamage`。条件成功时先消费格挡，再调用 `OnBlock` |
| `Knockback` | 在独立击退 Buff 的 `OnCreate` 启动轨迹。持续时间取 Buff 时长，距离和完整宽度取技能 `shape`。`OnHit` 的 `HitTarget` 是沿途敌人，`Owner` 是被踢者。每个敌人每条轨迹只触发一次 |
| `AddShield` | 在 `OnCreate` 中按 `shieldType` 和表达式加盾。`OnAbsorb` 可读 `Attacker`、`IncomingDirection`、`AbsorbedDamage`、`IsBasicAttack` 和 `IsDerived`。本盾耗尽后再执行 `OnBreak` |
| `AddModifier` | 在 Buff 图除 `OnRemove` 外的回调中修正持有者属性。选择 `attribute`、`operation`，用 `expression` 计算数值，`key` 可留空 |
| `RemoveModifier` | 在 Buff 图除 `OnRemove` 外的回调中，按非空 `key` 撤销当前实例的一项修正。找不到时返回失败，匿名修正不受影响 |
| `AddAbilityOverride` | 在 Buff 图除 `OnRemove` 外的回调中，用 `slot` 和 `abilityId` 覆盖持有者的指定槽位。当前实例已覆盖该槽位时返回失败。Buff 移除时自动撤销其全部覆盖 |
| `RemoveAbilityOverride` | 在 Buff 图除 `OnRemove` 外的回调中按 `slot` 撤销当前实例授予的指定槽位覆盖。未持有该覆盖时返回失败。Buff 和其他效果继续生效 |
| `SetStacks` | 将当前 Buff 的层数设为 `expression` 的结果。`1` 表示恢复初始层数，`StackCount + 1` 表示增加一层。结果必须为正整数，配置了大于 1 的 `maxStacks` 时不能超过上限。无效值使节点失败并保留原层数。禁止在 `OnStackChanged` 和 `OnRemove` 中使用 |
| `RemoveSelf` | 在 Buff 图的回调中请求移除当前 Buff 实例。本次回调结束后以 `Consumed` 移除一次，随后触发 `OnRemove`。禁止在 `OnRemove` 中再次使用 |
| `Heal` | 以 `source` 为友方治疗目标，按 `expression` 提交治疗。结算时计算受治疗倍率和实际回复量。可同时配置 `overflowShieldRatio`、`overflowShieldCap` 和 `duration` 将本次治疗溢出转为有上限的通用盾 |
| `Cleanse` | 在结算队列中移除友军 `source` 身上可解的控制与带 `State.Dispellable` 的非控制 Buff，移除原因为 `Dispelled` |
| `ResetCooldown` | 仅接在 `Damage.OnKill`，重置本技能冷却。`minInterval` 从上次成功重置开始计时，单位为秒 |
| `Damage` | 在前摇结束入口、引导周期、冲锋命中、弹道事件或 Buff 回调中向存活敌人发起物理、魔法或真实伤害请求，表达式给出原始伤害，穿透只对本次请求生效。施法提交时的直接伤害支持 `OnApplied` 和 `OnKill`，均用 `HitTarget` 读取本笔命中者。前者在伤害被接受后触发，包含护盾全吸收。后者仅在该笔伤害的击杀被正式确认后触发 |

**Buff 读取与移除**　两个节点可在主动技能前摇结束、弹道命中或普攻结算后使用。普攻结算前只允许读取。同一持有者、施加者和 Buff ID 有多份独立实例时，按创建顺序选取第一份。持有者已死亡或目标引用无效时节点失败。读取只保存数值，后续移除或重新创建都不会改变已读出的变量。

前摇结束入口中，从首个包含 `ReadBuff`、`RemoveBuff`、`Cleanse` 或 `CreateLink` 的顶层节点开始，剩余流程整体按序进入结算队列。此前的节点仍在提交时执行，适合锁定施法属性和位置。队列内的 `Sequence` 按连线顺序执行，`RemoveBuff → CreateBuff → ReadBuff` 会读到重建后的实例。此时范围查询直接使用本步移动后的目标位置。需要在移动前启动的弹道或区域应放在结算段之前。

**区域成员条件**　从 `CreateArea.Condition` 连到判断子图。每次判定可读 `AreaTarget` 和 `AreaCenter`。例如[疑兵迷烟](../Data/MOBA/Json/Ability/100402.json)与[八阵伏钉](../Data/MOBA/Json/Ability/100702.json)连接 `CheckTeam(AreaTarget, Enemy)`，回生灵幡连接 `CheckTeam(AreaTarget, Ally)`。可用 `Sequence`、`Selector`、`Branch` 组合读取与条件节点。判断同步完成，不在其中提交伤害、创建 Buff 或等待。即使单位没有移动，条件变化也会触发进出。区域的 `allyOnly` 只控制可见性。独立的 `ForEachEnemyInCircle` 仍查询圆内敌方单位。

**貂蝉**<a id="貂蝉"></a>

- [闭月惊梦](../Data/MOBA/Json/Ability/100901.json) 在提交时锁定 AP。星体命中首名敌人，先造成 `80 + 0.6 * AP` 魔伤，再施加 2 秒[睡眠](../Data/MOBA/Json/Buff/10090101.json)。后续仅 `IsDirect && HealthLost > 0` 唤醒。弹心沿飞行方向在 60° 内分裂出 3 枚[碎片](../Data/MOBA/Json/Projectile/10090102.json)，每枚最多命中一人，排除首名目标且共用命中记录。碎片造成 `40 + 0.3 * AP` 魔伤并减速 45%，持续 1.5 秒。
- [倾城一舞](../Data/MOBA/Json/Ability/100902.json) 魅惑敌人 2 秒。目标按当前有效移速的 60% 沿导航路径靠近施法者，进入 1 米内停止。定身暂停步行，睡眠和恐惧优先于魅惑，魅惑优先于嘲讽。来源失效时结束。睡眠和魅惑均受韧性、免控与净化影响。
- [连环计](../Data/MOBA/Json/Ability/100903.json) 链接两名敌人 6 秒。[链接 Buff](../Data/MOBA/Json/Buff/10090301.json) 在一方直接扣血后向另一方传递 `min(100, HealthLost * 0.3)` 点派生魔伤，伤害归貂蝉。接收方独立计算魔抗和护盾，派生伤害不再回传。双方相距超过 10 米、任一方死亡、进入复起或被净化时断链。多条链接按实例独立维护。

**华佗**<a id="华佗"></a>

两项单体技能均可选择自己。施法时读取华佗的法强，实际治疗按每次生效时目标的受治疗倍率计算。

- [青囊回春](../Data/MOBA/Json/Ability/100801.json) 首段治疗 `70 + 0.55 × AP`，修正后向下取整。溢出的 50% 转成持续 3 秒、最多 100 点的通用盾。[持续治疗](../Data/MOBA/Json/Buff/10080101.json) 每秒回复 `25 + 0.2 × AP`，共 3 跳，后续溢出不转盾。
- [刮骨疗毒](../Data/MOBA/Json/Ability/100802.json) 先按状态表的 `dispellable` 解除控制，并移除鸩毒、流血和太平禁咒的减抗。随后提供 1 秒可解控制免疫和 3 秒魔法盾，盾量为 `100 + 0.6 × AP`。击退、击飞不受影响。免疫期间仍可中毒或被减抗。留在烟幕内时，免疫结束后可重新获得致盲。
- [回生灵幡](../Data/MOBA/Json/Ability/100803.json) 在落点创建[半径 4 米的区域](../Data/MOBA/Json/Area/10080301.json)，持续 8 秒。友方单位进入获得 15% 移速，离开时移除，重叠只取最高一份。每名施法者最多保留一面旗，施法者死亡后已放置的旗继续生效。
- 区域内第一名受到致死伤害的友方英雄立即消耗灵幡，移除整面旗的光环。同帧按结算先后处理，多旗重叠时先消耗最早创建的一面。英雄清除临时效果，进入 `Reviving`，暂停回蓝、关闭碰撞，不能行动、被选中或受击。1.5 秒后原地恢复 35% 最大生命，向下取整且至少 1 点，保留法力和技能冷却。不产生死亡记录或击杀回调，斧下授首不会刷新。

**诸葛亮的八阵伏钉与霹雳炮**

- [八阵伏钉](../Data/MOBA/Json/Ability/100702.json) 初始 2 层，每 9 秒恢复一层。提交时同时扣除一层与 25 法力，第二次放置不重置首次恢复进度。充能与普通冷却独立。
- [伏钉区域](../Data/MOBA/Json/Area/10070201.json) 的 `activationDelay` 从创建时刻起计，包含在总寿命内。0.5 秒后开始检查范围，布置期间已在圈内的敌人也能触发。`destroyOnEnter` 为真时，首个活着的敌人触发一次 `OnEnter`，随后结束区域。自然到期和超过同一施法者同一模板的 `maxCount` 时仅执行销毁清理。一次性区域不能连接 `OnExit` 或绑定同寿命 Buff。
- 首次进入在 `AreaCenter` 查询全部敌人，伤害读取放置时的 AP。显形与定身分开施加。免控不阻止伤害与显形。`State.Revealed` 暂时允许敌方看见隐身者，不移除隐身或覆盖不可选中规则。实际受到直接生命伤害仍会触发左慈的破隐逻辑。`allyOnly` 仅隐藏敌方客户端的区域表现，快照仍然共享。
- [霹雳炮](../Data/MOBA/Json/Ability/100703.json) 按下进入 Charging，允许移动。技能的 `charge` 配置最大蓄力时间、初始射程和是否满蓄自动松手。前摇结束入口可读取 `ChargeSeconds` 与 `ChargeRatio`。按实际起蓄时间计算比例，最高为 1。松手时按当前位置将目标裁剪到 8～16 米，扣蓝并开始冷却。取消或被打断不消耗。
- [炮击区域](../Data/MOBA/Json/Area/10070301.json) 固定在落点，0.8 秒后通过 `OnDestroy` 查询圆内敌人。伤害按释放时的法强和蓄力计算，距离不超过 1.5 米的目标额外获得击飞 Buff。击飞占用强制位移优先级，禁止移动、普攻和技能，不产生水平推行，不受韧性缩短。

**弹道事件**　每枚箭保留编译好的回调和本次施法的上下文。动作结束后，箭仍可调用原技能的回调。
直线弹可设置发射点 `origin`、方向 `direction`、排除目标 `exclude`、数量 `count` 和总夹角 `angleDegrees`。默认单发。子弹道默认从命中点或销毁点沿 `TravelDirection` 发射，下个逻辑步才移动。一次发射可用 `shareHits` 共享去重名单，穿透上限与 `HitIndex` 仍逐枚计算。最多分裂一层。三个事件均可选。追踪弹必须连接 `OnHit`。普通追踪弹只命中一次，弹射弹每次命中后从命中点选择范围内最近的未命中敌人，同距取实体 ID 较小者。保留弹道编号，下一步开始追踪新目标。事件子流程的返回值不决定弹道是否继续飞行。

| 发射节点端口 | 触发时机 |
| --- | --- |
| `OnLaunch` | 弹道加入在途列表后触发一次 |
| `OnHit` | 每次接触新目标时触发。仅此子流程可读取 `HitTarget`、首次接触时的弹心 `HitPosition`、从 0 开始的命中序号 `HitIndex` |
| `OnDestroy` | 通过 `EndPosition` 读取销毁位置。直线弹达到命中上限、飞完射程或飞出地图时触发一次。追踪弹达到上限、无后续目标或在途目标失效时触发一次。最后一次命中先于销毁，对局卸载时直接清理 |

**[据水横盾](../Data/MOBA/Json/Ability/100101.json)**　按下锁定方向，允许移动。0.1 秒前摇结束后消耗 40 法力，进入 10 秒冷却。获得 `120 + 0.1 * MaxHP` 通用盾、25 护甲和 30% 韧性，最多维持 5 秒。松手、破盾、中断和到期时一起清理。
近战来向从持盾者指向攻击者，远程取弹道命中前的反方向。两者均归一化。`dot(Input.ShieldDirection, IncomingDirection) >= 0.5` 包含前方 120° 的边界。只对非派生普攻反弹本盾实际吸收量的 25%，按魔法伤害单独结算。

**[当阳怒喝](../Data/MOBA/Json/Ability/100102.json)**　半径 4 米，逐个对敌人造成 `60 + 0.6 * AD` 物理伤害，再施加 1.5 秒嘲讽。强制追击与普攻复用正常射程、攻击间隔及缴械、致盲判定。多份嘲讽取开始较晚的一份，同时开始取较小实例 ID。来源死亡或高优先级控制结束时重新选择。

**[燕人破阵](../Data/MOBA/Json/Ability/100103.json)**　沿宽 2 米的路径以每秒 18 米冲锋，最远 9 米。冲锋期间由 `State.Immunity.Control` 拒绝新增控制，包括减速和致盲。既有状态继续计时，伤害照常结算。
沿途按敌人碰撞半径扫掠，只命中首个敌方英雄，造成 `120 + AD` 物理伤害。若目标免控或死亡，张飞在接触点停下。推行时分别按双方寻路半径查询导航边界，任一方撞墙都停止，被推者触墙时额外眩晕 1 秒。正常落地或提前结束时移除冲锋免控和推行。

**[连环落雷](../Data/MOBA/Json/Ability/100301.json)**　提交时记录 `100 + 0.65 * AP`，以 18 米/秒追踪首个目标。弹射半径 4 米，最多命中 4 人。各次魔法伤害为首击原始伤害的 100%、85%、70%、55%，命中时分别读取目标魔抗。施法者死亡或被沉默不撤销已发射的电弧。

**[太平禁咒](../Data/MOBA/Json/Ability/100302.json)**　前摇结束后发射速度为 18 米/秒的单体追踪符箓。命中后对 `HitTarget` 分别施加 1.5 秒沉默和 3 秒减抗。免控和韧性只处理沉默。减抗通过 `MagicResist` 的 `AddBase` 修正扣 20 点，同一来源刷新，不同来源相加，各自到期撤销。

**[黄天雷阵](../Data/MOBA/Json/Ability/100303.json)**　前摇结束时锁定落点和法强，开始 2.4 秒引导。每 0.4 秒在移动后重查半径 3 米内的敌人，每人受到 `60 + 0.25 * AP` 魔法伤害，共 6 次。移动起步、普攻和沉默可中断引导，已消耗的法力和冷却保留。客户端根据每次范围命中播放落雷。

**贯阵神箭**　在初始化时设置 `DamageDecay = 0.25`。0.15 秒前摇到期并通过复核后，动作系统扣除 40 点法力，开始 6 秒冷却。
`AbilityWindupEndSeq` 将施法者攻击力写入 ATK1，保存 RawDamage = ATK1 + 65 并发射直线弹。动作随后进入 0.15 秒后摇。
箭以 18 米/秒从英雄中心直线飞行，发射步停在起点，下一步开始推进，射程 14 米，完整宽度 0.36 米，可越过低墙。
按箭和英雄的相对运动扫掠，读取战斗碰撞半径，接触时间相同按实体 ID 排序。每枚箭最多命中三个不同敌人。
发射时把 `RawDamage` 复制到 `Input.BaseDamage`。`OnHit` 计算 `HitDamage = Input.BaseDamage * (1 - HitIndex * OwnerAbility.DamageDecay)`，向 `HitTarget` 提交物理伤害和 10 点穿透。护盾全额吸收也算一次命中。见[多箭隔离与共享用例](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/ProjectileContexts.json)。

**[北海箭雨](../Data/MOBA/Json/Ability/100202.json)**　前摇 0.35 秒，地面预警半径 3 米。提交时扣 60 法力，冷却 10 秒。`OnTarget` 的 `Sequence` 先提交 `100 + 0.8 * AD` 的物理伤害，再施加持续 2 秒的 35% 减速。离开预警圈可躲避，命中后走出范围仍受减速。多份减速独立计时，只取最强值。

**[驰步连珠](../Data/MOBA/Json/Ability/100203.json)**　按移动方向以 20 米/秒滑步最多 4 米，静止时取朝向。碰到地形按英雄寻路半径裁剪，完全受阻不扣费、不登记冷却。成功提交消耗 50 法力，冷却 14 秒。途中被打断保留消耗，跳过落地奖励。落地的 `Sequence` 先重置普攻，再赋予 5 秒内下一次出手 1.5 倍伤害。前摇取消保留强化，出手时即使失明也消费。可在 REPLAYS 打开[三技能连招](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/TaishiCiCombo.json)观察完整流程。

**[鸩毒入骨](../Data/MOBA/Json/Ability/100401.json)**　距离 9 米，前摇 0.25 秒，落点半径 2.5 米。毒瓶飞行仅作表现，前摇结束后范围内的敌人获得[鸩毒](../Data/MOBA/Json/Buff/10040101.json)。每秒造成 `StackCount * (14 + 0.1 * AP)` 魔法伤害，每来源最多 3 层，再次施加时重置为 7 跳。每份鸩毒将受治疗倍率限制到 0.65，多份取最强，最后一份移除后恢复。

**[疑兵迷烟](../Data/MOBA/Json/Ability/100402.json)**　距离 8 米，半径 3.5 米，持续 4 秒。敌人进入时受到[致盲](../Data/MOBA/Json/Buff/10040201.json)，离开立即解除。重叠区域各自计时。被免控拒绝的致盲会在免控结束且目标仍在圈内时重新尝试。施法结束后区域独立存在，不影响视野和选敌。

**[毒发攻心](../Data/MOBA/Json/Ability/100403.json)**　距离 8 米。`ReadBuff` 将本人施加的鸩毒层数写入 `PoisonStacks`，`RemoveBuff` 移除该实例，然后造成 `80 + 0.4 * AP + PoisonStacks * (60 + 0.2 * AP)` 派生魔法伤害。无毒时只造成基础伤害。满 3 层以提交时目标位置为中心，向 3 米内的其他敌人各施加一层同一 Buff，不递归传播。

**徐晃的[普攻](../Data/MOBA/Json/Ability/100500.json)与[开山横斩](../Data/MOBA/Json/Ability/100501.json)**　普攻天然附带[流血](../Data/MOBA/Json/Buff/10050101.json)。横斩攻击前方 120°、4 米内的敌人。距离小于 2.5 米造成 `60 + 0.6 * AD` 物理伤害，其余造成 `100 + AD` 物理伤害并附带同一种流血。两者都在 `Damage.OnApplied` 施加，同一徐晃对同一目标的普攻和横斩共用一份流血，最多 3 层。流血在每次 `OnApply` 时通过 `ReadAttribute` 节点，将施加者当前攻击力写入局部变量 `AD`。每秒造成 `AD * 0.15 * StackCount` 物理伤害。再次施加时更新所有层的攻击力，保留下次跳伤时间并重置为 4 跳，满层也会刷新。仅开关浴血长驱不会改变现有流血伤害。

**[浴血长驱](../Data/MOBA/Json/Ability/100502.json)**　独立开关在前摇结束入口给自己创建一份 `lifetimeBinding = Toggle` 的[强化 Buff](../Data/MOBA/Json/Buff/10050201.json)。开启扣 20 法力，加 25 攻击和 30% 攻速。Buff 的 `duration` 为续费间隔，`End` 表示下次续费时间。每满 1 秒先回蓝再尝试扣 20，成功只延长有效期。主动关闭免费，续费不足保留余额，关闭或死亡时撤销加成并开始 3 秒冷却。开启期间 `AfterBasicAttackResult` 按 `HealthLost * 0.25` 治疗自身。流血和技能伤害不触发吸血。

**[斧下授首](../Data/MOBA/Json/Ability/100503.json)**　追击至 3 米内，前摇结束时锁定攻击力。主动技能在提交序列中读取 `Target1` 的 `MaxHealth` 或 `Health` 时，从该节点起进入结算队列。劈砍按本笔结算前的已损生命造成 `130 + 0.8 * AD + 0.15 * (MaxHP - HP)` 真实伤害。直接击杀时重置 30 秒冷却，10 秒内至多成功一次。

**左慈的[回风仙刃](../Data/MOBA/Json/Ability/100601.json)**　出手时记录攻击力。飞刃直飞 10 米后追踪左慈返回，施法者死亡时消失。去程和回程对每个敌人各造成一次 `50 + 0.6 * AD` 物理伤害。去程施加 3 秒[刃印](../Data/MOBA/Json/Buff/10060101.json)，回程读取并移除本人施加的刃印，有印时额外造成 `40 + 0.4 * AD` 物理伤害。

**[幻身遁影](../Data/MOBA/Json/Ability/100602.json)**　[隐身](../Data/MOBA/Json/Buff/10060201.json) 2 秒并提高 30% 移速。敌方无法新锁定，已发射的追踪弹仍可命中。普攻出手、提交其他技能或直接伤害造成实际扣血时破隐。原地替身是独立区域，不能被选中或攻击，破隐后仍保留。1.5 秒后对半径 3 米内的敌人施加 1 秒[恐惧](../Data/MOBA/Json/Buff/10060202.json)，强制远离爆心，受控制免疫和韧性影响。

**[缩地成寸](../Data/MOBA/Json/Ability/100603.json)**　首段记录起点，向瞄准位置闪现最多 6 米，[不可选中](../Data/MOBA/Json/Buff/10060301.json) 0.2 秒。锁定弹失效，方向与范围伤害仍可命中。3 秒内再次点击可免费返回起点，返回距离不受首段射程限制。两段均遇墙截停，受位移权限限制。仅首段扣蓝、开始冷却并获得不可选中。

首段把闪现前的位置传给[缩地返回 Buff](../Data/MOBA/Json/Buff/10060302.json) 的 `Origin`。Buff 在 `OnCreate` 将 `Skill3` 覆盖为[缩地成寸·返回 100604](../Data/MOBA/Json/Ability/100604.json)。返回使用独立的 `Tap` 技能图，提交成功时 Buff 在 `OnAbilityCommit` 检查 `IsOverride` 并执行 `RemoveSelf`，随后 `Blink` 读取 `OverrideBuff.Input.Origin`。返回请求被控制拒绝时，窗口继续计时。

**许褚的[虎痴连拳](../Data/MOBA/Json/Ability/101001.json)**　沿移动方向突进 4 米，落地重置普攻。5 秒内下一次[强化普攻](../Data/MOBA/Json/Ability/101004.json)出手时消耗强化，命中时附加 `30 + 0.35 × AD` 物理伤害。两层充能，每层依次恢复 6 秒，每次消耗 25 法力，最短间隔 0.4 秒。

[连击被动](../Data/MOBA/Json/Buff/10100101.json)在普攻结算前读取自己给本次目标留下的[拳印](../Data/MOBA/Json/Buff/10100103.json)。已有两层时，基础倍率乘 1.75。结算成功后增加一层并刷新 5 秒，第三层触发 `OnStackChanged` 移除拳印。不同施加者、不同目标分别计数。取消、落空、免疫、格挡均不叠层，护盾全额吸收仍叠层。

**[空手夺刃](../Data/MOBA/Json/Ability/101002.json)**　按住期间可走动，锁定朝向最多 3 秒。[格挡架势](../Data/MOBA/Json/Buff/10100201.json)在同帧伤害前登记，按受击时攻击者所在方位和技能扇形的 `HalfAngleCos` 判断正面 150°。挡住首次符合条件的敌方英雄普攻及其附伤，结束架势并缴械攻击者 1.5 秒。

**[撼军飞踢](../Data/MOBA/Json/Ability/101003.json)**　首击造成 `150 + 1.2 × AD` 物理伤害。目标免疫击退时保留首击。[击退](../Data/MOBA/Json/Buff/10100301.json)在 0.3 秒内最多前进 6 米，以 1.5 米全宽扫掠，按接触时间和实体 ID 处理沿途敌人，各造成 `80 + 0.6 × AD` 物理伤害并击飞 0.75 秒。撞墙先结算本段接触，再令被踢者眩晕 1 秒。

### 独立 Buff 配置

每份效果在 [Json/Buff](../Data/MOBA/Json/Buff) 中保存为独立的 `<id>.json`。技能和 Buff 图通过 `CreateBuff.buffId` 引用。ID 为正整数，现有配置用技能 ID 后接两位序号，运行时按完整 ID 查找。不同技能可引用同一份定义。

在 **MOBA → Buff 编辑器** 中搜索 ID 或名称，也可以输入新 ID 后点击“新建”。在右侧检查器中填写名称和状态标签，在“基础与参数”中设置持续时间和同源合并策略。需要周期回调时设置间隔，在“事件图”中连接 `OnTick`。“表现”页设置生效、刷新和移除 Cue。只赋予状态标签的 Buff 可以省略事件图。

**技能被动**　在 Buff 编辑器勾选“技能被动”，再在技能编辑器选择该 Buff，保存为 `passiveBuffId`。基础槽位获得技能时自动施加给持有者，临时覆盖槽位不影响被动。英雄死亡、等待复起和复活时均保留原实例，默认保留层数及局部变量。需要在死亡时重置的状态由 `OnOwnerDeath` 显式修改。召唤物离场时一并清理其被动。被动不依赖施法实例，不能访问 `OwnerAbility`，无需设置时长或调用 `CreateBuff`。快照中被动的 `End` 为 0，来源为持有者的基础技能槽位。被动创建的普通 Buff 按自己的时长运行。

**参数**　在 Buff 的 `graph.inputs` 声明名称、类型和可选的 `defaultValue`。没有默认值的参数必须传入。技能编辑器选中 `CreateBuff`，选择 Buff 后勾选要传的参数。单击节点右上角的“编辑 Buff”或双击节点，即可打开对应定义。

| 类型 | 默认值 | 创建时传入 |
| --- | --- | --- |
| `Number` | 数值文本，最多四位小数 | 数值表达式 |
| `Vector` | `x,y` | 当前作用域中的向量 |
| `Target` | `Caster` 或 `Owner` | 当前作用域中的目标 |

例如[据水横盾](../Data/MOBA/Json/Ability/100101.json)传入 `ShieldDirection = CastVector`，省略 `ReflectRatio`。[举盾 Buff](../Data/MOBA/Json/Buff/10010101.json) 使用默认反伤比例 `0.25`，实际吸收时按 `AbsorbedDamage * Input.ReflectRatio` 计算。输入按名称匹配，创建时求值并按声明顺序保存。未知参数、重名、类型不符、缺少必填项和循环引用会导致编译失败。使用 `OwnerAbility` 的 Buff 要求所有引用技能声明对应名称和类型的变量。

**实例与同源合并**　`Owner` 是持有者，`Caster` 是施加者。按提交顺序结算，前面的伤害已致死时跳过施加。默认每次施加创建新实例。启用 `mergeSameSource` 后，同一持有者、施加者和 Buff ID 再次匹配时复用已有实例，保留原输入、施法上下文、局部变量和周期进度。不同来源各自计时。每名持有者最多 32 份，满额仍可合并。Action、Area 和 Toggle 绑定均与同源合并互斥。

**施加与叠层**　新实例登记后先执行 `OnCreate`，再执行 `OnApply`。同源合并时先重置时长，按 `maxStacks` 更新层数，再执行 `OnApply`。`OnCreate` 和 `OnApply` 内的 `SetStacks` 立即更新层数。首次施加不触发 `OnStackChanged`，重施时仅在最终层数与施加前不同时触发一次。回调中移除自身后，本次施加的后续回调不再执行。

**周期**　按时间结束时 `duration` 不含终点。勾选“按跳数结束”后用 `tickCount` 和 `tickInterval` 代替持续时间，末跳执行后才移除。同源合并或重置时长时保留下一跳时刻，从该跳开始重新计算剩余次数，`TickIndex` 按原时间轴递增。受韧性缩短的控制只支持按时间结束。

**控制 Buff**　在 Buff 的 `tags` 中选择一个具体的 `State.Control` 子标签。[当阳怒喝](../Data/MOBA/Json/Ability/100102.json)的技能图通过下面的节点引用[嘲讽](../Data/MOBA/Json/Buff/10010201.json)，该 Buff 用 `"tags": ["State.Control.Taunt"]` 关联[战斗规则表](../Data/MOBA/Json/BattleRules.json)中 `tag` 为 `State.Control.Taunt` 的行。

```json
{ "id": 5, "type": "CreateBuff", "source": "Enemy", "buffId": 10010201 }
```

每份 Buff 最多声明一种控制，可同时携带其他状态标签。查询 `State.Control` 能匹配任意控制，该父标签本身不能赋予 Buff。`State.Immunity.Control` 表示免控，属于独立分支。

创建和续期先检查免控，再读取当时的韧性。定身、沉默、缴械、眩晕、嘲讽、恐惧、睡眠和魅惑按韧性缩短，致盲、减速、击退和击飞保留原时长。
免控或有效时长为零时跳过整份控制 Buff，已有实例也不会续期。需要独立生效的伤害、属性修正或不同持续时间的效果应分开配置。
新实例在 `OnCreate` 前登记控制，在 `OnRemove` 前解除。控制仲裁见[战斗冲突规则](#战斗冲突规则)。

**Buff 属性修正**　固定加成通常只需在 `OnCreate` 接一个 `AddModifier`，留空 `key`。匿名修正每次执行都会独立添加。
例如北海箭雨用 `State.Control.Slow` 声明减速，在 `OnCreate` 给 `MoveSpeed` 添加 `MultiplyCompound` 修正，`expression = 0.65` 表示保留 65% 移速。同源合并保留已有修正，移除时在 `OnRemove` 之前一起撤销。

需要动态调整时，填写同一实例内区分大小写的 `key`。首次执行添加修正，后续同名写入在一次提交中先移除旧修正，再分配新句柄添加修正。不同 Buff 实例互不影响。
例如将 `OnCreate` 和 `OnStackChanged` 都接到同一个 `AddModifier`，设置 `key = power`、`attribute = AttackDamage`、
`operation = AddBase`、`expression = 10 * StackCount`。从 1 层变到 3 层时，攻击力加成从 10 变为 30。
若要在 Buff 结束前撤销这项加成，可执行 `RemoveModifier` 并填写 `key = power`。Buff 继续生效，之后可以用同一个键重新添加。
属性和运算须符合[属性修正规则](MobaHeroAttributes.md#运行时读写)。表达式失败或数值越界时节点返回失败，原修正保持不变。

**技能槽位覆盖**　[单位技能组件](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/Components/BattleUnitAbilityComponent.cs) 维护基础技能和由 Buff 授予的覆盖。每个 Buff 实例可以同时覆盖多个槽位，每个槽位最多授予一次。可选槽位为 `BasicAttack`、`Skill1`、`Skill2`、`Skill3`。普攻槽只能装配普攻，其他槽只能装配主动技能。

同一槽位最后授予的覆盖生效。撤销后恢复上一份仍生效的覆盖，没有覆盖时恢复基础技能。同源合并保留授予顺序。需要换成另一技能时，先执行 `RemoveAbilityOverride` 再执行 `AddAbilityOverride`。每份主动技能独立计算冷却，基础技能在被覆盖期间继续冷却。普攻共用攻击时钟。

覆盖技能起手时保留授予它的 Buff 输入，通过 `OverrideBuff.Input.参数名` 只读访问。技能编辑器按来源 Buff 列出参数，加载时校验每个来源的名称和类型。`OnAbilityCommit` 与 `OnBasicAttackRecoveryStart` 的 `IsOverride` 表示当前 Buff 实例是否授予了本次实际使用的技能，撤销覆盖不会改变事件内的判断结果。

普攻出手逻辑执行完后，`Recover` 按创建顺序通知持有者的 Buff，再进入后摇并执行技能图的 `AbilityRecoveryStartSeq`。需要持续覆盖时，保留 `OnCreate` 的覆盖节点即可。

**回调上下文**　`BuffContext` 持有输入、局部变量、施加者、持有者和层数。执行回调前，`BuffGraph` 将本次参数写入 `Context.Variables` 末尾的临时变量槽。仅普攻结算前的倍率与附伤参数可写，其他回调参数只读。例如 `OnDamageTakenSeq` 可直接读取 `Attacker`、`HealthLost` 和 `IsDirect`。回调退出时清除本次参数，保留局部变量的修改。嵌套回调返回时恢复外层参数。新增参数时，在 `BuffGraphDefinition` 声明名称和类型，在 `BuffGraph` 按声明顺序写入值。编辑器和图编译器共用这份声明。

| Buff 图入口 | 触发时机 |
| --- | --- |
| `OnCreate` | 新实例登记后执行一次，初始 `StackCount` 为 1，适合初始化局部变量、添加护盾和固定属性修正。初始赋层不会触发 `OnStackChanged` |
| `OnApply` | 每次成功施加后执行，包括首次施加、同源叠层和满层重施。可读本次施加后的 `StackCount`。手动改层或单纯重置时长不会触发 |
| `OnStackChanged` | 同源合并增加层数或 `SetStacks` 改变层数时触发，`PreviousStackCount` 为旧层数，`StackCount` 为新的总层数。重复设置相同层数不会触发。手动改层不会自动续期 |
| `OnTick` | 从生效时间起每隔 `tickInterval` 秒执行，`TickIndex` 从 1 开始。连接此端口时至少间隔一帧，未连接时设为 0 |
| `OnBasicAttackRecoveryStart` | 普攻出手后、进入后摇前执行一次，不等待弹道命中。取消前摇、目标失效或超距不触发，失明仍触发。可读取 `AttackTarget`、`AttackDamage` 和 `IsOverride`。只有本击使用当前实例授予的普攻时，`IsOverride` 才为 1。`OwnerAbility` 仍指向施加 Buff 的技能 |
| `OnAbilityCommit` | 持有者提交技能后、执行该段效果前触发，`AbilityId` 为本次提交的技能，`IsOverride` 表示本次技能是否由该 Buff 实例授予 |
| `OnDamageTaken` | 对应 `OnDamageTakenSeq`（JSON 字段 `onDamageTakenSeq`）。持有者受伤时可读伤害来源 `Attacker`、实际扣血 `HealthLost` 和 `IsDirect`。周期伤害或派生伤害的 `IsDirect` 为 0 |
| `OnOwnerDeath` | 对应 `OnOwnerDeathSeq`（JSON 字段 `onOwnerDeathSeq`）。持有者确定死亡后、清理普通 Buff 前执行一次。灵幡拦截致死伤害、复活、召唤物到期或撤离均不触发。`Killer` 为只读的致死来源，可能无效。可用 `SetStacks` 直接修改当前 Buff 的层数 |
| `BeforeBasicAttackResult` | 持有者的普攻通过免疫和格挡检查后、减伤前触发。只读 `HitTarget` 和 `BaseDamage`。`BaseDamageMultiplier` 初始为 1，`BonusDamage` 初始取 `Damage.bonusExpression` 或 0。按 Buff 创建顺序读取和写回这两项，最终原始伤害为 `BaseDamage × BaseDamageMultiplier + BonusDamage`，只结算一次 |
| `AfterBasicAttackResult` | 持有者的普攻伤害结算成功后触发。可只读访问上述四项的最终值。`HitTarget` 为命中者，`RawDamage` 为原始伤害，`ShieldAbsorbed` 为实际吸收量，`HealthLost` 为实际扣血。护盾全吸收仍触发，格挡、免疫或落空不触发 |
| `OnWallHit` | 仅限 `State.Control.Knockback`。支持 `Dash.OnHit` 创建的动作绑定推行和 `Knockback` 创建的独立轨迹。被推者撞墙时触发，`Owner` 指向被推者，可给它另加眩晕 Buff |
| `OnRemove` | 到期、持有者死亡（英雄的技能被动除外）、执行 `RemoveSelf`（`Consumed`）或按 ID 主动移除时触发一次，`RemoveReason` 为 `BuffRemoveReason` 的数值。到期和周期同帧时优先移除。对局卸载直接清理 |

例如，被动需要在死亡时清除连击计数并恢复初始层数，可在 `OnOwnerDeath` 下用 `Set` 将已声明的局部变量 `Hits` 设为 `0`，再执行 `SetStacks`（`expression = "1"`）。后续节点读取 `StackCount` 时立即得到 `1`。

例如一个 Buff 的 `duration` 为 3 秒，`tickInterval` 为 1 秒。生效时依次执行 `OnCreate`、`OnApply`，第 1 秒和第 2 秒分别执行 `OnTick`，第 3 秒到期只执行 `OnRemove`。如果第 1.5 秒按实例 ID 调用 `BattleBuffSystem.ResetDuration`，只把到期时间推到第 4.5 秒。后续周期仍在第 2、3、4 秒触发，`TickIndex` 依次为 2、3、4。

参见[多实例和施法共享](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/CreateBuffContexts.json)、[重置时长和移除](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/CreateBuffLifecycle.json)、[同帧结算](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/CreateBuffSettlement.json)与[作用域校验](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/CreateBuffValidation.json)。模拟工具可直接驱动独立配置中的[生命周期回调](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/BuffContext.json)，没有 `OwnerAbility`。

**扩展**　在共享战斗库继承 [GraphNode](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/AbilityNode.cs)，
在 `AbilityNodeKind` 和 `GraphNode.Create` 登记新节点。通用节点直接实现 `Execute(GraphContext)`，限定上下文的节点继承 `GraphNode<TContext>`。用 `AbilityNodeConfig` 的 `NodeField` 标注指定适用节点、变量类型、枚举或事件端口。
[编辑器](../Client/MOBA/Assets/Moba/Editor/AbilityEditorWindow.Graph.cs)按节点类型缓存反射结果，可在 `Brief` 中定义该类型的默认卡片摘要。
节点只持有参数和编译后的变量绑定，执行状态放入上下文。新增弹道行为继承 `BattleProjectile`，复用编号、固定步长积分和发布流程。
新增影响后续模拟的状态要同步更新回放摘要，新增表现字段需核对[快照协议](Protocol/MobaBattleFrameSnapshot.md)。

### 战斗标签

**MOBA → 战斗标签编辑器** 维护共享的 [BattleTags.json](../Data/MOBA/Json/BattleTags.json)。技能和战斗规则编辑器也可通过“管理标签”进入。

- 词典按树保存。根节点放在 `tags` 数组中，下级节点放在各自父级的 `children` 数组中。每一级都要填写本级名称 `name` 和非空的 `description`。可选的 `displayName` 用于树、选择器和矩阵的短名称。
- 左侧按 ID、路径、显示名称或说明搜索，中间显示标签树。悬停可查看完整说明。点击“新建根节点”或已有节点旁的“+”，逐级添加并填写说明。例如在 `Ability.Skill.Displacement` 下新增 `Dash`，只填写 `Dash`。编辑器预览完整路径，技能和规则仍使用完整路径。
- 右侧可编辑各级显示名称和说明、复制路径和 C# 成员名。根节点、父节点和叶节点均可用于查询。具体赋值范围由使用标签的配置决定。修改本级名称会连同子标签一起更新路径。删除前需先移除下级标签。
- 重命名和删除标签只修改词典。使用旧路径的配置和 C# 代码需同步更新。
- 修改先保留在窗口内。点击“保存并编译”会校验标签定义、写入词典并触发 Unity 编译。直接修改外部词典后，在窗口重新加载并点击“重新编译”。词典变化还需要重新编译服务端。技能引用已有标签只需改技能 JSON。

[生成器](../Server/MOBA/Moba.BattlePropertySG/BattleTagGenerator.cs) 按同级名称的序数顺序深度优先遍历，生成强类型成员和子树区间。每个名称以大写英文字母开头，只含英文字母和数字，根节点不能使用保留名 BattleTags。缺少说明、名称含点号、同级重名或仅大小写不同都会报 MBT001。

- 技能编辑器在基础配置中编辑顶层 `tags`。技能和状态规则可选择 `Ability` 本身及其任意下级标签。旧的 `conflict.tags` 会在加载时报错。
- [BattleTagContainer](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Tags/BattleTagContainer.cs) 只保存显式加入的标签。持有 `Ability.Skill.Displacement.Dash` 时，`HasTag(BattleTags.Ability_Skill_Displacement)` 为真，`HasTagExact` 为假。空条件的 `HasAll` 为真，`HasAny` 为假。
- `statusRules[].tag` 使用与 Buff 相同的完整控制标签。每个支持的控制标签必须且只能配置一行。控制 Buff 能否净化取决于该行的 `dispellable`，非控制 Buff 才使用 `State.Dispellable`。
- 状态限制的 `block` 按操作类型匹配，`blockAbilityTags` 按技能标签匹配，任一命中即受限。选中状态可增删禁止标签，矩阵按已引用的标签显示列，预览列出命中的路径。定身通过位移父标签同时限制冲刺和闪现。
- 标签 ID 只在当前词典内有效。配置和 JSON 用例使用完整路径，联机按[开局配置摘要](Protocol/MobaBattleSerialization.md#开局数据)核对本局技能标签。

### 战斗冲突规则

**MOBA → 战斗规则编辑器** 编辑[全局规则 BattleRules.json](../Data/MOBA/Json/BattleRules.json)。[BattleRulesConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Share.Data/BattleRulesConfig.cs) 使用[单例配置](Data/DataProjects.md#json-配置与生成的-loader)，无需 ID。双端通过 `BattleRulesConfigLoader.Load()` 读取并编译为共享的只读规则。缺行、重复行、未知枚举、无效阶段和冲突的优先级均报错。

| 页签 | 查询方式 | 生效范围 |
|---|---|---|
| 意图冲突 | 按待处理意图选行，按新操作选列。新移动或独立能力可保留、清除或拒绝，普攻或普通技能可替换或拒绝 | 已接入[指令仲裁](Protocol/MobaBattleInput.md#战斗指令与操作意图) |
| 动作冲突 | 按能力类型和阶段选择行。新操作可允许、打断或拒绝。已有移动单独选择继续、暂停或清除 | 已接入普攻前摇与后摇 |
| 状态限制 | 按 `State.Control.*` 标签配置禁止项、旧意图处理、打断阶段、强制行为、优先级、能否净化和[控制状态图标与表现](MobaPresentation.md#控制状态图标与表现) | 已接入禁止项、旧意图处理、打断、嘲讽追击、恐惧逃离、推行和净化 |
| 规则预览 | 组合待处理意图、当前动作及阶段、新操作和多项状态，查看规则来源。连续普攻可选同目标。读取窗口中的全局草稿和已保存技能 | 不修改配置或对局 |

**MOBA → 技能编辑器 → 冲突规则** 始终显示 `activationGroup`，默认值为 `Exclusive`。独立组 `Independent` 仅用于自身点击或开关，要求无前后摇、无位移和引导、超距策略为拒绝。[浴血长驱](../Data/MOBA/Json/Ability/100502.json) 使用独立组，默认保留正在等待的普攻。激活组与表示单次或重复激活的 `ActivationPolicy` 分开。

技能编辑器在一张表中显示当前技能和已保存的全局规则合并后的结果。行对应待处理意图或 `AbilityPhase`，前四列使用 `BattleOperation`，最后一列 `existingMovement` 表示进入该阶段前已有的移动。
灰色表示继承，蓝色粗体表示当前行显式覆盖。悬停查看当前格子的实际影响。例如，前摇时 `Move = Reject` 拒绝摇杆起步，`existingMovement = Suspend` 暂停已经开始的移动并保留方向。左键选择新值，右键清除当前单元格的覆盖。带星号的阶段已不适用，需清除旧覆盖或恢复该阶段。
例如要让移动打断本技能前摇，在 `Windup` 行的 `Move` 列选 `Interrupt`。这项修改只影响前摇，其他阶段保持原规则。

- 当前等待的技能用 `intentOverrides` 覆盖技能意图行。新技能不能用自己的覆盖绕过旧请求的限制。
- 动作默认使用全局阶段规则。编辑器按阶段将改动写入 `phaseOverrides`。已有 JSON 中的 `actionOverrides` 仍会生效，优先级低于阶段覆盖。省略字段或在 JSON 中写 `Inherit` 继承上一层。编辑器恢复继承时会移除相应字段，最后一项覆盖清除后默认组无需保留 `conflict`。前后摇取正时长，按住和蓄力取输入方式，引导和位移取 `Ability.Skill.Channel` 和 `Ability.Skill.Displacement` 标签。含 `Wait` 的技能可覆盖 `Executing` 阶段的冲突规则，默认暂停移动、拒绝普攻及普通技能，允许独立技能。
- [据水横盾](../Data/MOBA/Json/Ability/100101.json)、空手夺刃、霹雳炮在等待激活时保留移动后的能力请求，按住或蓄力阶段允许新移动并保持已有移动。[黄天雷阵](../Data/MOBA/Json/Ability/100303.json) 在引导阶段允许移动与普攻打断，拒绝其他普通技能。
- 每位英雄通过 [BattleControlArbiter](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Intent/BattleControlArbiter.cs) 合并所有生效来源的禁止项。每种状态首次生效时按打断表结束匹配的动作，最后一个来源移除后解除对应限制。受限意图按 Clear、Suspend、Keep 取最强限制。GM 调试开关独立持有状态，关闭时保留同类技能控制。
- 仲裁器按 `forcedBehavior` 和 `priority` 选出一种强制行为。优先级较高者生效，同优先级取较晚施加者，同时生效则取较小 Buff ID。`None` 只提供限制，`Disable` 暂停较低优先级行为，`Taunt` 发出强制普攻意图，`ForcedMovement` 把推行交给对应冲锋。被压制的 Buff 继续计时。来源变化后重新仲裁，恢复仍有效的行为。玩家指令始终检查全部限制。
- 预览先合并状态。禁止项和打断阶段取并集，仅对受限的待处理意图按清除、暂停、保留的顺序取最强限制。强制行为单独取最高优先级，模拟净化会先移除可净化项。随后仲裁新操作，任一层拒绝都不会提交新操作造成的替换或打断。状态本身已造成的清除或打断仍生效。

### 目标选择

[BattleTargetingSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Targeting/BattleTargetingSystem.cs) 提供双端只读查询。服务器在处理指令时使用权威定点位置。客户端只预览操作，不预测能力意图。单位锁定随普通属性在房间内共享，界面只读取本人锁定。候选列表、瞄准位置和路径不进入快照。

- `ResolveTarget` 首次解析。普攻点选指定敌人，指定目标无效时拒绝。没有点选时先复核当前普攻锁定，再尝试自动搜索。目标相同则保留旧序号。主动技能不会自动改选目标。
- `TryFindTarget` 以来源判阵营，以查询中心算距离。遍历英雄，过滤阵营、存活、可见、可选中和半径。比较未提前量化的距离平方，等距时取较小的局内实体 ID。当前英雄互见，存活英雄可选中。
- `ValidateTarget` 只复核原目标。权威意图更新时清除失效的单位锁定，失效后没有新输入就不再搜索。玩家点选、已有锁定均不受自动搜索半径限制。

**MOBA → 战斗规则编辑器 → 意图冲突** 可编辑 `basicAttackAcquireRange`，默认 8 米。普攻实际搜索半径取配置与当前普攻射程的较大值。判断是否能出手仍按 `AbilitySpec.CastRange` 比较中心距离，等于射程时允许，不加碰撞半径。

| 目标 | 处理方式 |
|---|---|
| 自身 | 输入 None，解析为施法者局内 ID |
| 方向 | 只在首次提交时归一化非零向量，不要求前方存在敌人 |
| 落点 | 地图外请求直接拒绝。意图保留地图内的原请求点。起手时按施法者当前位置和 `ClampToRange` 计算有效落点，[预警与命中](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/ArrowRainClamp.json)共用该点 |
| 敌方或友方单体 | 按阵营校验，友方允许自己。超距时按 `Reject` 拒绝或按 `Chase` 保留目标 |
| 两个敌人 | 保留选择顺序，两名不同的敌人都要在施法者射程内，任一失败则整体拒绝 |

`Ready` 表示目标条件满足，`RequiresChase` 表示超距且允许追击。普攻在目标就绪、间隔与状态允许时进入前摇。配置了节点图的主动技能在目标就绪、冷却结束、法力充足且动作允许时起手。

### 追击与移动控制

[移动控制系统](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementControlSystem.cs) 在整帧输入结束后复核单位锁定。普通移动时，非零摇杆驱动 Manual，回中后仅 RequiresChase 进入 Chase，其余为 None。锁定失效时撤销能力意图，不影响正在进行的手动移动。

地面单位未被定身时，移动控制系统根据控制仲裁器选出的行为优先生成本步强制移动指令。魅惑借用追击路径，以当前移速的 60% 靠近施法者，进入 1 米内或寻路失败时停步。恐惧按当前位置远离 Origin，以当前移速沿该方向移动，恰好位于原点时沿用当前朝向。移动组件只负责方向或路径积分。本步指令不改写摇杆、同步移速或快照结构。移动后的结算仍可能改变控制，跑步动画按帧末状态判断。

摇杆起步按意图矩阵仲裁。Clear 取消能力，Keep 允许手动调整位置并在松手后继续追击，Reject 保留原操作。持续转向和回中不触发新的意图冲突。普攻、斧下授首、撼军飞踢共用追击逻辑。进入射程保留意图，目标再次离开可继续追击，Once 只在后续激活成功时消费。

[追击路径](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleChase.cs) 按目标本步移动前的位置裁剪。首次追击、换目标、换意图、射程改变或旧路走完立即规划。其余情况需同时达到重规划间隔和目标位移，默认 0.2 秒与 0.5 米，在战斗规则编辑器的意图页修改。受限或零速时暂停推进。

目标失效、无路、无法进入射程、路径超长会结束请求。[选敌 GM](#选敌-gm) 的 `LastChaseFailure` 分别显示 TargetInvalid、NoPath、CannotReachRange、PathTooLong。建立新的独占请求或解除主控时清除上次失败记录。

### 5v5 席位与 AI 补位

- 蓝队使用 1～5 号席位，红队使用 6～10 号席位。进房优先加入真人较少的一队，平手优先蓝队，取该队第一个空位。
  真人可以点击任意空位换座或换队，目标 Game 按当前成员关系裁决。离房释放席位，清空选角和就绪。
- 等待阶段只统计真人。开局时服务端校验房主、房间状态和每个真人的会话、英雄、就绪状态。无需满员或两队人数相等。
- 服务器按席位号生成 [BattleSeat](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/BattleSeat.cs) 阵容。真人保留所选英雄，
  AI 按席位顺序循环使用升序英雄 ID，`AvatarId` 为空。AI 不创建局外 Avatar、连接或输入队列，不参与房主转移和就绪校验。
- 房间从本局分配器按席位取 ID，生成随机种子和出生姿态。原型阵型的蓝、红队分别在 X = −65、+65 处面向对方，队内 Y 依次为 −4、−2、0、2、4。
  同队相邻中心间隔 2 米，此阵型要求 `0 < PathingRadius < 1`。英雄编辑器的「移动」区配置寻路半径，「基础信息」区配置战斗碰撞半径 `CollisionRadius`。新增寻路半径时需要重新烘焙地图。
- 服务端一次编码[开局数据](Protocol/MobaBattleSerialization.md#开局数据)，同一局向各真人发送相同的 593 字节。静态定义只传英雄 ID 和四个能力 ID。客户端核对协议、布局摘要、配置摘要、房间和本人席位后，使用统一的 `BattleStartTimeUs` 启动。
  接管会话从空间快照取得对局 ID，通过 `RequestBattleLineup(roomId, battleId)` 取得原始开局包。发送成功后仅该成员下一份快照从全量开始。
  开局包只描述第 0 帧，不能恢复进行中的动态玩法状态。
- 结束对局清空阵容及真人就绪状态，保留仍在房间内的真人席位和选择。下次开局重新补位。
  每个 AI 席位有独立的英雄和碰撞体，当前保持静止。[M6](MobaDevelopmentPlan.md#m6-英雄战斗框架与技能) 让待机英雄参与受击、控制和复活，[M7](MobaDevelopmentPlan.md#m7-单路战场与对局闭环) 接入补位 AI 的自主移动、索敌和攻击。

## 双端共享战斗逻辑

客户端和服务端分别创建自己的战斗对象。下图表示对象的持有关系。

```text
MobaGameInstance                               ServerMOBASpace
└─ CurrentBattle · ClientBattle                 └─ CurrentBattle · ServerBattle
   ├─ BattleId                                     ├─ BattleId
   ├─ Players · ClientBattlePlayers                ├─ Players · ServerBattlePlayers
   ├─ Input · ClientBattleInput                    ├─ Input · ServerBattleInput
   │                                               │  └─ 每位绑定玩家一个 PlayerInputQueue
   ├─ FrameStateSync · ClientBattleFrameStateSync  ├─ FrameStateSync · ServerBattleFrameStateSync
   ├─ Timeline · ClientBattleTimeline              ├─ BattleEntityIdAllocator
   ├─ Prediction · ClientBattlePrediction          ├─ FixedTickScheduler
   ├─ FixedTickClock (本地空局)                    │  └─ FixedTickClock
   ├─ Battle · BattleInstance                      │
   └─ Presentation · BattlePresentation            └─ Battle · BattleInstance
```

[BattleInstance](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/BattleInstance.cs) 与定点数、二维几何、随机数、固定帧时钟共用一个程序集 `Moba.Shared.Battle`。
Unity 按 [asmdef](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Moba.Shared.Battle.asmdef) 编译。
[服务端共享工程](../Server/MOBA/Moba.Shared.Battle/Moba.Shared.Battle.csproj) 递归编译同一目录的源码。
`Moba.Client` 和 `Moba.Server` 各自引用本端的编译产物。共享逻辑仅依赖标准类库，不读取系统时间，不引用 Unity、DEGF 实体、网络或表现层。

两端驱动直接持有按职责命名的模块，显式安排初始化、逻辑帧和清理顺序。
`BattleSystem` 留给 `BattleInstance` 内部的共享玩法系统，`Component` 留给局内实体组件。共享模拟不持有驱动模块。

驱动层提供 `FixedFrameContext`，每次调用 `Battle.FixedTick(context)` 推进一个逻辑步。
`BattleInstance.CurrentFrameID` 初始为 0，只接受 30 Hz 且帧号为上一帧加一的上下文。跳帧、重复帧或帧率不符会抛出异常。
联机客户端从权威帧建立预测基准，随后按预测目标前进。预测完成帧与服务器实际完成帧分开记录。

### 局内系统与实体

`BattleInstance.Init(initData, map, initialMode, input)` 通过 `RegisterSystems` 注册全部 [BattleSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems)，再按注册顺序逐个调用 `Init`。
`OnInit` 只使用已完成初始化的依赖。**所有系统都初始化成功后，才调用 `BattleEntitySystem.CreateInitialEntities()`。**
即使后续在实体系统之后注册新系统，英雄装配组件时也能访问它。实体创建完成才设置 `IsInitialized`。

| 注册顺序 | 系统 | 单局职责 |
| --- | --- | --- |
| 1 | `BattleInitDataSystem` | 持有只读 `BattleInitData`，提供对局 ID、种子、开局时间和按席位排序的英雄初始数据 |
| 2 | `BattleRandomSystem` | 由种子建立一条[确定性随机流](Foundation/DeterministicRandom.md)，提供取值、概率判断、保存和恢复状态 |
| 3 | `BattleCollisionSystem` | 创建[碰撞世界](Foundation/CollisionWorld.md)，管理碰撞体到实体 ID 的映射 |
| 4 | `BattleEntitySystem` | 建立实体索引和有序集合，第二阶段才创建英雄 |
| 5 | `BattleNavigationSystem` | 注册静态墙体、校验出生点，提供[目标修正、直线检测和寻路](MobaNavigation.md) |
| 6 | `BattleTargetingSystem` | 按需搜索、解析和复核目标，不主动扫描或持有锁定 |
| 7 | `BattleHeroRespawnSystem` | 权威端移除到期防御和护盾，复活到时的英雄 |
| 8 | `BattleManaSystem` | 权威端在每个整秒为存活单位回复 8 点法力，上限封顶 |
| 9 | `BattleBuffSystem` | 权威端处理到期、周期回调和状态变化 |
| 10 | `BattleSummonSystem` | 处理召唤物到期，结算后统一提交增删 |
| 11 | `BattleWorldSnapshotSystem` | 帧末采集世界快照，客户端应用世界状态并同步召唤物代理 |
| 12 | `ServerBattleInput` 或 `ClientBattleInput` | 服务端按玩家维护输入队列，客户端在预测与重放时消费本人输入，离线模拟按记录提交输入 |
| 13 | `BattleIntentSystem` | 解析目标并仲裁，按序更新移动与能力意图 |
| 14 | `BattleControllerSystem` | 权威端按单位编号升序调用已绑定的控制器 |
| 15 | `BattleAbilitySystem` | 权威端复核目标，推进普攻和节点图技能的起手、提交和后摇，登记攻击间隔或技能冷却 |
| 16 | `BattleMovementControlSystem` | 权威端复核锁定，优先处理魅惑和恐惧，再选择手动方向或追击路径。预测端仅接管摇杆 |
| 17 | `BattleMovementSystem` | 根据方向或路径推进参与模拟的单位，预测端跳过追击 |
| 18 | `BattleAreaSystem` | 权威端按单位 ID 维护区域成员，处理进出与到期 |
| 19 | `BattleProjectileSystem` | 按发射顺序推进追踪弹和直线弹，触发命中并移除失效弹道 |
| 20 | `BattleSettlementSystem` | 权威端按序处理伤害、治疗和调试输入，最后确认死亡 |
| 21 | `BattleAnimationSystem` | 根据生命和移动条件切换死亡、待机和跑步，预测追击保留权威动画 |

`RegisterSystems` 按初始模拟模式决定是否注册权威系统。服务端和离线录像重算都使用 `Authority`，联机客户端从快照恢复资源、生命阶段和护盾。输入系统由各端注入。
系统通过 `Battle.GetSystem<T>()` 获取。初始化和逐帧更新共用同一个系统列表，销毁时逆序清理。
`BattleInstance.FixedTick` 校验帧号和帧率后用一个 `for` 循环顺序调用所有系统的 `FixedTick`，全部完成才提交帧号。仅提供查询的系统沿用空实现。
逻辑步内禁止重入、增删系统或销毁对局。玩法结束条件统一留给帧末最后一个系统判定，外层驱动在逻辑步完成并同步最终状态后销毁对局。当前尚未接入胜负判定。
[模拟模式](MobaNetworkTiming.md#权威状态与模拟状态分离)由实体持有，服务端全部为 `Authority`，客户端初始化时全部为 `Proxy`，预测就绪后仅本人为 `Prediction`。
各系统只推进参与模拟的实体。相同种子还需要相同的取值顺序和参数才能复现结果，表现层不得消耗局内随机流。

`BattleEntitySystem.Entities` 按创建顺序遍历，`GetEntity` 和 `TryGetEntity` 按 ID 查询。真人和 AI 均为
[BattleHero](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/BattleHero.cs)，阵营与英雄配置来自冻结的 `Seat`。
[BattleUnit](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/BattleUnit.cs) 统一装配属性、生命、护盾、资源、技能、Buff、控制、姿态、碰撞、意图、动作、移动和动画。英雄另有席位、复活和按席位同步的快照。单位定义允许空技能槽，固定单位不接收方向移动、冲刺或闪现，也不追击超距目标。

**动态对象同步**　[BattleWorldSnapshotSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/BattleWorldSnapshotSystem.cs) 在帧末统一采集召唤物、弹道和区域。区域由 `BattleAreaSystem` 按创建顺序推进，最多同时存在 48 个，同一来源最多 8 个。施法者离场后区域继续生效。区域、弹道、Buff、动作和事件都不再引用来源时，快照移除离场身份。客户端从 `BattleFrameState.World` 获取区域中心和创建时的朝向。

**召唤物**<a id="召唤物"></a>　[BattleSummon](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/BattleSummon.cs) 与英雄共用 BattleUnit。召唤物有独立实体 ID、技能和控制，不占房间席位，不绑定玩家，也不参与英雄复活。

- **MOBA → 召唤物编辑器** 读写 [Json/Summon](../Data/MOBA/Json/Summon)。模板包含移动模式、基础属性、可选技能槽、行为与模型。技能编辑器选中 `SpawnUnit` 后可选择模板并直接打开编辑。寻路半径需要有对应的地图导航面。
- [元戎连弩](../Data/MOBA/Json/Ability/100701.json) 在射程内检查弩机能否站在落点，非法落点在扣蓝和冷却前拒绝。前摇结束时读取诸葛亮的法强，以 `40 + 0.25 * AP` 的整数部分覆盖[弩机](../Data/MOBA/Json/Summon/10070101.json)的攻击力。覆盖只写本次出生值，主人后续属性变化不影响已架设的弩机。可覆盖攻击力、最大生命、护甲、魔抗和法强。
- 弩机有 500 生命，射程 6 米，间隔 1 秒，前摇 0.2 秒，使用[独立普攻](../Data/MOBA/Json/Ability/100704.json)发射追踪弹。行为为 `AutoAttack`，目标离开射程后重新选敌。固定单位不追击。
- 结算末尾统一提交增删，新单位下一步开始决策。每位主人最多保留一台，持续 15 秒，替换、到期和主人死亡都直接撤机，被击毁则正常产生死亡事件。离场清理锁定、碰撞、Buff 和控制器，已发射的追踪弹保留实际来源和主人 ID。
- 联机代理、插值和回放跳转按[世界快照](Protocol/MobaBattleFrameSnapshot.md#世界快照)增删单位。录像重演时由行为重新产生召唤物指令。席位英雄的外部输入仍按原流程记录。

**控制器与行为**　[BattleControllerSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Controller/BattleControllerSystem.cs) 在权威端维护单位和控制器的一对一绑定。没有控制器的单位仍参与战斗结算。解绑清理当前操作，销毁单位先撤销绑定。遍历中解绑立即生效，新绑定在下次遍历时生效。

- [PlayerController](../Server/MOBA/Moba.Server/Battle/PlayerController.cs) 消费会话队列，死亡期间也处理指令并推进确认。补位英雄保持待机。
- [AIController](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Controller/AIController.cs) 在存活且无强制行为时每步决策一次。行为读取 `AIContext`，控制器分配序号并向同一个意图系统提交指令。录像按顺序保存提交的指令，回放时只重放输入。
- `PriorityBehavior` 按声明顺序调用子行为。`Pass` 继续尝试，`Keep` 保留当前操作并结束本次决策，`Command` 提交一条指令后结束。指令被拒绝时等下一步重新决策。
- `AutoAttackBehavior` 保留有效锁定，不打断当前动作和移动。首次选敌按实际普攻射程取最近的可见、可选敌人，等距取较小的实体 ID。普攻间隔、追击、技能覆盖与控制限制沿用单位规则。

召唤物按模板指定的行为自动绑定控制器。其他单位需要自动攻击时可在权威端注册后显式绑定。

```csharp
battle.GetSystem<BattleControllerSystem>().Bind(unit.Id, new AIController(new AutoAttackBehavior()));
```

**组件命名**　所有局内实体组件继承 [BattleEntityComponent](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/Components/BattleEntityComponent.cs)。
可跨实体复用的组件命名为 `BattleEntityXXXComponent`。英雄、小兵、野怪和塔等实体子类直接复用通用组件。需要专属实现或重写行为时，使用对应实体类名作为前缀，例如 `BattleHeroXXXComponent`。
类名和文件名保持一致。实体上的访问入口使用简短的职责名称，例如 `hero.Attributes` 和 `hero.Abilities`。

- `hero.Attributes` 直接返回 `BattleEntityAttributeComponent`，持有生命、法力、上限及其他战斗属性，负责即时写入、可撤销修正和属性通知，详见[运行时读写](MobaHeroAttributes.md#运行时读写)。
- `hero.Life` 维护生命阶段、复活时刻、临时免疫与格挡，保留最近的致死记录。`hero.Shield` 在权威端管理局部句柄和吸收明细，对外同步三类护盾总量。
- `BattleEntityResourceComponent` 负责扣血、治疗、扣蓝、回蓝和带原因的业务通知，直接读取属性组件。客户端从快照静默还原属性组件，预测期间不结算资源。
- `BattleUnitAbilityComponent` 为已装配的每个槽位持有一个 [AbilitySpec](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/Components/BattleUnitAbilityComponent.cs)。固定槽位由本地定义建立，不进入逐帧快照。
- `hero.Buffs` 提供单位上的 Buff 查询，权威端读取生效实例，代理读取同步状态。
- `hero.Controls` 管理技能控制来源与调试状态，统一仲裁当前强制行为、操作权限、动作打断及意图清理。控制的时长和移除由 Buff 系统负责。
- `BattleEntityTransformComponent` 持有定点位置和朝向。调用 `SetPosition` 时，碰撞组件会同步移动圆形碰撞体。
- `BattleEntityCollisionComponent` 用出生点和半径注册单位层碰撞体，销毁时解除位置订阅并注销碰撞体。查询只提供几何结果，当前不处理推挤或伤害。
- `BattleUnitIntentComponent` 保留摇杆方向和待处理的能力请求。通过普通属性同步手动方向、锁定槽位、两个目标 ID 和按住操作的开始序号。详见[战斗指令与操作意图](Protocol/MobaBattleInput.md#战斗指令与操作意图)。
- `BattleEntityActionComponent` 保存当前主动作的序号、能力槽位、阶段、阶段开始时间和持续时间。
- `BattleEntityMovementComponent` 以 `BattleMovementState` 保存路径、游标、段进度、积分余数、速度和移动限制。路径和追击缓存只参与权威模拟。控制来源、移动限制、方向积分余数和移速通过普通属性掩码同步。
- `BattleEntityAnimationComponent` 保存当前和上一段动画的类型、序号及进入时间，供[联机与回放采样](MobaPresentation.md#联机与回放动画)。
- `BattleProperty` 独立于 DEGF 属性。席位和半径标为 `Initial`，位置、朝向、移动、有效属性和当前资源标为 `Sync`。引用和碰撞句柄仅在本端有效。
  开局使用固定布局。`Moba.BattlePropertySG` 递归展开标记成员，生成[帧快照与差异编解码](Protocol/MobaBattleFrameSnapshot.md#玩法接入约定)。

结束时先按创建逆序销毁实体，每个实体逆序清理组件，再逆序关闭系统。初始化失败沿用相同的清理入口，包含部分初始化的系统或实体。

## 对局身份与玩家控制关系

双端的 `Players` 分别管理本局的 [BattlePlayerBindings](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/BattlePlayerBindings.cs)。
映射只保存 ID。`BattleInstance` 不持有 Avatar、会话或房间成员表。

| 标识 | 约定 |
| --- | --- |
| `Avatar.Guid` | 房间成员身份。同一成员可以连续参战，连接会话由框架单独管理。 |
| `BattleId` | 服务端房间每次开局生成新的非空 `Guid`。同房重开时，即使成员和帧号都相同，也要区分两局。 |
| `BattleEntityId` | [局内实体 ID](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/BattleEntityId.cs) 封装 `uint`，零无效。跨局引用需同时携带 `BattleId`。 |
| `ColliderId` | 仅用于本局碰撞世界，独立于单位编号。 |

开局数据由房间使用 `ServerBattle.EntityIds` 分配十个非零编号。运行期的 `ServerBattle.AllocateEntityId()` 继续使用同一个分配器。
每局从 1 递增，解绑后不复用，溢出时抛出异常。客户端只使用下发的编号。

1. 双端在英雄创建完成后遍历冻结的真人席位。服务端 `Players.Init` 直接从当前房间成员表取得 Avatar，建立一对一映射，为每个真人创建一个输入队列。
   运行中的 `Players.BindPlayer` 还会校验当前对局归属和编号分配记录。重复绑定和双方任一方冲突都会抛出异常，保留已有关系。
2. 客户端在确认数据属于当前对局后，以服务端给定的 ID 调用 `Players.BindPlayer(avatarId, entityId)`。`Players.TryGetLocalEntityId` 查询本人主控单位。
   两端都可以通过 `Players.TryGetAvatarId` 反查玩家，`Players.UnbindPlayer` 按玩家 ID 解除双向关系。
3. 服务端处理输入时调用 `Players.TryGetControlledEntityId(battleId, avatar, out entityId)`。`avatar` 来自已认证的 RPC 所属对象。
   对局标识不符、玩家已离房或尚未绑定时返回 `false`。

战斗中断线保留绑定，旧会话输入失效。当前演示中，主动离房或退出登录会结束本局，其余成员回到等待状态。结束对局时两端清空映射和对局标识。
同房下一局可重新使用编号 1，上一局的 `BattleId` 无法通过新局的主控查询。

## 实时业务消息入口

双方启动同一 `BattleId` 的对局后，使用[两条 Avatar RPC](Protocol/RpcAndSystemCommand.md#moba-battle-messages) 传递二进制载荷。
[BattleMessageLimits](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/BattleMessageLimits.cs) 规定单次业务载荷的字节数，不计对局标识、数组长度和协议头。

| 方向 | 发送或采集入口 | 处理入口 | 载荷大小 |
| --- | --- | --- | --- |
| 输入上行 | `ClientBattle.Input.SendCommand(command, out seq)` | `BattleIntentSystem.ProcessInput` | 含指令头共 3～1,024 字节 |
| 状态下行 | `BattleFrameEncoder.PrepareFrame` → `Encode` | `ClientBattleFrameStateSync.ApplyPending` → `BattleFrameStateCodec.TryDecode` | 含快照头共 12～61,440 字节 |

- **输入**　客户端要求本人已完成入房、当前对局已绑定主控单位。上行只传 `BattleId` 和[编码后的指令](Protocol/MobaBattleInput.md)。
  Gate 确定发送者，Game 核对路由和会话。`ServerMOBAAvatar.SubmitBattleInput` 根据当前房间、对局和主控关系确定执行者，使用服务端记录的会话 ID。
- **状态**　服务端按房间成员单独发送。`ClientMOBAPlayerAvatar.ReceiveBattleState` 仅向当前已入房的本人交付本局状态。
  收发状态无需绑定主控单位，未绑定时本帧输入确认号为零。
- **交付**　输入与快照都在收包时校验公共头并按局入队。服务端在逻辑步开始时消费输入，客户端在渲染帧开始时处理快照。旧局消息直接丢弃。`UnInit` 清除队列和回调。

收包回调不推进 `BattleInstance` 或更新表现。双端共享[二进制编解码器](Protocol/MobaBattleSerialization.md)。
[输入头](Protocol/MobaBattleInput.md#共享指令格式)包含 `TargetFrameID`。只在操作时发送，预测运行时建议下一预测目标帧，提前量含上行额外缓冲，其他情况传 0。
服务器按收包下限和未来 4 帧窗口裁定计划帧，按玩家队列顺序消费。M4-09 在[快照头](Protocol/MobaBattleFrameSnapshot.md#传输格式)新增 1 字节反馈本人的输入到达余量，客户端与服务端需同步更新。详见[服务端调度与累计确认](Protocol/MobaBattleInput.md#服务端调度)。
客户端收到完整开局通知后建立主控绑定，单独的入房快照和状态帧均不会触发开局。

## 状态帧同步

每个服务端逻辑步结束后，`ServerBattle.FrameStateSync` 以 30 Hz 向就绪成员下发[权威快照](Protocol/MobaBattleFrameSnapshot.md)。
每位成员的当前会话首次收到 `Full`，后续 `Delta` 仅描述相对于前一权威帧的变化。补帧也逐帧发送。无变化时仍发送快照头。
`ClientBattle.FrameStateSync` 在每轮客户端更新开始时按序应用待处理快照，成功后才更新权威帧号、时间锚点与输入确认。同步不会重设本地时钟或直接修改视图。

客户端按 `ServerFrameID` 保存[最近 64 帧的权威状态](Protocol/MobaBattleHistory.md)，包括时间锚点、本人的累计确认和十名英雄的逻辑状态。
`ClientBattle.Input` 按提交顺序缓存最多 128 条未确认指令。只有快照应用成功时才按累计确认移除指令，结束对局时清空两份缓存。

`BattleFrameStateCodec` 按席位编解码英雄状态，移动字段由 `BattleMovementCodec` 处理。M4-05 更改了[快照业务载荷](Protocol/MobaBattleFrameSnapshot.md#移动状态)，双端必须同步更新。
差异只以前一权威帧为基准。整帧校验成功后，`ApplyProxyState` 更新代理实体及其碰撞体，保留预测实体和模拟帧号。
从权威帧恢复预测时单独调用 `RestoreFrame`。后续技能、属性等组件可在同一份 `BattleHeroState` 中增加续算所需的状态。

## 房间与战斗生命周期

| 生命周期 | 客户端 | 服务端 |
| --- | --- | --- |
| 房间就绪 | `MobaGameInstance.CurrentBattle` 为空 | `ServerMOBASpace.CurrentBattle` 为空 |
| 显式开局 | `game.StartBattle(initData)` 返回 `ClientBattle` | `room.StartBattle()` 返回 `ServerBattle` |
| 本局结束 | `game.EndBattle()` 清空回调和视图绑定 | `room.EndBattle()` 停止本局调度与回调 |
| 自动清理 | 离房、换房或退出游戏实例 | 房间开始清理前 |

客户端要求本人已完整入房且空间已初始化，服务端要求空间已初始化。双方都拒绝重复开局。
联机对局必须有非空 `BattleId` 和完整十席数据。保留的客户端无参或只传 ID 的入口仅启动本地空局，不建立主控绑定，也不能编码为联机开局包。

1. `StartBattle` 创建驱动并调用 `Init`。双端先调用 `BattleInstance.Init(initData, map, initialMode, input)` 初始化系统并创建实体，再绑定真人。客户端初始化表现，服务端启动调度。
   只有初始化成功后才设置 `CurrentBattle`。失败调用 `UnInit` 清理已初始化的状态。
2. 服务端在 `BattleInstance.FixedTick` 内依次恢复法力、消费到期输入、推进移动，完成后下发状态。联机客户端先应用快照，仅在本人预测运行时推进共享模拟。
   正向推进后执行可选的帧末回调，重模拟不触发回调。回调可以结束当前战斗，此时停止补帧和表现更新。开局由房间流程发起。
3. `EndBattle` 先清空 `CurrentBattle`，再调用驱动的 `UnInit`。客户端解除视图绑定，服务端停止调度。两端清除主控关系，最后各自调用 `BattleInstance.UnInit()`。
   清理后保留最终帧号用于日志，原碰撞体 ID 失效。初始化前和清理后均不能推进逻辑帧。

结束战斗后可以留在原房间。再次开局会创建新的时钟和模拟实例，服务端从第 1 帧重新推进，客户端建立新的视图绑定集合并等待本局权威基准。
后续结算消息也须按 `BattleId` 隔离。相关工作见[开发计划](MobaDevelopmentPlan.md#m2-实时联机与状态同步框架)。

## 客户端网络时间

`MobaGameInstance` 注册 [NetworkTimeSync](Foundation/NetworkTime.md)。本人世界快照应用后即在大厅开始校时，在房间等待和同房重开期间持续采样。
客户端可以通过 `GetGameSystem<NetworkTimeSync>().Clock` 查询估算的 Game 时间、RTT、抖动和偏移，使用前检查 `IsSynchronized`。
校时独立于 `ClientBattle`。[客户端战斗时间轴](MobaNetworkTiming.md#三条时间轴)以 `BattleStartTimeUs` 为第 0 帧，结合有效校时估算本局进度。`ClientBattle.FrameStateSync.ServerTimeUs` 仍表示最近应用的权威帧末时间。

## 客户端逻辑帧与表现插值

[Battle](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle) 根目录的 `ClientBattle.cs` 负责对局生命周期和每帧的调用顺序。其余脚本按职责分目录。

| 目录 | 职责 |
| --- | --- |
| [Logic](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Logic) | 玩家绑定、输入、本人预测和重放 |
| [Presentation](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation) | [表现层架构与通信规范](MobaPresentation.md)，包括场景、实体表现、Cue、指示器和镜头 |
| [Sync](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Sync) | 权威快照同步与历史、对局时间轴、网络采样、缓冲目标和播放速率 |
| [Diagnostics](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Diagnostics) | 调试命令、移动轨迹和战斗流量统计 |

收包后，`MobaGameInstance.Update()` 先调用基类更新局外系统，再驱动当前战斗。MOBA 不注册 `EntityUpdateSystem`。
战斗更新异常会记录本地帧号并结束当前战斗。

**预测条件**　校时有效、快照同步正常、已有本人绑定及首份全量时接管本人。`battle.debug.prediction` 在下一轮更新生效。关闭预测时恢复权威播放，重新开启后从最新权威帧续算尚未确认的输入。

1. [ClientBattle](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/ClientBattle.cs) 每轮联机更新先应用最多 64 份快照。每份成功的快照都将同步进度和英雄状态一起写入本局历史。空差异占一帧，无新快照时不重复采样。
2. `ClientBattle.Timeline` 每个渲染帧更新一次。校时有效且已应用全量后计算本人预测目标。远端播放只读取已应用的连续历史，按[缓冲余量动态调速](MobaNetworkTiming.md#表现时间动态调整)。
3. [ClientBattlePrediction](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Logic/ClientBattlePrediction.cs) 每轮最多从最新权威帧[恢复和重放](MobaNetworkTiming.md#本人校正与重放)一次，再按 30 Hz 向前推进最多 4 步。
   每步先按序执行到期输入，再运行共享模拟并保留相邻状态。重模拟最多 32 步，不占用正向预算。逻辑校正立即生效，表现层从重模拟前后相同的采样时刻计算偏差。
4. `ClientBattle` 按 `RenderFrameID` 查询相邻权威帧，将只读样本与本人的预测端点交给 [BattlePresentation](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/BattlePresentation.cs)。本人按本地进度插值，代理按 `RenderAlpha` [插值播放](MobaNetworkTiming.md#下行姿态缓冲与播放)。没有预测逻辑步也更新一次表现。
   本人插值位置叠加经过导航检查的显示偏移。旧偏移每轮只衰减一次，偏移不参与动画移动判定。
   每个实体视图的 `Pose` 组件将联机模型转速限制在每秒 1440°。本人直接向当前预测朝向转动，远端向播放时刻的插值朝向转动。每个渲染帧只应用一次转速上限。逻辑转向和位移立即生效。
5. [BattlePresentationEntityViews](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/BattlePresentationEntityViews.cs) 按实体 ID 管理表现对象，按席位更新英雄姿态和属性。Cue 收集动画覆盖后，动画采样器统一更新模型。[弹道视图](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/BattlePresentationCues.Projectiles.cs)按同一播放时刻采样箭的位置。[BattlePresentationCamera](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Camera/BattlePresentationCamera.cs) 跟随本人最终显示位置。只有小地图松手时平滑回跟，空格立即回跟。
   每个渲染帧只采集一次操作，按[移动与停止](Protocol/MobaBattleInput.md#移动与停止)提交。结束时释放视图、镜头、地图与资源句柄。

联机时 `CurrentFrameID`、`PendingFrames` 和 `InterpolationAlpha` 分别表示已模拟帧、待追帧数和本人预测插值进度。预测未运行时模拟帧号不推进。独立本地空局保留 `FixedTickClock`，只推进逻辑并通知帧末回调。

所有代理共用远端播放位置。`RenderBufferedFrames` 是当前实际余量，`SmoothedBufferedFrames` 是调速使用的平滑余量，`RenderTimeScale` 是下一段表现时间相对于本地单调时间的推进倍率。
余量耗尽后保持最新姿态，恢复时丢弃等待时间。跨缺口的全量重建历史并重置调速器。

[自适应缓冲大小调节](MobaNetworkTiming.md#网络抖动统计与自适应缓冲大小调节)默认开启。通过 `ClientBattle.NetworkStats` 查看输入迟到率、快照可用延迟分位数、播放耗尽次数和持续秒数。
`Timeline.TargetInputBufferFrames` 和 `TargetRenderBufferFrames` 是上下行目标。上行对照 `TargetPredictionLeadFrames` 和 `PredictionLeadFrames` 观察含半 RTT 的预测提前量，下行对照实际余量和表现时间倍率。`battle.debug.Adaptive off` 关闭自动调节后仍采样。

## 服务端逻辑帧

[ServerMOBASpace](../Server/MOBA/Moba.Server/ServerMOBASpace.cs) 在开局时创建
[ServerBattle](../Server/MOBA/Moba.Server/Battle/ServerBattle.cs)，由它持有本局的
[FixedTickScheduler](../Server/MOBA/Moba.Server/Timing/FixedTickScheduler.cs)，在 Game 线程上驱动权威模拟。

调度器从 `BattleStartTimeUs` 起算，将初始化耗时计入首轮调度。使用 `MonotonicTime.NowMicroseconds` 的时间增量推进[固定逻辑帧时钟](Foundation/FixedTick.md)。每次唤醒最多消费 4 帧，
扣除回调耗时后将剩余等待向上取整到毫秒。出现积压或下一帧已到期时，用 0 ms 的一次性 `DETimer` 交回事件循环后继续。
调度异常时由房间调用 `EndBattle()`，调度器记录房间 ID、帧号和异常。

## 战斗测试与回放工具

在仓库根目录使用 .NET 10。场景、录像重演和基准均加载随工程复制的正式 JSON 与 `Lane.bytes`，无需启动 Unity 或集群。

双击 [run_battle_tests.bat](../Server/MOBA/Scripts/run_battle_tests.bat) 会构建 Debug 工具，递归执行 [Moba.Battle.Tests](../Server/MOBA/Moba.Battle.Tests) 下 Cases 和 Contracts 的全部 JSON，并打开本次生成的 `Server\.local\MOBA\BattleTests\report.html`。报告按主场景、场景变体和契约参数行分别计数，可搜索和筛选。失败项置顶展开，显示失败的检查条件与错误详情。单个用例失败后继续执行其余用例。

在命令行运行 `Server\MOBA\Scripts\run_battle_tests.bat --no-open` 可只生成报告。退出码 `0` 表示全部通过，`1` 表示有失败用例，`2` 表示构建或报告生成失败。

也可以通过 .NET 命令运行专项测试和回放工具。

```powershell
dotnet test Server/MOBA/Moba.Battle.Tests
dotnet test Server/MOBA/Moba.Battle.Tests --filter "Milestone=M6-04"
dotnet test Server/MOBA/Moba.Battle.Tests --filter "Milestone=M6-05"
dotnet test Server/MOBA/Moba.Battle.Tests --filter "Milestone=M6-06"
dotnet test Server/MOBA/Moba.Battle.Tests --filter "Milestone=M6-08"
dotnet test Server/MOBA/Moba.Battle.Tests --filter "Milestone=GraphContext"
dotnet run --project Server/MOBA/Moba.Battle.Tools -- sample example.json
dotnet run --project Server/MOBA/Moba.Battle.Tools -- verify example.json
dotnet run --project Server/MOBA/Moba.Battle.Tools -- play example.json
dotnet run -c Release --project Server/MOBA/Moba.Battle.Tools -- bench 100 10
```

### JSON 场景和输入录像

[用例目录](../Server/MOBA/Moba.Battle.Tests/Cases/)按功能组织。英雄专属场景放在 [Hero](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/) 下对应英雄 ID 的目录，技能输入用例以技能 ID 命名。每个 JSON 文件对应一个用例。保留 `intent`、`flow` 和 `expected` 说明意图、流程和预期。可参考[摇杆与追击切换](../Server/MOBA/Moba.Battle.Tests/Cases/Chase/TurnReleaseAndTakeOver.json)、[生命修正](../Server/MOBA/Moba.Battle.Tests/Cases/Attributes/AggregatesBaseAndPercentageAndClampsOnRemoval.json)和[蓄力技能](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1007/100703.json)。

| 数据 | 约定 |
| --- | --- |
| `duration` | 持续秒数，末次输入后仍继续模拟至此。所有时刻都从开局起算，向上取到第一个达到该时刻的逻辑步。 |
| `initial` | 指定 `seed` 和 `heroes`。每位英雄包含 `seat`、`heroId`、二维 `position` 和可选的 `direction`。未指定席位按正式规则补齐。可用 `setup` 在开局后、首步前执行资源修改或添加修正。 |
| `inputs` | 每项写 `at`、`actor` 和 `op`。执行者和目标按席位引用。0 秒输入进入第一步。外部属性修改先执行，玩家指令再按席位、时间和声明顺序处理。 |
| `checks` | 仅测试执行。用 `actor` 和 `command` 检查命令回执。未单独声明的指令默认要求 Accepted。状态检查用 `at`，0 秒表示初态，增加 `until` 后要求闭区间内每步满足，增加 `eventually: true` 后改为至少一次同时满足所有字段。 |
| `checks[].events` | 按 `at` 指定当步全部事件，逐项检查顺序、类型 `type`、目标 `target` 和实际量 `amount`。来源 `source` 省略时为 0。空数组断言无事件。0 秒检查初态，0 秒输入产生的反馈在第一个正逻辑步检查。 |
| `variants` | 同一文件的其他参数组，每组各自提供完整的时长、初态、输入和检查。测试依次执行主场景和全部参数组，播放默认选择主场景，路径末尾可追加 `#1`、`#2` 选择其他组。 |

- `Move` 使用 `stick`，回中为 `[0, 0]`。`Cast`、`Begin`、`Release`、`Cancel` 指定 `slot`，普攻为 `BasicAttack`。目标使用 `direction`、`point`、`unit` 或 `unit` 加 `second`。每个执行者的玩家指令从 1 编号，用 `begin` 关联按下序号。
- `Damage`、`Heal`、`SpendMana`、`RestoreMana` 指定 `amount`。`Add`、`Update` 指定 `attribute`、`modifier` 和 `magnitude`。每个英雄的修正从 1 独立编号，`Update` 和 `Remove` 指定 `handle`。
- `ActivateStatus`、`DeactivateStatus` 使用 `actor` 指定受影响英雄，`type` 填写规则中的状态名，如 `Disarm`。在同一步玩家指令前切换状态，直至显式解除或英雄死亡。它们不占用指令序号。示例见[缴械打断](../Server/MOBA/Moba.Battle.Tests/Cases/BasicAttack/DisarmDuringAttack.json)。
- `ApplyDamage`、`ApplyHeal`、`AddShield`、`RemoveShield`、`AddDefense`、`Kill`、`Respawn` 使用 `actor` 作来源，`target.unit` 作目标。它们按声明顺序入队，在移动后结算。初态的 `setup` 单独在零秒结算且不交付事件。录像只保存初态和输入。
- 伤害写 `type`（Physical、Magical、True）、`amount`，可选 `penetration` 和 `tags` 路径数组。治疗写 `amount`。加盾写 `type`（Physical、Magical、Universal）、整数 `amount` 和 `duration`，移除写目标的 `handle`。防御写 `type`（State.DamageImmune、State.Block）、`duration` 和可选过滤数组 `tags`。
- `skill1CooldownEnd` 检查一技能冷却结束的绝对秒数，尚未起算时为 0。`SkillCommitted` 以施法者为目标，`SkillHit` 以命中单位为目标，两者都记录 `source` 和 `action`。
- 普攻检查用 `nextAttackTime`、`attackInterval`、`consumeOnRelease`、`movementBlocked`，主动作检查用 `actionSequence`、`actionSlot`、`phase`、`phaseStart`、`phaseDuration`、`actionCommand` 和 `actionTarget`。空闲时动作序号为 0，阶段、槽位、来源和目标为 null。
- `stick` 检查保留的量化摇杆，`direction` 检查实际朝向。`animationAction` 和 `previousAnimationAction` 是当前与上一段动画关联的普攻或技能动作序号，非攻击动画为零。`events` 中 `BasicAttackReleased` 必须给出 `source`、`target` 和 `action`，与命中事件分开检查。
- `releases` 逐项比较该英雄从开局到检查时刻的全部出手回调。每项记录出手秒数 `at`、动作序号 `action`、请求序号 `command` 和目标 ID `target`。当步取消后摇也能检查出手次数。示例见[同一步重复点按](../Server/MOBA/Moba.Battle.Tests/Cases/BasicAttack/DuplicateAttackAtRelease.json)。
- `projectiles` 按发射顺序检查该英雄的全部在途弹，逐项比较编号 `id`、动作号 `action`、出手秒数 `at` 和当前位置 `position`。追踪弹另查当前目标 `target`、伤害字段 `raw` 和弹速 `speed`。普攻的 `raw` 是出手攻击力的整数部分，技能追踪弹填 0，实际伤害检查 `damageResult.raw`。直线弹另查 `slot` 和下一步位移 `step`。空数组表示没有在途弹。`damageCount` 统计该英雄当步收到的伤害结果，`damageResult` 可检查 `abilityId`、`action`、`commitTime`、`hitTime` 和 `tags`。示例见[远程飞行与命中](../Server/MOBA/Moba.Battle.Tests/Cases/Projectiles/RangedTravelTime.json)。
- 状态检查支持 `tenacity`、`controlImmune`、`taunted`、`knockedBack`、`stunned`、`lifeState`、`respawnTime`、`killer`、`collisionEnabled`、`animation`、`shield` 总量及 `physicalShield`、`magicalShield`、`universalShield`。`colliderPresent` 通过碰撞世界查询英雄所在位置，验证碰撞体实际可命中。`animationSequence`、`animationStartTime` 和 `previousAnimation` 可验证同一动画再次进入的时间与序号。死亡、复活、免疫、格挡的事件量为 0，可省略。
- `damageResult` 和 `healResult` 检查当步该目标的第 `index` 笔同类结果，默认从 0 开始。例如 `{"damageResult":{"effectiveResistance":50,"mitigatedDamage":103,"healthLost":103}}`。逐盾记录用 `absorptions` 数组，每项含 `handle`、`amount`、`broken`。治疗结果可检查 `adjusted`、`applied` 和 `overflow`。
- [BattleCase](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleCase.cs)负责输入编译。[BattleCaseRunner](../Server/MOBA/Moba.Battle.Simulation/BattleCaseRunner.cs)负责检查条件。测试和播放都通过 [BattleReplaySimulation](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Snapshot/BattleReplaySimulation.cs) 运行独立的权威 `BattleInstance`，使用同一套整秒回蓝、指令、选敌和移动系统。检查条件不会影响战斗。失败场景可直接打开查看。

```powershell
$case = 'Server/MOBA/Moba.Battle.Tests/Cases/Chase/TurnReleaseAndTakeOver.json'
dotnet run --project Server/MOBA/Moba.Battle.Tools -- verify $case
dotnet run --project Server/MOBA/Moba.Battle.Tools -- play $case
```

- `sample` 生成 5 秒追击录像，输出路径必须不存在。启动 Game 前设置 `MOBA_REPLAY_DIR` 为可写绝对路径即可开启录制。对局结束后打开以 BattleId 命名的 `.json`。文件含开局席位和角色标识，应按调试数据保管。
- 实战录像的 JSON 只有 `initial` 和 `inputs`。初态包含对局 ID、开局时间、随机种子和十席英雄的身份、位置及朝向。输入序列按服务器实际消费顺序记录，`actor` 为实体 ID，`at` 为相对开局的秒数。玩家指令保留原始序号、建议帧号、类型和载荷，便于重现非法输入和会话切换。末项 `{"op":"End","at":5}` 表示对局在第 5 秒结束，保留末次操作后的空白时间，不产生战斗回执。
- 回放使用当前逻辑、地图和本地配置，在打开时重新计算快照和回执。文件不包含版本或摘要，环境变化可能改变回放结果。含调试探针的录像需要在编辑器或开发构建中播放。
- `verify` 对测试用例执行全部断言，对实战录像比较两次独立模拟的命令结果、可见状态和有序事件。没有录制时的历史结果可供比较。需要排查未同步状态时，可参考[摘要差异定位](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/InterleavedRunsMatchAndUnsyncedModifierCounterIsDiagnosable.json)。
- 打开时一次性计算并缓存第 0 步到结束步。为限制外部文件展开规模，当前仅接受正时长且不超过 1 小时的场景或录像。跳转按步号直接索引，无检查点。命令行 `play` 支持 `step`、`seek 0.5`、`run`、`quit`。
- 游戏登录页点击 **REPLAYS**，无需登录。可粘贴本地路径，Unity 编辑器内可用 **BROWSE**。列表扫描 `MOBA_REPLAY_DIR` 或默认的 `Application.persistentDataPath/Replays` 目录顶层，仅支持 `.json`。点击 **PLAY** 进入战场。
- [ClientBattle.IsReplay](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/ClientBattle.cs) 标识回放。表现阶段复用正式地图、英雄模型、镜头和 HUD，不绑定玩家、不联网发送输入、不运行预测。默认跟随一号位，用 **HERO** 切换，按住头像查看属性。支持暂停、前后单步、0.25～4 倍速、拖动跳转、重播和退出。录像未保存昵称、原始镜头和动画过渡历史。`ReplayOperation` 记录输入，`BattleEvent` 由打开时的模拟按步重新生成。详见[资源反馈与回放](MobaPresentation.md#资源反馈与回放)。
- Unity 菜单 **MOBA → 战斗回放** 保留二维调试视图，可查看同一份 JSON 场景或录像的单位、操作和回执。
- `bench 100 10` 在预热后分别执行两组 100 局、每局 10 秒的固定场景。输出构建模式、运行环境、平均每步耗时、当前线程分配量和每秒完成局数。统计含建局与清理。录制组增加输入录制和编码，写入 Stream.Null，排除磁盘与网络影响。

### M6 英雄战斗回归

用上面的 `Milestone` 参数筛选单个阶段。跨阶段用例可以有多个标签。完整执行时还会运行场景框架、确定性、同步和回放的专项用例。GM 诊断与属性探针只在 Debug 下编译。

[JsonCases](../Server/MOBA/Moba.Battle.Tests/JsonCases.cs) 是统一的 xUnit 发现与执行入口。所有 MOBA 战斗用例均由 JSON 定义，每个文件保留意图、流程和预期结果。按测试对象选择目录。

场景按实例 ID 指定覆盖技能或操作 Buff 时，应显式设置会影响实例编号的补位英雄。例如默认第 10 席的许褚在开局就会创建被动 Buff，占用一个实例 ID。

- [Cases](../Server/MOBA/Moba.Battle.Tests/Cases/) 是可以在游戏中播放的战斗场景。[英雄场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/)按 `HeroId` 筛选。数字文件名同时提供 `AbilityId`，省略 `milestones` 时归入 M6-01、M6-04。其余场景显式声明 `milestones`。
- [Contracts](../Server/MOBA/Moba.Battle.Tests/Contracts/) 用于直接检查接口、事件、时序和异常。文件声明 `"format": "contract"`、`milestones` 和可选的 `debugOnly`。这些操作可能需要同时启动多局、构造错误载荷或修改录像字段，仅用于 `verify` 和自动回归。

专项用例的 `initial` 包含种子、时长（秒）、席位和可选的 `setup`。按顺序执行 `inputs`。用 `schedule.commands` 预排战斗时间轴，`start` 创建一局，`step`、`until` 和 `complete` 推进模拟。网络包帧号和录像索引用 `frame`，场景时间用 `at`。每个需要检查的操作用 `as` 引用 `checks` 中的同名条件。对象只检查列出的字段，数组逐项比较内容和顺序，文本支持 `contains` 和 `excludes`，预期异常用 `throws`。未执行的检查或未声明的异常都会使该用例失败。

可参考[资源通知与重入](../Server/MOBA/Moba.Battle.Tests/Contracts/Resources/ReducedCapIsCommittedBeforeNotificationsAndReentrantWritesFail.json)、[网络抖动与预测校正](../Server/MOBA/Moba.Battle.Tests/Contracts/Sync/JitteredBatchesReconcilePredictionAndRejectBrokenChain.json)和[参数化仲裁](../Server/MOBA/Moba.Battle.Tests/Contracts/Rules/RejectionAtAnyLayerSuppressesBothReplacementAndInterruption.json)。参数表 `rows` 共享初态，每行独立声明输入和检查。默认验证全部行，路径加 `#1` 可单独验证第一行。同步专项通过 [NetworkFrames](../Server/MOBA/Moba.Battle.Simulation/Contracts/NetworkFrames.cs) 采集正式 Full / Delta 载荷。

```powershell
$case = 'Server/MOBA/Moba.Battle.Tests/Contracts/Rules/RejectionAtAnyLayerSuppressesBothReplacementAndInterruption.json'
dotnet run --project Server/MOBA/Moba.Battle.Tools -- verify $case
dotnet run --project Server/MOBA/Moba.Battle.Tools -- verify "$case#1"
```

可按英雄筛选[太史慈全部专属场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/)，也可按技能筛选[霹雳炮输入](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1007/100703.json)。

```powershell
dotnet test Server/MOBA/Moba.Battle.Tests --filter "HeroId=1002"
dotnet test Server/MOBA/Moba.Battle.Tests --filter "AbilityId=100703"
```

| 筛选值 | 用例入口 | 主要验证内容 |
| --- | --- | --- |
| M6-01 | [英雄装配](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/)、[30 个主动技能](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/) | 十席开局、本地定义、普攻与技能槽、配置校验和开局摘要 |
| M6-02 | [属性场景](../Server/MOBA/Moba.Battle.Tests/Cases/Attributes/)、[资源](../Server/MOBA/Moba.Battle.Tests/Contracts/Resources/) | 修正叠加、攻速与射程、最强减速与重伤、资源变化通知、死亡和停步变速 |
| M6-03 | [修正归属](../Server/MOBA/Moba.Battle.Tests/Cases/Modifiers/)、[输入队列](../Server/MOBA/Moba.Battle.Tests/Contracts/Sync/)、[GM](../Server/MOBA/Moba.Battle.Tests/Contracts/Diagnostics/) | 跨英雄和跨局句柄、整组替换、失败原子性、整秒恢复与输入顺序、业务拒绝后的累计确认 |
| M6-04 | [指令与意图](../Server/MOBA/Moba.Battle.Tests/Cases/Commands/)、[冲突规则](../Server/MOBA/Moba.Battle.Tests/Contracts/Rules/)、[选敌](../Server/MOBA/Moba.Battle.Tests/Contracts/Targeting/)、[追击与快照](../Server/MOBA/Moba.Battle.Tests/Contracts/Chase/) | 编解码、按住与蓄力、阶段覆盖、阵营与距离、换路、控制权、双目标锁定和主控预测还原 |
| M6-05 | [资源场景](../Server/MOBA/Moba.Battle.Tests/Cases/Events/)、[事件契约](../Server/MOBA/Moba.Battle.Tests/Contracts/Events/) | 同步主动作、按序交付反馈、仅事件差异、历史复用、非法事件、容量、预测和回放跳转 |
| M6-06 | [伤害](../Server/MOBA/Moba.Battle.Tests/Cases/Damage/)、[防御](../Server/MOBA/Moba.Battle.Tests/Cases/Defense/)、[护盾](../Server/MOBA/Moba.Battle.Tests/Cases/Shields/)、[治疗](../Server/MOBA/Moba.Battle.Tests/Cases/Healing/)、[结算](../Server/MOBA/Moba.Battle.Tests/Cases/Settlement/)、[死亡](../Server/MOBA/Moba.Battle.Tests/Cases/Death/)、[复活](../Server/MOBA/Moba.Battle.Tests/Cases/Respawn/)、[动画](../Server/MOBA/Moba.Battle.Tests/Cases/Animation/)、[事件](../Server/MOBA/Moba.Battle.Tests/Cases/Events/SettlementEvents.json) | 来源标签、局部穿透、逐盾吸收、致死归属、复活与碰撞、快照、GM 和录像重算 |
| M6-07 | [普攻场景](../Server/MOBA/Moba.Battle.Tests/Cases/BasicAttack/)、[配置与摘要](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/)、[打断录像](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/AttackInterruptionRoundTrip.json) | 用 M6-07A、M6-07B、M6-07C 分别筛选计时与配置、主动作、冲突仲裁。覆盖 C01～C08 的指令部分和 F01～F08 |
| M6-Map | [绕墙追击](../Server/MOBA/Moba.Battle.Tests/Cases/Navigation/)、[导航契约](../Server/MOBA/Moba.Battle.Tests/Contracts/Navigation/) | 原始实体、净空与滑动、共点、绕行、延迟校正、地图版本与[跨端重演](MobaNavigation.md#移动追击与回放) |
| M6-07D、M6-07E | [十英雄普攻](../Server/MOBA/Moba.Battle.Tests/Cases/BasicAttack/AllHeroBasicAttackHits.json)、[追踪弹](../Server/MOBA/Moba.Battle.Tests/Cases/Projectiles/)、[主控撤销录像](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/ProjectileAfterControlRemoved.json) | 出手复核、同刻互杀、出手与命中取值、弹道轨迹、死亡清理和 H01～H10 |
| M6-07F～H | [走 A 场景](../Server/MOBA/Moba.Battle.Tests/Cases/AttackMovement/)、[全量与差异恢复](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/AttackFrameRestore.json)、[回放跳转](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/AttackPlaybackSeek.json) | M01～M12、P01～P02、P05～P06。用 REPLAYS 打开 `Cases/AttackMovement/TurnAndRelease.json` 查看转向和移动单发，打开 `ConsecutiveAttackAnimation.json` 查看连续起手 |
| M6-07I | [本人普攻预演](../Server/MOBA/Moba.Battle.Tests/Contracts/Prediction/) | P03、P04、P07。覆盖近远程起手、移动打断、重放、批量确认、拒绝、追击、超时与主控清理 |
| M6-08 | [技能图配置](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/AbilityGraph.json)、[施法阶段](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/SkillCastLifecycle.json)、[重复施法](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/SkillRecast.json)、[穿透与衰减](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/PiercingArrow.json)、[同步与回放](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/LinearSkillRestore.json) | 检查扣费、冷却、打断、扫掠、护盾和死亡归属。代理模拟覆盖批量确认和跳帧恢复，Unity 编辑器交互和双客户端画面需另行核对。 |
| M6-09 | [箭雨边界](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/ArrowRain.json)、[多来源减速](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/SlowLifecycle.json)、[GM 查询](../Server/MOBA/Moba.Battle.Tests/Contracts/Diagnostics/BuffQuery.json) | 检查移动后命中、同源合并、异源交接、死亡清理和到期。GM 用例只在 Debug 执行 |
| M6-10 | [地形与中断](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/DashTerrain.json)、[普攻重置](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/DashAttack.json)、[预测与录像](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/RainDashRestore.json) | 检查滑步裁剪、落地奖励、取消、消费、快照恢复和未确认输入重放 |
| M6-11 | [张飞护盾场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1001/) | 近远程正面判定、分盾吸收、破盾反伤、松手和五秒到期 |
| M6-12 | [张飞控制场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1001/) | 嘲讽范围和交接、韧性、单人推行、撞墙和冲锋免控 |
| M6-12、M6-13 | [张角技能场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1003/)、[三技能连招](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1003/ZhangJiaoCombo.json) | 弹射顺序和衰减、沉默（`silenced`）与减抗分别到期、逐跳选敌和中断 |
| M6-14、M6-15 | [徐晃技能场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1005/)、[双目标连招](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1005/XuHuangCombo.json) | 横斩分区、流血叠层与刷新、开关续费、普攻吸血、追击、直接击杀归属和 10 秒刷新间隔 |
| M6-15、M6-19 | [许褚技能场景](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1010/)、[三技能连招](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1010/XuChuCombo.json)、[连招快照和录像](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/XuChuRestore.json) | 检查充能、同源拳印、正面格挡、独立击退与撞墙。普攻结算另有[变量清理](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/AttackResultVariables.json)和[多 Buff 写回顺序](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/AttackResultOrder.json)。被动覆盖[死亡与复活](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/PassiveBuffLifetime.json)、[快照还原](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/PassiveBuffRestore.json)和[召唤物离场](../Server/MOBA/Moba.Battle.Tests/Contracts/Definitions/PassiveBuffSummon.json) |

从 REPLAYS 打开 [DeathAndRespawnAnimation.json](../Server/MOBA/Moba.Battle.Tests/Cases/Animation/DeathAndRespawnAnimation.json) 可观察跑步、倒地与复活。路径追加 `#1` 可观察复活当步再次致死。用 [SettlementRoundTrip.json](../Server/MOBA/Moba.Battle.Tests/Contracts/Replay/SettlementRoundTrip.json) 检查录制后重算的状态与事件是否逐步匹配实际编码的快照。该文件属于契约测试，由测试驱动执行。

30 个技能逐个核对输入方式、指示器、目标与槽位，再把对应指令送入正式战斗逻辑，检查解析结果和意图。手势采集、头像与血条、指示器绘制及双端弱网体验仍需 Unity 联机验收。太史慈的三个技能另有完整施法、效果结算、快照与录像重算用例。

## 本地配置

- 服务端构建 [moba-server.sln](../Server/MOBA/moba-server.sln)。[本地配置](../Server/MOBA/Config/local-dev.json) 加载 `Moba.Server.dll`，登录端口为 14100，GM HTTP 端口为 15101。
- 服务端部署时保留 `Moba.Shared.Battle.dll` 和配置中预加载的 `Moba.Share.Data.dll`。Unity 直接编译共享源码，无需同步插件，详见[构建说明](Infrastructure.md#moba-战斗逻辑库)。
- [Data/MOBA/Excel](../Data/MOBA/Excel) 保留 `NpcData.xlsx`。部署时将 [Json/Hero](../Data/MOBA/Json/Hero)、[Json/Ability](../Data/MOBA/Json/Ability)、[Json/Buff](../Data/MOBA/Json/Buff)、[Json/BattleRules.json](../Data/MOBA/Json/BattleRules.json) 与 Excel 按仓库目录结构一同发布。MOBA 启动、登录、建房和入房均不读取 `SpaceData.xlsx`。
- 从仓库根目录运行 `python Server/MOBA/Scripts/start_server_cluster.py` 可启动本地集群。构建、停止和监控入口见[项目首页](../README.md)。
