# MOBA Demo

MOBA 当前提供独立的 Unity 工程和服务端业务程序集，便于在已有实体框架上开发。尚未实现登录界面、地图加载、匹配或对局。
打开 [Runtime 场景](../Client/MOBA/Assets/Scenes/Runtime.unity) 时，空场景符合当前实现。

从公共框架到首版 1v1 对局的工作项和交付标准见[实时联机框架与 MOBA 开发计划](MobaDevelopmentPlan.md)。

## 已有流程

1. [MobaBootstrap](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/MobaBootstrap.cs) 在场景加载前注册 `Moba.Client` 和游戏实例工厂。
2. [MobaGameInstance](../Client/MOBA/Assets/Moba/Scripts/Moba.Client/MobaGameInstance.cs) 初始化时加入 `EntityUpdateSystem` 并订阅 `SpaceEntered`。
3. 收到入场事件后，遍历 `PreviousSpaces`，调用本人实体的 `DestroyRetiredSpace` 释放旧空间。退出时先取消订阅，再执行基类清理。

## 业务边界

[客户端实体](../Client/MOBA/Assets/Moba/Scripts/Moba.Client) 与[服务端实体](../Server/MOBA/Moba.Server) 通过框架的类型发现规则配对。

| 角色 | 客户端 | 服务端 |
| --- | --- | --- |
| 本人 | `MobaClientPlayerAvatarEntity` | `MobaServerAvatarEntity` |
| 其他玩家 | `MobaClientAvatarEntity` | `MobaServerAvatarEntity` |
| NPC | `MobaClientNpcEntity` | `MobaServerNpcEntity` |
| 空间 | `MobaClientSpaceEntity` | `MobaServerSpaceEntity` |

本人和观察者使用不同客户端类型。新增客户端业务实体时保留 `[Preserve]`，以便反射创建。
玩法系统由 `MobaGameInstance` 注册。MOBA 自行维护插件、场景和 UI，避免引用 MMO 的 `Demo.*` 类型和资源路径。

## 服务端逻辑帧

每个 [MobaServerSpaceEntity](../Server/MOBA/Moba.Server/MobaServerSpaceEntity.cs) 在 `PostInitialize` 中启动自己的
[FixedTickScheduler](../Server/MOBA/Moba.Server/Timing/FixedTickScheduler.cs)，在 `PreUnInitialize` 中先停止调度再清理组件。
调度器在 Game 线程上按 30 Hz 调用空间的 `OnFixedTick`，当前仅预留权威模拟入口。

调度器用 `Stopwatch` 的时间增量推进[固定逻辑帧时钟](Foundation/FixedTick.md)。每次唤醒最多消费 4 帧，
扣除回调耗时后将剩余等待向上取整到毫秒。出现积压或下一帧已到期时，用 0 ms 的一次性 `DETimer` 交回事件循环后继续。
回调内销毁空间会终止本轮补帧。调度异常时记录空间 ID、帧号和异常，停止该空间的逻辑帧。

## 本地配置

- 服务端构建 [MOBA.sln](../Server/MOBA/MOBA.sln)。[本地配置](../Server/MOBA/Config/local-dev.json) 加载 `Moba.Server.dll`，登录端口为 14100，GM HTTP 端口为 15101。
- `Moba.Server` 直接引用 `FixedTick` 工程，部署时保留业务输出目录中的 `FixedTick.dll`。
- [Data/MOBA/Excel](../Data/MOBA/Excel) 目前包含 `SpaceData.xlsx` 和 `NpcData.xlsx`，对应框架的配置行。默认空间为 1，尚未绑定地图预制体。
- 从仓库根目录运行 `python Server/MOBA/Scripts/start_server_cluster.py` 可启动本地集群。构建、停止和监控入口见[项目首页](../README.md)。
