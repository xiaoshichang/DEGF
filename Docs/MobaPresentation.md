# MOBA 战斗表现层

[客户端战斗流程](MobaDemo.md#客户端逻辑帧与表现插值) · [预测和远端播放](MobaNetworkTiming.md) · [M6 英雄战斗框架与技能](MobaDevelopmentPlan.md#m6-英雄战斗框架与技能) · [M7 单路战场与对局闭环](MobaDevelopmentPlan.md#m7-单路战场与对局闭环)

## 职责与粒度

**逻辑决定发生了什么，表现决定在当前播放时刻如何呈现。** 位置、碰撞、命中和存活等玩法状态归战斗逻辑。转向限速、校正偏移、动画过渡和镜头焦点只影响画面。逻辑 XY 对应 Unity XZ，禁止从模型位置、动画回调或特效结束时间推导玩法结果。

一局一个 [ClientBattle](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/ClientBattle.cs)，由它协调逻辑、同步和表现。[BattlePresentation](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/BattlePresentation.cs) 管理场景模块的生命周期和每帧调用顺序。模块按共同的输入、更新时机和资源生命周期划分。一个逻辑系统可以影响多种表现，一个视图也可以组合多个逻辑组件的数据。

| 模块 | 数据来源与对应粒度 | 负责写入 |
| --- | --- | --- |
| [BattlePresentationSceneView](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Scene/BattlePresentationSceneView.cs) | 每局一个场景，加载地图预制体，持有本局资源句柄 | 地图根节点及其销毁 |
| [BattlePresentationEntityViews](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/BattlePresentationEntityViews.cs) | 每局一份，按实体 ID 查找表现，按席位批量更新英雄 | 实体索引、席位数组、当前观察的英雄 |
| [BattlePresentationEntityView](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/BattlePresentationEntityView.cs) | 每个实体一个，持有独立的 `Pose` 组件 | 模型根节点和挂点缓存 |
| [BattlePresentationUnitView](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/BattlePresentationUnitView.cs) | 单位的阵营和权威属性 | 碰撞半径缩放、生命与护盾分段 |
| [BattlePresentationHeroView](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/Heroes/BattlePresentationHeroView.cs) | 每名英雄一份，引用英雄定义和动画组件 | 头像、模拟阴影、蓝量和复活倒计时 |
| [BattlePresentationPose](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/BattlePresentationPose.cs) | 每个实体视图一份 | 位置插值、方向采样、模型转速限制、缩放和锚点 |
| [BattlePresentationHeroPrediction](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/Heroes/BattlePresentationHeroPrediction.cs) | 仅本机正在预测的英雄持有 | 预测姿态、追击时的时间轴切换和本人显示校正 |
| [BattleAnimationSampler](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Entities/Heroes/BattleAnimationSampler.cs) | 每局共用一个手动更新的 PlayableGraph，每个英雄独立采样 | Idle、Run、Attack 和 Death 片段的播放位置、混合权重与骨骼姿势 |
| [BattlePresentationCues](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/BattlePresentationCues.cs) | 按施法阶段、弹道和 Buff 状态识别持续实例，按权威事件和相邻帧变化派发瞬时回调 | 管理实例的创建、共享和结束，按 Prefab 复用特效 |
| [GameplayCueInstance](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/BattlePresentationCues.Instance.cs) | 每次回调创建一份，持有各动作的播放资源 | 按绝对时间采样动作，动作到期或实例结束时释放资源 |
| [BattlePresentationIndicators](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Indicators/BattlePresentationIndicators.cs) | 本机瞄准预览、待确认目标和权威锁定状态 | 共用一张动态网格绘制阵营圈、观察高亮、范围和脚底标记，向 HUD 提供目标、提示文字和剩余距离 |
| [BattlePresentationEvents](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/BattlePresentationEvents.cs) | 按帧号和帧内顺序交付的权威资源变化 | 按席位保留可见反馈，由 [BattleFloatingText](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleFloatingText.cs) 按英雄胸口投影定位并复用文字对象 |
| [BattlePresentationCamera](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Camera/BattlePresentationCamera.cs) | 每局一个镜头，接收本人最终显示位置和本地观察操作 | 焦点、拖动、回跟与缩放 |
| [战斗 UI](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattlePanel.cs) | 由 UI 系统管理面板，读取名单、图标、显示位置、镜头和对局读数 | 名牌、血条、头像按住预览、小地图、计时和本地控件 |

英雄与召唤物的 `BattlePresentationHeroView` 和 `BattlePresentationSummonView` 都继承 `BattlePresentationUnitView`，后者继承 `BattlePresentationEntityView`。每个实体在本局只有一个表现对象。指示器按 `BattleEntityId` 从 `Entities.Get(id).Pose.Position` 读取最终显示位置。Cue 和飘字通过 `GetHero(id)` 取得英雄席位。快照、动画和 HUD 通过 `HeroAt(slot)` 或席位数组访问同一对象。回放切换观察对象时，`LocalHero` 和高亮一起切换，所有英雄仍然只采样权威帧。相同 `HeroId` 的英雄共享预制体和图标，各自持有模型、挂点和显示状态。

## 通信与时序

```mermaid
flowchart TD
    Input[本地手势] -->|移动意图| ClientBattleInput --> Prediction[本人预测和共享模拟]
    Prediction -->|预测状态和校正通知| ClientBattle
    Sync[权威帧历史和时间轴] -->|相邻状态和播放进度| ClientBattle
    ClientBattle -->|BattlePresentationRenderParams| BattlePresentation
    BattlePresentation -->|BattlePresentationFrame| Entities[BattlePresentationEntityViews]
    Entities -->|按席位读取权威状态| Hero[BattlePresentationHeroView]
    BattlePresentationHeroPrediction -->|仅本机预测英雄| Hero
    Hero -->|采样姿态和缩放| BattlePresentationPose
    BattlePresentationPose -->|本人最终显示位置| BattlePresentationCamera
    Input -->|观察和回跟| BattlePresentationCamera
    Hero -->|显示位置和图标| HUD[名牌与小地图]
    BattlePresentationCamera -->|镜头投影| HUD
```

1. **开局**　`ClientBattle` 读取导航数据并释放字节资源，完成共享模拟和玩家绑定。表现层接收英雄名单、主控 ID 和导航查询依赖。先建场景，再建英雄，最后让镜头对准本人。无主控的本地空局只推进逻辑，不创建场景和实体表现。
2. **同步和校正**　每轮先应用快照、推进时间轴并采集输入，旧显示偏移衰减一次。预测接管时，`ClientBattle.OnPredictionChanged` 按实体 ID 给对应英雄视图创建预测组件，停止预测或失去控制时移除。重建基准时，`OnPredictionReset` 清除旧偏移。可对齐的重放结束后，`OnPredictionCorrected` 在正向补帧前用相同插值进度比较新旧路径。校正只改变显示偏移，重放期间不写视图、不触发外部表现。
3. **正向推进**　每个首次向前经过的逻辑步结束后通知外部回调。若回调已经结束对局，停止本轮更新。
4. **显示**　每轮只调用一次 `Render`，即使没有推进逻辑步。联机和回放都通过 `BattlePresentationRenderParams` 提交帧数据和播放参数。`Render` 在内部构造一次只读的 [BattlePresentationFrame](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/BattlePresentationFrame.cs)，供姿态、动画和 Cue 模块共享。权威帧切片仅供本次同步调用使用。本人手动移动取相邻预测状态和本地进度，追击期间的姿态与跑步状态和其他英雄一起按权威时间轴采样。摇杆接管立即切回预测，切换时沿用位置校正。缺少下一帧时保持端点。镜头读取校正后的本人位置，面板在 `LateUpdate` 用同一画面的镜头和位置投影名牌、血条与小地图。血条与本人属性预览读取同一显示样本。预测推进手动移动和对应动画，生命和法力沿用权威值。代理的生命按播放时间离散切换，不提前取下一端点或插值计算。
5. **结束或加载中断**　先释放镜头、指示器和 Cue，再销毁动画图、清空实体索引和导航引用，最后销毁场景根节点并归还资源句柄。下局重新创建表现状态。

跨模块优先使用有明确调用方的同步方法。逻辑和同步模块不访问 Unity 视图，表现模块不持有预测器、可写实体或历史窗口。导航只用于查询可行路径和裁剪显示偏移。[手势](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleGestures.cs) 将移动意图交给 `ClientBattleInput`，观察、回跟和缩放只交给镜头。UI 和诊断读取最终显示值，不另算插值或改写模型。

## 资源反馈与回放

资源修改由业务入口指定反馈类型。权威模拟在每步末尾冻结结果，步间 GM 修改进入下一步，场景初始设置不产生反馈。自然回蓝、生命上限收缩和实际增减为零的操作不会飘字。血条、蓝条和本人属性按显示时刻的权威状态读取，移动预测只改变姿态。

客户端使用[事件游标](Protocol/MobaBattleHistory.md#事件交付)，一次更新跨过多步时按顺序处理。扣血显示红色负数，护盾吸收显示灰白色负数，治疗显示绿色正数，主动回蓝显示蓝色正数。扣蓝只更新蓝条和法力值，技能命中不额外显示 HIT。每个英雄的飘字以胸口投影为局部原点，随角色最终显示位置和镜头逐帧更新。所有飘字从角色右侧弹出，扣血和护盾吸收向右下方移动，治疗和回蓝向右上方移动。飘字从胸口右侧近处起跳，横向只移动一小段。连续命中时沿纵轴从近到远分段随机选择起点，优先与同一英雄已有飘字相隔一个数字的高度。已有飘字保持原轨迹，密集命中时允许部分重叠。文字按播放时钟缩放、移动并在 0.85 秒内淡出。暂停时保留当前画面，继续播放或向前单步时消费经过的事件。拖动、后退和重播清理旧反馈，并将游标对齐目标时刻，后续经过同一事件可以再次显示。

贾诩的毒瓶在前摇期间飞向落点。技能提交或范围命中事件触发落地碎光、引爆和传播，毒泡使用 Buff 的持续 Cue。血条上方的绿色药瓶显示毒层，贾诩视角只显示自己施加的层数，其他英雄视角显示单一来源的最高层数。烟幕边界与雾团按世界快照中对应区域的中心、技能半径和经过时间采样，录像跳转后可以直接恢复。烟幕不影响视野。

徐晃的开山横斩在前摇显示扇形和外刃边界，提交时扫过斧光。流血在目标身上显示血滴，血条上方的红色血滴图标显示流血层数。徐晃只看本人施加的层数，其他英雄看单一来源的最高层数。浴血长驱开启时技能键高亮，武器附带红光，实际吸血成功时血滴从命中位置飞回本人。斧下授首在目标处显示下劈和地面裂纹，重置冷却时技能键在后摇阶段高亮。

左慈的回风仙刃沿权威弹道旋转，刃印在目标血条上方显示，移除时在目标身上散出青玉和金色碎片。幻身遁影的替身停在施法位置并保持创建时的朝向。联机中途接入和回放跳转都直接使用目标帧的区域位置和朝向。区域出现和消失按相邻两帧的区域 ID 判定，移除时从前一帧解析来源。隐身期间本人和队友看到半透明真身，敌方隐藏真身、血条、小地图标记、附着表现和飘字。客户端仍收到完整快照。缩地成寸的闪现位置直接切换，技能键在二段窗口显示返回倒计时。

北海箭雨在前摇期间按权威 `Action.Point` 和技能半径显示预警，友方为蓝色，敌方为红色。血条上方的状态栏显示减速图标，英雄脚边的金色碎片表示下一击强化。两类标记直接读取播放端点的 `Buffs`，录像跳转后也能恢复。本人滑步从已确认的位置、落点和剩余时间继续预测，滑步与后摇沿用 Attack 动画。伤害与强化仍按权威帧显示。

### 联机与回放动画

[动画系统](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/BattleAnimationSystem.cs)在结算后优先处理死亡、普攻和技能动作。存活且没有主动作时，根据 `BattleMovementState.CanAdvance` 选择 Idle 或 Run。持续推摇杆顶墙时保持 Run，移速为零、禁止移动或结束追击且无手动输入时进入 Idle。
每个英雄的[动画组件](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Entities/Components/BattleEntityAnimationComponent.cs)只在切换时更新当前和上一段动画的类型、序号及进入时间。
时间以开局后的逻辑秒表示。普通移动切换取区间起点，进出攻击和死亡取对应逻辑步的结束时刻。采样器从模型的 Animator Controller 取得片段后，解除本局实例的控制器绑定，统一由 Playables 驱动骨骼。首份联机快照到达前显示待机姿势。

位置和动画使用相同的插值端点与播放时刻。

- 本人手动移动使用上一个与当前已完成的预测状态。刚恢复权威基准时两个端点重合，直接采样基准时刻。相同时间发生预测校正时仍重新采样。
- 本人追击、正式出手和其他英雄使用权威播放时间。缺少下一份快照时保持最近的姿势。[本人普攻预演](MobaBasicAttack.md#本人预演与校正)只覆盖前摇，按本地时间播放到出手姿势。确认后同一动作的进度不倒退，权威后摇和弹道按播放时间接管。
- 回放使用录像播放时间。录像 JSON 只记录初态和输入，预模拟生成动画快照。联机保留转向限速，回放直接应用采样朝向。

整步读取当前状态，进入下一个移动区间后读取该区间的帧末状态。待机和跑步按播放时间减去各自的进入时间循环采样，Run 匀速播放，移速变化不影响步频。
死亡和复活只在权威端点切换。Death 按死亡经过时间采样，到末尾后保持姿势。复活时直接切换到出生姿态，重置预测位置校正。名牌在存活时按生命和总护盾显示分段条，死亡时改为按播放时间计算的复活倒计时。

Idle 和 Run 切换后的 0.2 秒内线性混合，若过渡中再次切换，只保留最近两段。暂停、倒拖和跳转都按目标时刻重新计算权重。

普攻的前摇和后摇共用动作序号。连续起手时按新序号从头采样。前摇对齐实际可出手的首个逻辑步，后摇采样至片段末尾。现有模型没有出手事件标记，按动作曲线暂取 Archer 的 50% 和其他三套模型的 75% 作为出手姿势。Attack 与移动的混合时间为 0.06 秒。出手后直接恢复跑步时，上一段 Attack 仍可参与混合。

[攻击采样](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Ability/BattleAttackSampling.cs)按弹道编号插值。新箭从发射步出现，消失前的最后一段最多前进一个步长。太史慈的普通箭使用[远程普攻](../Data/MOBA/Json/Ability/100200.json) #03 的 `presentation.active`。强化箭使用[驰步强化普攻](../Data/MOBA/Json/Ability/100204.json) #01 的飞行表现。伤害、格挡、吸收等反馈跟随各自的结算事件。

## 技能特效

[技能编辑器](MobaDemo.md#技能表现)将 Cue ID 保存到技能或节点的 `presentation`。Buff 的 Cue 在 **MOBA → Buff 编辑器 → 表现** 中绑定，客户端用快照里的 BuffId 查找独立定义。客户端从[表现目录](../Client/MOBA/Assets/Moba/Asb/SkillArt/Cues/PresentationCues.asset)查找对应的 [GameplayCueConfig](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/PresentationCueCatalog.cs)。每个 Cue 按生命周期组织四组有序的 `CueAction`。特效模型、材质、拖尾形状和粒子曲线在 Prefab 资源中编辑。服务器只同步玩法状态和事件，修改特效不改变施法和伤害。

每名英雄在普攻技能的 `presentation.commit` 绑定独立的 `Cue.Attack.<英雄名>.Release`。这些 Cue 初始使用相同的出手光环 Prefab，可在表现 Cue 编辑器内分别调整。远程普攻引用的独立弹道配置按 `Cue.Projectile.<英雄ID>` 绑定飞行 Cue。

| 英雄 | 普攻配置 | 飞行 Cue | 外观 |
| --- | --- | --- | --- |
| 太史慈 | [100200](../Data/MOBA/Json/Ability/100200.json) | `Cue.Projectile.1002` | 箭矢 |
| 张角 | [100300](../Data/MOBA/Json/Ability/100300.json) | `Cue.Projectile.1003` | 蓝白电光 |
| 贾诩 | [100400](../Data/MOBA/Json/Ability/100400.json) | `Cue.Projectile.1004` | 黄绿毒珠 |
| 诸葛亮 | [100700](../Data/MOBA/Json/Ability/100700.json) | `Cue.Projectile.1007` | 金色机关镖 |
| 华佗 | [100800](../Data/MOBA/Json/Ability/100800.json) | `Cue.Projectile.1008` | 青玉叶片 |
| 貂蝉 | [100900](../Data/MOBA/Json/Ability/100900.json) | `Cue.Projectile.1009` | 粉紫星芒 |

### 生命周期和绑定

| 回调 | 何时触发 | Buff 表现示例 |
| --- | --- | --- |
| `OnActive` | 连续权威帧首次出现该实例或进入该阶段时触发一次 | 获得护盾时闪光 |
| `WhileActive` | 客户端首次看到持续状态时触发一次，包括中途加入和录像跳转后的首次显示 | 持续显示强化普攻的金色碎片 |
| `Executed` | 每次独立事件触发一次，同帧的多次命中分别播放 | 同一个 Buff 延长到期时间或改变层数 |
| `Removed` | 观察到实例消失或阶段退出时触发一次，包括中断 | 刃印消失时散出碎片 |

`WhileActive` 建立的 `GameplayCueInstance` 随宿主保留。后续每帧调用实例的 `Sample`，按播放时刻与宿主起点之差定位动作。暂停时可重复采样同一时刻。即使所有动作都在等待或已经到期，实例也保留到宿主结束。此时 `End` 释放仍在播放的动作，`Removed` 由权威帧变化单独触发。

连续播放时，如果从第 1 帧开始就已存在技能状态，可以从开局空状态判断首次激活。遇到缺口、重连或录像拖动时，结束旧实例，按目标时刻恢复持续状态，不补发 `OnActive`。播放时跨过多帧仍按权威帧顺序消费事件。持续阶段的回调与具体结果分开处理，滑步被打断会退出 `active`，只有到达终点才会触发 `land`。

| 配置位置 | 持续绑定，使用 OnActive、WhileActive、Removed | 瞬时绑定，使用 Executed |
| --- | --- | --- |
| Ability | `windup` 前摇、`recovery` 后摇 | `commit` 普攻出手或技能提交、`hit` 近战普攻或范围逐目标命中、`abort` 阶段提前中止 |
| 独立 Area | `active` 固定在区域中心，朝向取创建时的方向 | 区域回调产生的命中使用技能的 `hit` |
| 独立 Projectile | `active` 随弹道飞行，留空时不显示飞行特效 | `hit` 每次接触、`destroy` 弹道消失 |
| 状态规则和独立 Buff | `active` 跟随持有者 | `refresh` 同一实例延长到期时间或层数变化、`remove` 实例消失 |
| Dash | `active` 滑步期间 | `land` 到达终点 |
| Channel | `active` 在引导阶段按权威时间采样，完成或中断时移除 | 范围命中触发技能的 `hit` |

弹道的 `presentation.hit` 和 Buff 的 `presentation.refresh` 可单独绑定。留空时各自使用 `active` 所引用 Cue 的 `Executed`。弹道销毁、Buff 移除及滑步完成有独立的结果绑定。同时配置宿主的 `Removed` 和结果绑定时两者都会执行，避免在两处重复放置同一动作。

在表现 Cue 编辑器中，**Buff 实例策略**（`InstancingPolicy`）控制状态规则和独立 Buff 的 `presentation.active` 持续表现。

- `PerInstance` 是默认值。每个 Buff 独立触发和结束。
- `PerOwner` 让同一持有者的同一 Cue 共享一份表现。首个来源触发 `OnActive`，首次可见时触发一次 `WhileActive`，最后一个来源消失才触发 `Removed`。同帧替换来源沿用原实例和起点。参数取自最早仍存活的 Buff，负 `Start` 从当前最晚到期时间倒推。

两种策略都保留每个 Buff 的刷新和显式移除事件，`Executed` 仍逐次播放。录像跳转会追溯共享表现连续生效的起点，联机中途加入时以快照中最早仍存活的来源为准。

### 控制状态图标与表现

在 **MOBA → 战斗规则编辑器 → 状态限制** 编辑[状态规则](../Data/MOBA/Json/BattleRules.json)。`iconPath` 指向[头顶图标](../Client/MOBA/Assets/Moba/Asb/UI/Status)的单张 Sprite。可选的 `presentation` 支持 `active`、`refresh`、`remove`。Buff 的 `tags` 包含与规则行 `tag` 相同的具体控制标签时自动应用这些配置，Buff 自己的表现仍会叠加。两处指定相同的持续 Cue 时只启动一次。

[客户端](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/BattlePresentationCues.cs)从显示时刻的权威 Buff 快照读取毒、流血、刃印和已配置图标的控制状态。按仍生效的可见实例创建顺序从左到右排列，同帧按实例 ID 递增。同类状态只显示一个图标，位置取最早的有效实例。叠层和续期保留原位置，状态结束后其余图标补位，回放跳转按该时刻的快照恢复。优先级仅用于强制行为仲裁。

[英雄状态牌](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/UI/BattleHeroBillboards.cs)在血条上方保留一行图标，每格 28×28，间距 3。前三个从血条左端排起，超过三个时整行居中展开。锁定和选敌提示排在图标上方，血条点选范围保持不变。

例如[北海箭雨](../Data/MOBA/Json/Ability/100202.json)施加 `State.Control.Slow`，[状态规则](../Data/MOBA/Json/BattleRules.json)只配置减速图标 `Slow.png`，由 Billboard 状态栏按出现顺序显示。多个来源的减速共用一个图标，最后一个来源消失时移除。移速数值由[减速 Buff 图](../Data/MOBA/Json/Buff/10020201.json)的 `AddModifier` 控制。

### 动作和参数

| 动作 | 资源及行为 |
| --- | --- |
| `PlayEffect` | 按 Prefab 在场景内复用。以动作的绝对播放时间为准，正向播放只模拟时间差，暂停时只更新挂点。首次采样、出池复用、录像跳转或时间回退时，从零模拟到目标时刻 |
| `PlaySound` | 选择 AudioClip，配置音量、空间混合和循环。每次触发独立播放，录像暂停时暂停音源 |
| `CameraShake` | 指定英雄为当前观察席位时生效。按世界坐标振幅、频率和时长衰减，保留原始镜头跟随点 |
| `PlayAnimation` | 在英雄的手动播放图临时覆盖基础动作，使用与英雄骨骼匹配的非 Legacy 片段。死亡姿势优先，结束后恢复当前战斗姿势 |
| `SetMaterialProperty` | 通过 MaterialPropertyBlock 临时覆盖英雄或挂点下的 Shader 浮点属性，结束后恢复原值 |
| `CustomAction` | 选择根节点挂有 [CustomCueAction](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/Battle/Presentation/Cues/CustomCueAction.cs) 子类的 Prefab。每次播放独占实例，可实现 `Begin`、`Sample` 和 `End` |

`GameplayCueParameters` 记录宿主类型、施法者、持有者、目标、技能 ID、宿主配置 ID（`DefinitionId`）、动作序号、可用的实例 ID、姿态、施法或触发位置、半径和层数。角色用从零开始的席位下标表示，无目标时为 -1。弹道、区域、Buff 使用各自的配置 ID 与实例 ID。继续穿透或弹射时仍携带同一枚弹道的实例 ID。未携带的 ID 为 0。参数按值传递，自定义动作只处理本地表现。首次采样可能已在动作中途，暂停时会多次采样相同时刻。跳转和离开对局时先结束旧实例。

- `Prefab` 是默认外观，`EnemyPrefab` 可替换敌方施法的外观。挂点 `Origin` 在持续播放时跟随宿主，瞬时播放时固定在触发位置。`CastPoint` 使用施法点，`Caster`、`Owner`、`Target` 可填 `Socket` 指向相对路径或骨骼名。Buff 的 Owner 为持有者。没有目标时跳过 Target 项。
- `Offset`、`Rotation`、`Scale` 调整位置、角度和尺寸。`AlignRotation` 跟随宿主朝向，`ScaleByRadius` 将水平尺寸乘以技能半径。`Speed` 调节动作内部的播放速度，不改变宿主时间。动画、震屏和材质动作需要选中英雄挂点。同一英雄的多个动画或同一材质属性重叠时，后采样的动作优先。
- `Start` 和 `Duration` 使用秒。已知结束时间的持续效果允许从结束倒推，如首批落箭的 `-0.3`。持续效果随宿主结束，正时长可使它提前停止。瞬时效果必须配置非负起点和正时长。
- 联机和回放按播放时刻采样。技能提交和命中直接读[当步事件](Protocol/MobaBattleFrameSnapshot.md#当步事件)，中断、落地、移除等由相邻状态识别，快照缺口不会补造事件。录像跳转时补采样仍在播放窗口内的 `Executed` 和 `Removed` 视觉动作，跳过其声音、震屏和自定义行为，不重复派发飘字。滑步中本人使用预测时钟，落地以权威状态为准。

### Cue 美术风格

技能特效沿用 Polygon Fantasy Kingdom 的低多边形轮廓和分面配色。实体箭头、弩钉和炮弹使用[折面材质](../Client/MOBA/Assets/Moba/Asb/SkillArt/Cues/CueFacets.mat)，从顶点色和主光方向计算每个面的明暗，写入深度。雷纹、烟雾和拖尾使用透明顶点色，保留地面和角色的可读性。范围外沿用蓝色或红色区分阵营，内部纹理与亮片不改变技能边界。

指示器在 Cue 处理完隐身与显形后，按单位当前可见性绘制脚下的阵营圈。观察对象保留金色外沿。瞄准时用双色箭头表示方向，金色内圈表示中心效果范围。血条上的毒瓶、血滴和刃印分别沿用毒液、流血和回旋刃的颜色，控制气泡保持白底深色图案。

可在 REPLAYS 打开[三技能连招](../Server/MOBA/Moba.Battle.Tests/Cases/Hero/1002/TaishiCiCombo.json)观察。张飞跑进箭雨后减速，太史慈接贯阵神箭，向后滑步 4 米再射出强化箭。

| 动作 | 画面特征 |
| --- | --- |
| 据水横盾 | 举盾期间 `Cue.Buff.Guard` 跟随持有者，松手、破盾、中断或到期时移除 |
| 当阳怒喝 | 前摇范围圈跟随张飞，提交时向外扬起土黄色烟尘和碎石，被嘲讽者头顶显示怒脸气泡 |
| 燕人破阵 | 复用冲锋拖尾和落地碎光，提前进入后摇也播放落地表现。被推者头顶的击退箭头在撞墙眩晕后切换为旋涡气泡 |
| 太史慈普攻 | 普通箭使用 `Cue.Projectile.1002`。强化普攻的出手和飞行分别使用 `Cue.Attack.100204.Release` 与 `Cue.Projectile.100204`，后者显示金色双尾和亮金箭头。动作、弹道和相关事件用实际 `AbilityId` 定位表现，消费 Buff 后仍能从飞行途中恢复强化箭 |
| 贯阵神箭 | 蓝白双尾和向后展开的双翼随箭移动，每次命中在接触点迸出蓝色碎光 |
| 北海箭雨 | 预警用阵营色细圈标出伤害边界。前摇最后 0.3 秒分三批落下蓝羽木箭，提交时每处落点短暂显示箭身和碎屑 |
| 驰步连珠 | 金色拖尾沿滑步方向向后展开，落地时金橙色碎片向外散开。本人使用预测时钟和校正后的角色位置，远端与回放使用权威播放时钟 |
| 连环落雷 | 只显示飞行中的蓝白电光，沿同一弹道编号插值，按当前目标转向 |
| 太平禁咒 | 金色符箓带着紫色短尾迹追踪选定敌人。命中后在血条上方显示沉默气泡。减抗没有视觉标记 |
| 八阵伏钉 | 仅己方显示机关和触发边界。触发时在命中目标处播放尖刺，替换或到期时安静回收 |
| 霹雳炮 | 以区域中心和发射向量恢复炮弹轨迹。蓝红外圈区分阵营，金色内圈标记击飞范围。到期播放爆炸，英雄按击飞 Buff 起止时间抬升和落地 |
| 闭月惊梦 | 星体和碎片复用貂蝉的粉紫星芒，尺寸分别为普通弹道的 1.65 倍和 0.85 倍。睡眠和减速图标由各自的 Buff 驱动 |
| 倾城一舞 | 魅惑图标随 Buff 显示，强制行走沿用权威路径位置和跑步动画 |
| 连环计 | 从当前世界快照的 Links 读取两端，用粉紫色连线与圆环标记。任意一端不可见时隐藏整条连线，回放跳转后按目标帧重建 |
| 疑兵迷烟 | `VenomMist` 由资源库中的 `SM_Particle_Smoke_01` 网格组合而成。低矮烟团在范围内错开起伏和漂移，边界固定 |
| 黄天雷阵 | 前摇标出地面范围，引导期间显示阵营色外沿和四道短雷纹，施法者血条下方显示金色倒计时条。每个 `SkillHit` 在命中位置播放带分叉的蓝白闪电和金色碎光，空跳只保留雷阵。落雷不创建逻辑弹道 |

## 后续战斗功能的接入规则

M6 先接入英雄、技能对象和技能引起的可见性变化。M7 再接入小兵、建筑和全图战争迷雾。当前已接入上表中的模块和资源反馈，以下玩法逐项扩展。

新增需求先判断数据由谁维护、何时更新、何时销毁。随已有单位同步更新和释放的外观放在单位视图内。拥有独立生命周期或播放时机的对象交给单独模块，由 `BattlePresentation` 明确安排顺序。例如投射物可能在施法者死亡后继续飞行，应独立于施法者模型。批量单位由模块统一遍历，避免给每个对象挂独立的 `Update` 或每帧复制整份快照。

| 玩法 | 表现粒度 | 通信与生命周期 |
| --- | --- | --- |
| 替身、弩机、八阵伏钉与战旗 | 按技能实例或局内实体 ID 管理视图 | 依据对象自身的状态和可见性创建、更新、回收。施法者死亡是否撤销由对应技能规则决定 |
| 普攻、技能、目标选择 | 每个单位维护当前动作，瞄准指示器只属于本机操作 | 施法阶段和起止帧驱动动画进度。松手提交输入，本机可预演起手，取消或拒绝时撤销预演 |
| 投射物和命中 | 有独立轨迹的投射物按实例显示，命中特效、飘字和音效按事件播放 | 轨迹跟随帧状态，命中取权威事件。客户端碰撞或特效结束不能触发伤害 |
| Buff、血条、死亡与复活 | 持续效果附着于单位，HUD 消费相同的可见状态 | 按状态恢复血量、层数、剩余时间和存活外观。死亡音效等瞬时反馈单独消费 |
| 小兵、塔、水晶 | 按实体 ID 管理可见实例，按单位类型集中更新 | 根据可见状态创建、更新、回收。静态地图只保留地形和装饰，可摧毁建筑由单位视图管理 |
| 战争迷雾 | 共享一份服务端允许展示的单位集合 | 失去视野时同步移除模型、附着效果、名牌和小地图标记。重新可见按新状态建立，禁止从旧位置插值泄露路径 |

**持续状态可重建，瞬时事件只消费一次。** 新增 `BattleEvent` 时，按播放时间跨过的帧区间顺序消费。一次跨多帧要覆盖中间事件，停留同一帧或预测重放不重复触发。事件需要本局内稳定的标识，例如权威帧号与帧内序号。跨缺口重建时恢复持续状态并对齐消费进度，跳过已过期的瞬时反馈。

例如本机预演普攻起手后，可按输入序号将确认与预演关联，避免确认时再次起手。伤害数字等待命中事件，血条取对应播放时刻的生命值。即使同一帧多次命中，也不能用血量差倒推出事件次数。
