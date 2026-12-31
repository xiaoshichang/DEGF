# MOBA 单路地图与导航

[Lane.unity](../Client/MOBA/Assets/Moba/Lane.unity) 是地图编辑场景。游戏从 [Runtime](../Client/MOBA/Assets/Scenes/Runtime.unity) 启动，加载 [Lane.prefab](../Client/MOBA/Assets/Moba/Asb/Map/Lane.prefab) 和 [Lane.bytes](../Client/MOBA/Assets/Moba/Asb/Map/Lane.bytes)。世界 XZ 对应逻辑 XY，范围为 ±100 米。蓝红阵地分居东西两端，中路跨过浅水河，桥头和侧翼设有低矮工事。英雄之间允许穿过。

## 编辑与烘焙

在 Unity 选择 `MOBA/场景编辑器`，自动打开 Lane。左侧列出地形的 Unity 实例 ID 和名称，中间切换场景工具、导航图和烘焙报告，右侧 Inspector 编辑当前地形。实例 ID 仅用于当前编辑会话。点击 `退出编辑` 或关闭窗口回到 Runtime。切换场景前，Unity 会提示处理未保存的修改。取消退出会继续编辑。

1. 在 `场景` 页编辑 `/Regions` 下启用的 [LaneShape](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/LaneShape.cs)，用 `添加地形` 新增。保留一个 Boundary 外环。Wall 代表实体，Lane、Base 是可叠加的主路和基地标记。不要直接编辑生成的 `/Lane`。
2. Rectangle 填大小，Circle 填半径，Polygon 按顺序放顶点，允许凹角。Polyline 只用于墙体，填宽度并画中心线。Scene 里拖动顶点，点边中点插入，Shift 点击顶点删除。可平移、旋转、非均匀缩放及倾斜。烘焙时应用完整世界变换再投影到 XZ，不要求对齐格线。自交、重复环、折返和量化后塌边均报错。
3. 选 Wall 的 Style。Rubble 沿边摆碎石残墙，Fortification 摆拒马，Signal 放灯火，Camp 放军旗和营地，Rim 沿外围铺设低矮岩石。普通装饰不增加阻挡。布景使用独立固定种子。
4. 在 `场景高亮` 勾选墙体（橙红）、可通行边界（黄绿）或导航网格（青），可叠加或一键 `清除高亮`。可通行边界表示英雄中心能到达的极限位置。烘焙时按寻路半径和精度补偿向外扩张墙体、向内收缩地图外沿。默认显示已发布数据。修改地形后点 `预览导航` 或 `刷新预览` 查看当前几何，`关闭预览` 返回已发布数据。高亮只在 Scene 视图绘制。可按寻路半径切换导航面，显示三角形编号。开启 `路径与公共边` 后拖动 S、E，红线标出首次阻挡，黄线为搜索经过的公共边，白线为路径。
5. 点 `烘焙发布`。先核对十席出生点、中心和两侧验证路线，全部通过后才保存场景、预制体、地面网格和地图字节。在 `导航图` 页查看已发布文件，深色为实体，橙色为英雄中心无法到达的区域，金色为主路，蓝色为基地，绿色为普通地面。重新发布后导航图自动刷新。
6. 在 `烘焙报告` 页展开最近一次预览或发布的分步输入和产物，失败时先查首个失败步骤。在 `场景` 页点 `导出截图`，保存五个默认战斗机位和俯视图到 `Library/Moba/LaneViews`。该功能需要图形设备。
7. 一起提交场景、地图、预制体、[LaneCover.asset](../Client/MOBA/Assets/Moba/Asb/Map/LaneCover.asset)、资源依赖和对应元数据。重编 [moba-server.sln](../Server/MOBA/moba-server.sln)，让服务端嵌入最新的 `Moba.Lane.bytes`。联机开局只校验静态配置摘要。

烘焙按英雄配置中的 `attributes.pathingRadius` 去重，每种寻路半径生成一个导航面。新增寻路半径需要重新烘焙，修改战斗碰撞半径 `attributes.collisionRadius` 无需重烘焙。

批处理指定 Unity 工程 `Client/MOBA`，加 `-batchmode -quit -executeMethod Moba.Editor.LaneBaker.BakeFromDisk`。只计算与回读时改为 `Moba.Editor.LaneBaker.CheckGeometryFromDisk`。两者从磁盘打开场景。

## 烘焙报告

每次输出到 `Client/MOBA/Library/Moba/LaneBake/<运行编号>/`。入口为 `report.json`，记录输入摘要、时间、工具参数、各步骤状态与耗时（秒）、文件、数量、字节数、SHA-256、警告和错误。输入名对应上游同名产物。原始 Unity 资源通过路径定位。不同半径的中间文件分别放入 `r<半径刻度>`。

| 步骤 | 复查内容 |
| --- | --- |
| B01～B03 | `scene.jsonl` 中的对象来源、变换与投影，`heroes.txt`、`seats.txt`、定点轮廓、地图外环和合并墙体 |
| B04～B06 | 每个英雄寻路半径的内缩边界、外扩墙体和求差后保留的可行走环 |
| B07～B08 | 顶点、约束边、三角形、邻接、连通区和查询索引 |
| B09 | `clearance.txt` 逐边最小距离，`spawn.txt` 记录十个出生位到中心、从 (−10, ±10) 到 (10, ±10) 的路线和门户数 |
| B10 | `scenery.txt`、`heights.txt`、`navigation.png`。箭矢高度以实际模型包络和 0.04 米余量估算，超高仅告警 |
| B11～B12 | 从候选 `Lane.bytes` 回读各半径并比较通行结果，再发布四个正式文件。失败时检查 Unchanged、Restored 或 RestoreFailed |

[Clipper2](../Client/MOBA/Assets/Moba/Editor/Clipper2/LICENSE.txt) 与 [Klotho 静态约束剖分](../Client/MOBA/Assets/Moba/Editor/Klotho/LICENSE.txt) 只参与编辑器烘焙。形状投影精度为每米 10,000 刻度，半刻度向远离零的方向取整。墙体圆角额外补偿弦高与取整，当前 0.5 米半径对应偏移 5,022 刻度。通道必须在求差后仍有正宽度。

## 战场资源

来源为 `D:\UnityProjects\ArtTest\Assets\PolygonFantasyKingdom`。以下 FBX 及砖墙贴图已复制到 [Battlefield](../Client/MOBA/Assets/Moba/Asb/Map/Battlefield/)，运行时无外部工程依赖。

| 用途 | 模型文件名（省略 .fbx） |
| --- | --- |
| 残墙及碎石 | `SM_Bld_Castle_DestroyedWall_RubbleBlock_01`、`SM_Bld_Castle_DestroyedWall_RubblePile_01`、`SM_Env_Rock_03` |
| 拒马和交战痕迹 | `SM_Prop_Spike_Fortification_01`、`SM_Env_Ground_Crater_01`、`SM_Prop_Arrow_Group_01` |
| 营地和阵营标志 | `SM_Prop_Battle_Banner_01`、`SM_Prop_Camp_Brazier_01`、`SM_Prop_Camp_Weapon_Rack_01` |
| 后方攻城器械 | `SM_Wep_Catapult_01` |

[LaneScenery](../Client/MOBA/Assets/Moba/Editor/LaneScenery.cs) 复用角色图集材质 `Kingdom_01_A`、阵营材质 Dawn 和 Dusk。Masonry 引用 `PolygonFantasyKingdon_Texture_Wall_Brick_01.png`，搭配 Ash、Dust 和 LaneDust 着色器表现石块明暗、焦痕和墙脚阴影。按实体轮廓生成地表阴影，保留原有石板和草地纹理。

地面使用 [Riverstone.mat](../Client/MOBA/Assets/Moba/Asb/Map/Riverstone.mat) 和静态贴图。8192 × 2048 的贴图覆盖 X 为 ±100 米、Z 为 ±25 米的区域，外围使用 Clamp 延伸边缘颜色。中路石桥的铺装宽约 16 米，导航区域仍由场景中的轮廓定义。Unity 内置 Plane 的 U、V 分别沿负 X、负 Z 增长，因此源图右侧对应蓝方基地。地图烘焙会复用该材质，不会重绘贴图。

[小地图](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleMinimap.cs) 按局采样原始区域和最小半径导航面。调整道路或河道布局时，单独更新地面贴图 [Lane.png](../Client/MOBA/Assets/Moba/Asb/Map/Lane.png)。

## 双端地图格式

[MNAV v2 读写](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Navigation/BattleNavigationMap.Surface.cs) 使用小端序。除特别标注外为 Int32。数组前写长度，点为 X、Y 两个定点刻度。

| 顺序 | 内容 |
| --- | --- |
| 文件头 | ASCII `MNAV`、格式版本 2、算法版本、每米刻度、地图半边长 |
| 原始轮廓 | 环数，每环一个 Byte 地形类型和点数组。首环为地图边界，其余含合并实体、孔洞、主路和基地 |
| 导航面 | 面数，按半径升序。每面写半径刻度、点数组，再依次写三角形顶点下标、对边号、连通区、边界边号、空间索引偏移、候选三角形六组数组 |
| 内容摘要 | UInt64 FNV-1a，覆盖此前全部字节。开局配置摘要与 JSON 录像初态同时绑定地图及导航算法 |

三角形逆时针。边号为三角形编号乘 3 加边序号，对边号 −1 代表边界。4 米分桶只缩小候选范围。站立用三条边的精确朝向判定，共点无共边的接缝不可作落脚点。缺少匹配半径时拒绝开局。修改寻路规则时同步更新算法版本，旧地图与不匹配的录像直接拒载。

## 移动、追击与回放

[BattleNavigationSystem](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Navigation/BattleNavigationSystem.cs) 为每局复用按半径区分的搜索工作区。[碰撞世界](Foundation/CollisionWorld.md#单位与地形) 保存实体原始边。角色中心在已扣除半径的导航面内行走。摇杆、预演和位置校正共用逐面通行与滑动判定。寻路先在起点连通区投影目标，直达时跳过搜索，绕行时按公共边运行 A*，再由 Funnel 生成可执行拐点。追击按真实目标和当前射程截停。完整路径仅由权威模拟维护，联机不传路径。详见 [M6-Map 设计与验收矩阵](MobaNavMesh.md)。

在仓库根目录运行 `Server\MOBA\Scripts\run_battle_tests.bat --no-open`，报告为 `Server/.local/MOBA/BattleTests/report.html`。[导航契约](../Server/MOBA/Moba.Battle.Tests/Contracts/Navigation/) 用于几何、快照和版本检查。[绕墙追击](../Server/MOBA/Moba.Battle.Tests/Cases/Navigation/ChaseAcrossBrokenWall.json) 可以直接在游戏中播放。

跨端核对使用同一份场景或服务器录像。导航追踪仅在定义了 `DE_DEBUG` 时可用。下列 PowerShell 命令要求 Unity 工程已关闭，输出文件使用新路径。记录中的 step 表示逻辑步序号，位置和移动进度使用原始刻度。Unity 首次不一致时报告行号、双方值及对应字段。

```powershell
$case = (Resolve-Path Server/MOBA/Moba.Battle.Tests/Cases/Navigation/ChaseAcrossBrokenWall.json).Path
$trace = Join-Path $env:TEMP ("lane-" + [guid]::NewGuid() + ".trace")
dotnet run --project Server/MOBA/Moba.Battle.Tools -c Debug -- trace $case $trace
$unity = "C:/Program Files/Unity/Hub/Editor/2022.3.62f3c1/Editor/Unity.exe"
& $unity -batchmode -nographics -quit -projectPath "$PWD/Client/MOBA" -executeMethod Moba.Editor.LaneReplayCheck.Verify -laneReplay $case $trace -logFile "$trace.log"
```
