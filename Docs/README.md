# DEGF 文档索引

首次使用项目请先看[启动说明](../README.md)。目录根部保留架构和 Demo 总览，单项功能与流程按主题归档。

## 总览

- [目录与依赖边界](RepositoryLayout.md) · [基建、编码与验证](Infrastructure.md)
- [服务端架构](ServerArchitecture.md) · [客户端架构](../Client/README.md)
- [MMO Demo](MmoDemo.md) · [MOBA Demo](MobaDemo.md) · [实时联机框架与 MOBA 开发计划](MobaDevelopmentPlan.md)

## 专题

| 目录 | 文档 |
| --- | --- |
| Avatar | [跨 Game 迁移](Avatar/AvatarEntityImmigrationDesign.md) · [主动退出与会话边界](Avatar/ActiveLogoutDesign.md) |
| Client | [启动与入场](Client/ClientStartup.md) · [实体与切图](Client/ClientEntities.md) · [MMO 碰撞层](Client/ClientLayers.md) |
| Client | [客户端输入系统与 UI 开发规范](Client/ClientInput.md) |
| Client | [网络链路统计与读图指南](Client/NetworkStatistics.md) |
| Client | [KCP 弱网模拟与 GM 指令](Client/NetworkSimulation.md) |
| Data | [配置表接入](Data/DataProjects.md) · [数据框架设计](Data/DataFrameworkDesign.md) |
| MOBA | [房间与战斗生命周期](MobaDemo.md#房间与战斗生命周期) · [双端共享战斗逻辑](MobaDemo.md#双端共享战斗逻辑) · [编译共享源码](Infrastructure.md#moba-战斗逻辑库) |
| MOBA | [战斗网络面板读图指南](MobaNetworkPanel.md) · [网络时间轴设计与调优](MobaNetworkTiming.md) |
| Foundation | [异常处理](Foundation/ErrorHandling.md) · [共享数学库](Foundation/SharedMathematics.md) · [对局碰撞世界](Foundation/CollisionWorld.md) |
| Foundation | [确定性随机数](Foundation/DeterministicRandom.md) · [固定逻辑帧时钟](Foundation/FixedTick.md) · [网络时间同步](Foundation/NetworkTime.md) |
| Protocol | [RPC 与系统命令](Protocol/RpcAndSystemCommand.md) · [MOBA 战斗载荷编解码](Protocol/MobaBattleSerialization.md) |
| Protocol | [MOBA 有序输入与确认](Protocol/MobaBattleInput.md) · [MOBA 状态帧同步](Protocol/MobaBattleFrameSnapshot.md) · [MOBA 帧历史与输入缓存](Protocol/MobaBattleHistory.md) |
| Protocol | [RPC 初版方案（历史参考）](Protocol/RpcDesign.md) |
