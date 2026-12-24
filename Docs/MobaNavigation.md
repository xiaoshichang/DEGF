# MOBA 单路地图与导航

从 [Runtime 场景](../Client/MOBA/Assets/Scenes/Runtime.unity)登录并开局。首图采用单路对称布局，蓝红出生点分居东西两端，中路石桥跨过浅水河道，岩壁两侧留出绕行和折返的通道。地面花草、林带、喷泉和阵营灯塔只提供视觉提示，阻挡以地形盒为准。
[地图资源](../Client/MOBA/Assets/Moba/Asb/Map)中的岩石、两种树和喷泉复用 MMO 资源的独立副本，运行时不读取 MMO 工程。

## 编辑与烘焙

1. 在 MOBA Unity 工程选择 `MOBA/Lane/Open Authoring Scene`，打开 [Lane.unity](../Client/MOBA/Assets/Moba/Lane.unity)。该场景用于编辑地形，游戏运行时加载烘焙出的预制体。
2. 调整 `Regions` 下的 `BoxCollider`。保持物体与组件启用、世界旋转为零，X、Z 边缘对齐 0.25 米。世界中心为 (0, 0)，边界为 ±100 米。保留中心格与两侧出生点之间的连通性。
3. 执行 `MOBA/Lane/Bake Active Scene`。[LaneBaker](../Client/MOBA/Assets/Moba/Editor/LaneBaker.cs) 检查边界，生成 `Lane.bytes` 和 `Lane.prefab`，替换场景中的 `Lane` 预览并保存场景。不要直接修改生成的预览。
4. 使用 `MOBA/Lane/Show Navigation` 查看烘焙结果。深色是原始墙体，橙色是净空不足或不可达的格子，金色是主路，蓝色是基地，绿色是普通地面。再次烘焙后点击 `Reload baked map` 刷新。
5. 同步场景、预制体、地图数据及其依赖。重新编译 [moba-server.sln](../Server/MOBA/moba-server.sln)，使 `Moba.Server.dll` 嵌入最新的 `Moba.Lane.bytes`。双方使用同一份地图，开局包不传地图。

| 盒子名称 | 用途 |
| --- | --- |
| `Lane`、`Base` | 标记主路和基地，可重叠。调整道路、河道或出生区布局时同步更新 [Lane.png](../Client/MOBA/Assets/Moba/Asb/Map/Lane.png) 和对应的出生点 |
| `Wall Rock` | 生成障碍岩石和少量灌木 |
| `Wall Rim` | 封闭场地外围，生成岩石和林带 |
| `Wall Beacon`、`Wall Fountain` | 标记灯塔和喷泉的占地区域 |

[LaneScenery](../Client/MOBA/Assets/Moba/Editor/LaneScenery.cs) 在编辑期按固定种子布景，不消耗对局随机流。Unity 场景物件不参加局内碰撞或寻路。

地面使用 [Riverstone.mat](../Client/MOBA/Assets/Moba/Asb/Map/Riverstone.mat) 和静态贴图。8192 × 2048 的贴图覆盖 X 为 ±100 米、Z 为 ±25 米的区域，外围使用 Clamp 延伸边缘颜色。中路石桥的铺装宽约 16 米，导航区域仍由场景中的地形盒定义。Unity 内置 Plane 的 U、V 分别沿负 X、负 Z 增长，因此源图右侧对应蓝方基地。地图烘焙会复用该材质，不会重绘贴图。

地图烘焙时关闭所有静态布景的投影。Windows 上只有战斗实体模型投射实时阴影，[地面着色器](../Client/MOBA/Assets/Moba/Asb/Map/Lane.shader) 将主光阴影叠加到贴图上。Android 关闭实时阴影，地面直接显示贴图，英雄脚下使用模拟阴影。

## 双端地图格式

[BattleNavigationMap](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Navigation/BattleNavigationMap.cs) 负责读写。
Unity XZ 对应逻辑 XY，单位为米。每轴格号为 `floor((坐标 + 100) / 0.25)`，范围 0～799。格心坐标为 `(格号 + 0.5) × 0.25 − 100`。

`MNAV` v1 使用小端定宽整数，与网络载荷分开。文件头共 24 字节，随后是矩形和网格，无填充或尾部数据。

| 偏移 | 字段 | 编码 |
| ---: | --- | --- |
| 0 | 文件标记 | ASCII `MNAV` |
| 4 | 版本 | Int32，当前为 1 |
| 8 | 每边格数 | Int32，800 |
| 12 | 格宽 | Int32，2500，每米 10,000 刻度 |
| 16 | 烘焙半径 | Int32，5000 对应 0.5 米 |
| 20 | 矩形数 N | Int32，1～512 |
| 24 | N 个原始矩形 | 每条 9 字节，类型 Byte，随后左、下、右、上各 UInt16。左下含，右上不含 |
| 24 + 9N | 网格 | 每格 1 字节，索引 `y × 800 + x`，共 640,000 字节 |

矩形类型为主路 1、基地 2 或墙体 4。网格按位合并标记，普通地面初值为 0，禁止通行位为 8。当前 47 条矩形，文件共 640,447 字节。

## 导航与移动

[BattleNavigationSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Navigation/BattleNavigationSystem.cs) 是每局独立的 `BattleSystem`。
服务端跨局共享只读地图，搜索队列、代价和父节点均归本局。所有系统初始化完成后，`BattleEntitySystem` 才创建英雄。

- **净空**　按整个格子到原始墙体的最近距离判断，相切也标为阻挡。仅保留与地图中心相连的区域。默认半径直接用文件中的网格，其他半径按原始矩形每局各烘焙一次。开局校验十个出生点。碰撞世界注册[原始墙体](Foundation/CollisionWorld.md#单位与地形)，不重复扩张。
- **路径目标**　寻路时保留可通行目标的精确坐标。目标不可达时向外逐圈找最近的可达格心，距离相同取行优先索引较小者。
- **直达与绕行**　逐格检查线段，经过角点时两个侧格必须都可通行。直达跳过 A*，否则按直走 10、斜走 14 搜索八邻域，同样禁止切角。依次按预计总成本、剩余估价、格号决定出队顺序。回溯后合并共线段，再用相同的直线判定跳过可省略的拐点。
- **移动**　[BattleMovementSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Movement/BattleMovementSystem.cs) 只为参与模拟的实体处理[移动与停止](Protocol/MobaBattleInput.md#移动与停止)。按英雄有效移速（米/秒）以 30 Hz 积分，变速保留除法余数和路径进度。单位之间允许穿过。
- **方向移动**　摇杆回中立即结束方向移动并保留朝向，不中断路径移动。非零方向用定点数归一化，逻辑朝向跟随摇杆方向，模型按转速上限转身，正面顶墙时也能转向。
- **贴墙滑动**　`MoveAndSlide` 与 `CanMove` 共用按英雄半径烘焙的网格和线段检查。以最先碰到的格边确定墙面法线，将法向位移限制到墙边，保留原切向位移。滑动遇到第二面墙时限制另一轴，禁止穿过墙角。
- **路径移动**　[自动追击](MobaDemo.md#追击与移动控制)在服务端逐段求射程圆的首个交点，导航投影点不能替代目标位置。从段起点计算累计距离，跨段时继续消耗剩余距离。目标移动后按本步开始时的位置逐段截停，旧路耗尽仍超距时下一步立即重规划。路径及其推进进度不进入快照。
- **重放**　从[权威移动状态](Protocol/MobaBattleFrameSnapshot.md#移动状态)恢复方向和积分余数。未确认的转向和停止按序应用。摇杆移动不寻路。
- **表现**　本人手动移动使用相邻预测状态，追击与代理使用相邻权威状态。位置沿可通行的直线插值，动画组件决定待机或跑步。持续推摇杆顶墙时位置不变，仍播放跑步动画。
- **校正安全检查**　[本人位置平滑](MobaNetworkTiming.md#本人表现平滑修正)复用 `MoveAndSlide`，从基础位置裁剪穿墙的显示偏移，保留沿墙的平滑速度。从上一显示位置到候选点仍被阻挡时，清除偏移并直接显示基础姿态。

[本人预测](MobaNetworkTiming.md#本人寻路与移动预测)与服务器使用相同的量化方向和固定步长积分规则。模型插值和镜头偏移不参与模拟。
