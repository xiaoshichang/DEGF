# DEGF 开发指南

## 项目介绍

DEGF 是分布式实体游戏框架。Unity 客户端和 C++ / .NET 服务端在 `main` 上支持两个独立 Demo。[项目概览与快速启动](README.md)

**只按满足当前需求的最简模型实现。** 优先复用已有流程，不为假设的需求增加抽象、状态或兜底分支。入口已校验且不会变化的条件，内部不重复判空或检查。

## 目录介绍

`Client/Shared`、`Server/Engine` 和 `Server/Framework` 属于公共层。`Client`、`Server`、`Data` 下的 `MMO` 和 `MOBA` 目录分别归各 Demo。
公共层不依赖 Demo，两个 Demo 不互相引用。[目录与依赖边界](Docs/RepositoryLayout.md)

## 服务端架构

GM 管理集群，Login 单例负责鉴权，Gate 管理连接与路由，Game 承载实体。跨 Game 通信必须经过 Gate。
[集群、实体与通信](Docs/ServerArchitecture.md)

## 客户端架构

两个 Unity 工程只链接 DEGF 自有源码，分别维护插件、第三方代码和资源。首次打开前运行 `python Client/setup_links.py`。
[客户端架构与生命周期](Client/README.md)

## 基建

改代码前查阅[编码、构建与验证规范](Docs/Infrastructure.md)。保留外部输入、会话隔离、生命周期和资源所有权的必要检查。
当前只编译受影响的工程，不新增或运行测试。仅改文档无需编译。
不手改生成文件。新增 Unity 资源要带 `.meta`，移动时保留 GUID。

## MMO Demo

`Demo.*` 属于 MMO，包含登录、角色、移动、场景切换和 AOI 表现。[MMO 业务与资源入口](Docs/MmoDemo.md)

## MOBA Demo

`Moba.*` 已支持登录、大厅、5v5 自定义房间和单路联机对战。真人可控制英雄移动、追击和普攻，补位 AI 在出生点待机。
主动技能支持瞄准和目标选择，太史慈的贯阵神箭已接入[技能节点图](Docs/MobaDemo.md#技能节点图)。兵线、推塔和胜负判定尚未接入。[MOBA 现状与扩展入口](Docs/MobaDemo.md)

## 提交规范

- **框架层和 Demo 实现必须分开提交。** 同一功能涉及两层时，先提交可独立编译的框架改动，再提交 Demo 接入。
- 按职责划分范围。公共接口、通用协议和生成器属于框架。业务代码、玩法配置、表格和资源归对应 Demo。每次提交只解决一个问题。
- 提交前用 `git diff --cached --name-status` 和 `git diff --cached` 核对文件及内容。若混入其他范围，用 `git add -p` 分块暂存或按文件拆分。
- 提交标题用英文动词开头，写明影响范围和改动。提交相关源码、资源、`.meta` 和文档，排除无关修改、缓存和本地链接。
- 计划和规格草稿只在会话内使用，不写入仓库。需长期保留的约定更新到对应正式文档。
