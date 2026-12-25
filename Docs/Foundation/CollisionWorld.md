# 对局碰撞世界

[BattleCollisionSystem](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Systems/Collision/BattleCollisionSystem.cs) 独占本局的 `ICollisionWorld2D`。
客户端和服务端分别维护一份，单线程使用。全部系统就绪后才注册英雄碰撞体。结束时先销毁实体，再由碰撞系统清空映射并关闭世界。
碰撞世界的生命周期跟随[单局战斗](../MobaDemo.md#房间与战斗生命周期)，保留房间时也会清理本局数据。
碰撞世界不驱动逻辑帧。战斗系统先更新逻辑位置，再查询当前姿态下的接触结果。Unity 的插值姿态不参与计算。

## 单位与地形

`UnitLayer = 1` 包含英雄圆形碰撞体，`TerrainLayer = 2` 包含静态墙体。`Count` 包含两层，查询英雄时应指定单位层。
[导航系统](../MobaNavigation.md)在初始化时按原始地图边界和合并墙体的每条边注册 `Segment2D`，结束时随碰撞世界释放。地形没有实体 ID，`TryGetEntityId` 对其返回 `false`。
英雄半径只在烘焙导航面时扩张一次。用 `TryGetTerrainEdge` 查询地形边编号，用 `IsTerrain` 判断起点是否在实体内。

## 注册与更新

[公开接口](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/World/ICollisionWorld2D.cs) 位于 `Collision2D` 命名空间。
形状使用局部坐标，`position` 是平移量。可直接传入 `Circle2D`、`AABB2D`、`Capsule2D` 和 `Segment2D`。线段按零半径胶囊处理。

```csharp
var world = battle.GetSystem<BattleCollisionSystem>();
const uint unit = BattleCollisionSystem.UnitLayer;
ColliderId self = hero.Collision.ColliderId;
hero.Transform.SetPosition(position);

var nearby = ColliderShape2D.CreateCircle(5);
var filter = new CollisionFilter(unit, self);
Span<ColliderId> buffer = stackalloc ColliderId[32];
QueryResult result = world.Overlap(nearby, position, filter, buffer);
if (result.IsTruncated)
{
    // 扩大调用方缓冲区后，在本次世界状态改变前重查。
    buffer = new ColliderId[result.TotalCount];
    result = world.Overlap(nearby, position, filter, buffer);
}
```

局内组件通过 `AddCollider` 和 `RemoveCollider` 同时维护碰撞体和实体映射，使用 `TryGetEntityId` 反查命中对象。
`BattleEntityTransformComponent.SetPosition` 同步更新已绑定的碰撞体。业务侧不直接持有底层世界。以下为底层接口约定。

- 每个碰撞体占一个非零单比特层。查询可组合多层，`CollisionFilter.All` 匹配全部层，默认掩码 0 不匹配任何层。
- `SetPosition`、`SetShape`、`SetLayer`、`SetEnabled` 立即生效。禁用时仍计入 `Count`，位置与形状可更新，重新启用后按最新姿态查询。
- `ColliderId` 只在原世界有效。移除后旧 ID 不复用，`Clear()` 保留世界并使已有 ID 全部失效。
  对无效 ID 调用 `Remove` 返回 false，修改操作抛出 `ArgumentException`。释放世界后不能再注册、修改或查询。
- 每次查询只返回同一碰撞体一次。一个单位拥有多个碰撞体时，业务按需通过自己的单位映射去重。

## 查询约定

| 接口 | 结果 |
| --- | --- |
| `Overlap` | 与查询形状重叠或相切的碰撞体 ID，顺序未指定 |
| `Raycast` / `RaycastAll` | 沿有限线段查询最早接触或所有接触 |
| `CircleCast` / `CircleCastAll` | 指定世界坐标起始圆和本步位移，查询最早接触或所有接触 |

多命中接口使用调用方的 `Span<T>`。只读取前 `WrittenCount` 项，`TotalCount` 包含未写入的命中，空缓冲区也可计数。
射线和扫掠按精确接触时间排序后保留最早的结果。起点已接触时 `Geometry.InitialOverlap` 为真。
新接触的比例也可能截断为零，不能仅凭 `Fraction` 判断。详见[几何边界约定](SharedMathematics.md#2d-geometry)。

同一查询内的 `ContactGroup` 从 0 递增，精确接触时刻相同的命中属于同一组。单命中接口只选最早组中的一个碰撞体。
涉及阵营、不可选中、阻挡、穿透或同帧优先级时，先获取完整结果，再按组依次过滤，组内按业务优先级和稳定局内 ID 选择。
不要用碰撞体 ID 或注册次序作为跨端裁决依据。世界查询把目标视为静止，双圆相对运动可使用 `Geometry2D.CircleCast` 的双位移重载。

## 空间索引和替换边界

[默认实现](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/World/CollisionWorld2D.cs) 使用
[稀疏均匀网格](../../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle/Collision2D/Spatial/UniformGrid.cs)，默认格宽 4 米，构造时可调整。
索引覆盖闭包围盒跨越的所有格子，先去重和过滤，再调用 `Geometry2D` 精确检测。世界坐标、位移终点和包围盒边界须在定点数范围内。
单个碰撞体覆盖超过 1024 格时单独保存，每次查询均纳入候选。查询范围超过该限制时扫描非空格子，避免枚举巨量空格。

业务只依赖查询接口和结果。替换索引或引擎前，在相同密集单位场景下比较查询耗时、内存分配和整帧耗时。
替换后需要保持相切、初始重叠、去重、精确命中顺序与缓冲区截断语义。寻路、自动碰撞响应和伤害判定由其他系统负责。
