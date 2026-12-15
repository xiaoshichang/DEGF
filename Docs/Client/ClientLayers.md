# Unity Layer 用途与碰撞配置

适用于 `Client/MMO`。这里的 Layer 指 Unity Inspector 顶部的 GameObject Layer。
下表中的“角色”指本地玩家的 `CharacterController`，“镜头”指玩家虚拟相机的 `CinemachineDeoccluder`。
这些配置只在客户端生效，服务器仍按既有移动协议校验位置。

## 场景物件怎么选层

**地面、墙体等实体物件优先用 `SceneCollider`，角色和镜头共用同一个 Collider。**
只有两者需要不同的阻挡范围时，才需要拆开设置。下表假定阻挡物的 Collider 已启用并关闭了 `Is Trigger`。

| 编号 | Layer | 阻挡角色 | 触发镜头避障 | 项目中的用途 |
| --- | --- | --- | --- | --- |
| 9 | `SceneCollider` | 是 | 是 | 地面、桥面、建筑墙体、树干、岩石等。地面也靠这一层承托角色。 |
| 10 | `AirwallCollider` | 是 | 否 | 地图边界、河道空气墙。玩家无法越过，镜头可以伸到边界外。 |
| 11 | `CameraCollider` | 否 | 是 | 建筑上层、屋顶等补充遮挡。镜头会被拉近，角色可以从下方通行。 |
| 8 | `Character` | 否 | 否 | 本人实体 Root 上的控制器和四个角色模型根节点的胶囊触发器。角色之间可以穿行，经过镜头前不会推近镜头。 |

纯装饰物件若不参与碰撞或查询，保留 `Default` 即可，无需添加 Collider。

### 预制体示例

Unity 在**挂载 Collider 的 GameObject** 上读取 Layer。同一对象上的多个 Collider 共用一个 Layer。
父子节点可以使用不同的 Layer。修改父节点时，若子节点已有专用层，选择仅修改当前对象，避免递归覆盖。

| 预制体 | 根节点 | 子节点 | 实际效果 |
| --- | --- | --- | --- |
| [主城地面][square] | `SceneCollider` | `MovementBarriers` → `AirwallCollider` | 地面承托玩家，四周边界只限制移动。 |
| [郊外地面][valley] | `SceneCollider` | `MovementBarriers` → `AirwallCollider` | 边界和河道阻挡玩家，转动镜头看向河对岸时不会被空气墙拉近。 |
| [风车房][mill] | `SceneCollider` | `CameraRoof` → `CameraCollider` | 下层复用墙体碰撞，高处用简化的 BoxCollider 补足屋顶范围。 |

主城和郊外的静态地面使用非凸 `MeshCollider`，与同节点的 `MeshFilter` 引用同一个 Mesh。
圆形广场、铺装边缘和草地按网格表面承托角色。替换地面 Mesh 时同步更新两个组件的引用，保留独立的空气墙和桥面碰撞。

制作新建筑时，先检查墙体碰撞能否覆盖镜头可能经过的高度。若已经覆盖屋顶，无需再加 `CameraRoof`。
若扩大墙体碰撞会封住门洞或屋檐下的通道，只把额外的遮挡范围做成 `CameraCollider` 子节点。

## Unity 内置层和空闲编号

当前玩家移动和镜头避障均未选中以下各层。其他物理查询仍由各自的 LayerMask 决定。

| 编号 | Layer | 当前用途和影响 |
| --- | --- | --- |
| 0 | `Default` | 普通节点、模型和装饰。放在这一层的地面 Collider 无法承托当前玩家，墙体也不会触发镜头避障。 |
| 1 | `TransparentFX` | 预留给特效。物件是否透明由材质和渲染设置决定。 |
| 2 | `Ignore Raycast` | Unity 默认射线查询会跳过这一层。显式指定包含它的查询仍可命中。 |
| 4 | `Water` | 水面分类。郊外河道的移动限制由 `AirwallCollider` 实现，水面层本身不限制通行。 |
| 5 | `UI` | 界面对象。角色移动和镜头避障均忽略这一层。 |
| 3、6、7、12–31 | 未命名 | 当前没有项目用途。分配新层时同步检查物理矩阵和查询掩码。 |

## 配置如何生效

### 角色移动与入场

- [移动组件][movement] 在初始化时将本人实体 Root 设为 `Character`，并在该节点创建 `CharacterController`。
- [Physics 碰撞矩阵][physics] 中，`Character` 只与 `SceneCollider`、`AirwallCollider` 发生物理碰撞。
  `AirwallCollider` 用于不可见的移动边界。其他物理对象是否与空气墙碰撞，取决于矩阵中相应的层组合。
- 入场或服务器纠正位置后，控制器重新启用时用 `Physics.OverlapSphere` 查询同样的两层并忽略触发器。
  若入场点已被障碍物包住，控制器暂时忽略对应碰撞体，走出后恢复阻挡。非凸地面网格始终参与碰撞。镜头查询不受这项临时处理影响。

### 镜头避障与画面显示

- [玩家镜头][camera] 的 `CollideAgainst` 只包含 `SceneCollider`、`CameraCollider`，避障查询忽略触发器。
  `CameraCollider` 在碰撞矩阵中关闭了与所有层的物理接触，镜头仍能通过显式 LayerMask 查询到它。
- 遇到遮挡时，`PullCameraForward` 沿视线拉近镜头。遮挡解除后，镜头平滑回到玩家设定的距离。
  玩家可调范围为 2 至 15 米，避障时的实际距离可以小于 2 米。
- [Runtime 主相机][runtime] 的 Culling Mask 和 [Renderer3D][renderer] 的不透明、透明物体掩码当前均包含全部层。
  `CameraCollider` 不会自动隐藏模型，`AirwallCollider` 也不会让物体透明。只需阻挡时，子节点只挂 Collider 即可。

## 修改配置与排查

在 Unity 的 **Project Settings → Tags and Layers** 查看[名称和编号][tags]，在 **Project Settings → Physics → Layer Collision Matrix** 查看层间碰撞关系。
预制体保存层编号，移动和镜头代码按名称取层。改名时同步更新代码，调整编号时同步迁移预制体、场景和碰撞矩阵。

| 现象 | 优先检查 |
| --- | --- |
| 玩家穿墙或从地面掉落 | 检查实际挂载 Collider 的节点是否仍在 `Default`，Collider 是否启用，是否误勾了 `Is Trigger`。 |
| 贴近河岸或地图边缘时镜头突然拉近 | 检查空气墙是否被递归改成了 `SceneCollider`，或与地面 Collider 挂在同一节点。 |
| 低角度能避墙，高角度仍穿屋顶 | 检查碰撞体的顶部高度和屋檐覆盖范围，再决定是否补充 `CameraCollider`。 |
| 新增层后角色移动和入场表现不一致 | 对照碰撞矩阵中 `Character` 一行和移动组件的 `_movementLayers`，确认包含相同的阻挡层。 |

[tags]: ../../Client/MMO/ProjectSettings/TagManager.asset
[physics]: ../../Client/MMO/ProjectSettings/DynamicsManager.asset
[movement]: ../../Client/MMO/Assets/Demo/Scripts/Demo.Client/Entities/DemoClientAvatarEntity/ClientPlayerAvatarMovementComponent.cs
[camera]: ../../Client/MMO/Assets/Demo/Scripts/Demo.Client/GameplaySystems/Camera/PlayerFirstPersonCamera.cs
[runtime]: ../../Client/MMO/Assets/Scenes/Runtime.unity
[renderer]: ../../Client/MMO/Assets/Settings/Renderer3D.asset
[square]: ../../Client/MMO/Assets/Demo/Asb/SceneItem/KingdomSquare/KingdomSquare.prefab
[valley]: ../../Client/MMO/Assets/Demo/Asb/SceneItem/MillValley/MillValley.prefab
[mill]: ../../Client/MMO/Assets/Demo/Asb/SceneItem/Bld_Preset_House_Windmill_01/Bld_Preset_House_Windmill_01.prefab
