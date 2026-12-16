# 目录与依赖边界

按照改动的职责选择源码位置。两个 Demo 分别依赖公共代码，彼此独立。原有 `Demo.*` 类型和资源路径都属于 MMO。

| 要修改的内容 | 维护位置 |
| --- | --- |
| 独立定点数数学库 | [ShareLibrary/FixedNumerics](../ShareLibrary/FixedNumerics)，仅依赖 .NET 标准类库 |
| 独立二维碰撞库 | [ShareLibrary/Collision2D](../ShareLibrary/Collision2D)，仅通过公开接口引用 FixedNumerics，两个库都不依赖 DEGF 或 Unity |
| 独立确定性随机数库 | [ShareLibrary/DeterministicRandom](../ShareLibrary/DeterministicRandom)，仅依赖 .NET 标准类库 |
| 独立固定逻辑帧时钟 | [ShareLibrary/FixedTick](../ShareLibrary/FixedTick)，仅依赖 .NET 标准类库 |
| 客户端框架和双端 C# 源码 | [Client/Shared/DEFramework/Scripts](../Client/Shared/DEFramework/Scripts) |
| MOBA 双端战斗逻辑库 | [ShareLibrary/Moba.Battle](../ShareLibrary/Moba.Battle)，仅依赖 FixedTick 和标准类库 |
| 原生引擎、网络节点和集群脚本公共实现 | [Server/Engine](../Server/Engine) |
| .NET 服务端框架、双端源码链接工程和生成器 | [Server/Framework](../Server/Framework) |
| MMO 业务 | [客户端](../Client/MMO/Assets/Demo)、[服务器](../Server/MMO)、[配置表](../Data/MMO/Excel) |
| MOBA 业务 | [客户端](../Client/MOBA/Assets/Moba)、[服务器](../Server/MOBA)、[配置表](../Data/MOBA/Excel) |
| 长期维护的设计和操作说明 | [Docs](./)、[客户端说明](../Client/README.md) |

## 客户端与双端共享源码

两个工程的 `Assets/DEFramework/Scripts` 都指向同一个源码目录。修改链接中的文件会同时影响两个项目。
修改公共代码时从真实路径编辑并暂存。目录链接由 [setup_links.py](../Client/setup_links.py) 在本地创建。
每个项目的 `Assets/Plugins`、`Assets/Scenes`、`Assets/Settings`、`Packages` 和 `ProjectSettings` 独立维护。

| 目录/程序集 | 职责 |
| --- | --- |
| `DE.Client.Foundation` | 应用架构、资源、日志、网络、UI、实体、鉴权和 GM 等客户端核心能力 |
| `DE.Client.Features` | 可复用的游戏功能扩展层，当前保留程序集说明 |
| `DE.Client.Editor/Editor` | 仅在 Unity Editor 编译的框架编辑器工具 |
| `DE.Share.Foundation` | 双端共享的基础类型和浮点数学类型 |
| `DE.Share` | 双端共享的属性标记、消息和 RPC 定义 |
| `DE.Share.DataFramework` | 配置表描述、加载、缓存、Provider 和 DataRuntime |
| `DE.Share.Data` | 框架配置行定义，如 Space、Npc |

- MMO 源码位于 `Client/MMO/Assets/Demo/Scripts`，包含 `Demo.Client` 和 `Demo.Share.Data`。
- Foundation 不依赖 Features 或 Demo。Features 可依赖 Foundation。框架层不引用 Demo 业务或 Demo 数据类型。
- MOBA 客户端源码位于 `Client/MOBA/Assets/Moba/Scripts/Moba.Client`。双端战斗逻辑由独立的 `Moba.Battle.dll` 提供。
  客户端显式引用 [Unity 插件](Infrastructure.md#moba-战斗逻辑库)，[服务端工程](../Server/MOBA/Moba.Server/Moba.Server.csproj) 通过项目引用构建。
- 两个 Demo 通过 `ApplicationRoot.RegisterGameplay` 注册业务程序集和 `GameInstance` 工厂，框架不直接创建 Demo 类型。
- 程序集边界和引用由 `.asmdef` 管理。MMO 使用的两个共享数据程序集关闭自动引用，使用方应显式添加引用。
- `Assets/csc.rsp` 定义 `DE_CLIENT`。服务端通过 `Server/Framework/Directory.Build.props` 统一定义 `DE_SERVER`。
- `MMO.sln`、`MOBA.sln` 和客户端 `.csproj` 由 Unity 生成，不纳入版本控制。调整程序集后先在 Unity 刷新资源并重新生成项目文件。
- 移动资源时保留 `.meta` GUID。新增资源需包含相应 `.meta`，避免破坏场景、脚本和程序集引用。

## 服务端公共层

### Server/Engine

- C++17 CMake 工程，目标程序为 `DEServer`。
- `src` 包含节点、网络、HTTP/Telnet、配置、日志、定时器和托管运行时桥接。`3rd` 管理本地第三方依赖。
- C++/C# 桥接两端分别位于 `src/managed` 和 `Server/Framework/DE.Server/NativeBridge`。
- `build_engine.bat` 默认构建 Debug，输出目录为 `build/engine`。Windows 可执行文件位于 `build/engine/src/Debug/DEServer.exe`。

### Server/Framework

- 单独构建公共框架时使用 [DE.Server.csproj](../Server/Framework/DE.Server/DE.Server.csproj)，项目引用覆盖共享源码工程和生成器。
  [DE.Share.Tests](../Server/Framework/DE.Share.Tests/DE.Share.Tests.csproj) 保留为独立测试工程。
- `DE.Server.Foundation` 为服务端基础层。`DE.Server` 实现实体框架、数据库、鉴权和 NativeBridge。
- `DE.Share.Foundation`、`DE.Share`、`DE.Share.DataFramework`、`DE.Share.Data` 链接 Unity 框架目录中的共享源码。
- `Server/MMO/Demo.Share.Data` 链接 Unity MMO 目录中的共享数据源码。修改共享类型时直接修改这些源文件，不维护服务端副本。
- `DE.Share.EntityPropertySG`、`DE.Share.EntityRpcSG`、`DE.Share.DataTableSG` 分别生成实体属性访问及回调、RPC 和配置表代码。
  属性生成器同时生成双端各类的强类型序列化和反序列化方法，不进行跨组件属性重名检查。

## 各 Demo 的服务端目录

| 相对路径 | MMO | MOBA |
| --- | --- | --- |
| 解决方案 | [mmo-server.sln](../Server/MMO/mmo-server.sln) | [moba-server.sln](../Server/MOBA/moba-server.sln) |
| 业务代码 | [Demo.Server](../Server/MMO/Demo.Server) | [Moba.Server](../Server/MOBA/Moba.Server) |
| 业务数据 | [Demo.Share.Data](../Server/MMO/Demo.Share.Data) | 当前只引用框架数据工程 |
| 集群配置 | [Config](../Server/MMO/Config) | [Config](../Server/MOBA/Config) |
| 启停入口 | [Scripts](../Server/MMO/Scripts) | [Scripts](../Server/MOBA/Scripts) |

服务端的 `.sln` 和 `.csproj` 由仓库维护。构建公共层时不加载业务工程。构建某个 Demo 时会编译它引用的公共工程。
双端类型只维护一份源码，修改共享数学类型前查阅[共享数学库](Foundation/SharedMathematics.md)，配置表见[数据工程](Data/DataProjects.md)。
