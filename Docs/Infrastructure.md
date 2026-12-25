# 基建、编码和验证

## 实现原则

按当前功能需要的最简模型实现。先确定输入、结果及负责维护状态的对象，沿用已有调用链。只有现有流程无法表达明确需求时，才引入新抽象、状态或中间层。

- 已由入口校验的参数、构造时建立且使用期间稳定的依赖，内部直接使用。避免逐层判空、重复规范化或用空值静默跳过错误。
- 只在条件可能变化时重新检查。例如请求完成后，切图可能已替换角色模型，需要核对当前句柄。同步调用中途没有发生替换，就不重复核对。
- 外部数据合法性、会话身份、生命周期重入、资源所有权和持久化确认仍须保证。具体取舍见[代码检查与异常处理边界](Foundation/ErrorHandling.md)。

## 按改动选择验证范围

当前阶段按改动范围编译，不新增或运行测试。仅修改文档时，核对路径、链接和命令即可。
历史文档中的路径与工程有出入时，以当前源码、`.csproj` 和 `.asmdef` 为准。

| 修改范围 | 验证范围 |
| --- | --- |
| `Moba.Shared.Battle` | 修改共享源码时，刷新 Unity 工程并编译 MOBA 客户端和服务端。 |
| 单个 Demo 业务 | 编译对应的 Unity 工程或服务端解决方案。双端业务数据改动需检查两端。 |
| `Client/Shared` | 编译两个 Unity 工程及受影响的服务端解决方案。 |
| 服务端框架 | 编译 `DE.Server.csproj` 和依赖改动接口的 Demo。 |
| NativeBridge、跨语言结构布局或消息协议 | 核对 C++ 与 C# 两端定义，重建受影响的引擎与托管工程。 |

## 工具链

两个 Unity 工程使用 `2022.3.62f3c1`。版本分别记录在 [MMO](../Client/MMO/ProjectSettings/ProjectVersion.txt) 和 [MOBA](../Client/MOBA/ProjectSettings/ProjectVersion.txt)。
服务端运行时使用 .NET 10，共享工程和生成器使用 C# 9。生成器目标框架为 `netstandard2.0`。
首次打开 Unity 前先按[仓库说明](../README.md)建立源码链接。

## 构建与验证

以下命令均从仓库根目录执行。默认使用 Debug。C++ 构建需要 CMake、MSVC 和 Windows SDK，C# 构建需要 .NET 10 SDK。

### MOBA 战斗逻辑库

[共享源码](../Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle) 包含定点数、二维几何、确定性随机数、固定帧时钟、[战斗载荷编解码](Protocol/MobaBattleSerialization.md)和战斗实例。
统一使用 C# 9 和 .NET Standard 2.1 可用的标准类库。两端各自编译出一个 `Moba.Shared.Battle.dll`。

- 双端都编译完整的战斗模拟、录像读写、重复模拟校验和状态摘要。运行时由 `BattleEntitySimulationMode` 区分权威模拟、预测和代理。客户端预计算回放时使用 `Authority`。
- 共享战斗库用 `DE_DEBUG` 控制属性与动作探针、探针录制和回放、导航追踪。调试属性会改变快照布局，联机双方须使用一致的调试配置。
- [MOBA 服务端构建配置](../Server/MOBA/Directory.Build.props) 在 Debug 构建中定义 `DE_DEBUG`。Unity 侧在使用该宏的文件开头通过 `UNITY_EDITOR || DEVELOPMENT_BUILD` 定义它。C# 的 `#define` 仅在当前文件有效。
- Unity 通过同目录的 `Moba.Shared.Battle.asmdef` 编译，禁用引擎引用。`Moba.Client` 显式引用该程序集，无需复制插件。
- [服务端工程](../Server/MOBA/Moba.Shared.Battle/Moba.Shared.Battle.csproj) 递归引用同一目录下的 `.cs`，由 `Moba.Server` 通过项目引用构建。
  `Moba.Server` 还会嵌入仓库中的 [Lane.bytes](MobaNavigation.md)。已有烘焙产物时，无需打开 Unity 或生成客户端工程。
- Unity 通过程序集目录的 `csc.rsp` 启用整数溢出检查，服务端使用 `CheckForOverflowUnderflow`。需要环绕的运算显式使用 `unchecked`。

可单独编译服务端共享工程，双端完整编译命令见下文。

```powershell
dotnet build Server/MOBA/Moba.Shared.Battle/Moba.Shared.Battle.csproj -c Debug
```

接口约定见[定点数与二维几何](Foundation/SharedMathematics.md#fixed-point-encapsulation)、[随机数](Foundation/DeterministicRandom.md)和[逻辑帧时钟](Foundation/FixedTick.md)。

### C# 服务端

```powershell
dotnet build Server/Framework/DE.Server/DE.Server.csproj -c Debug
dotnet build Server/MMO/mmo-server.sln -c Debug
dotnet build Server/MOBA/moba-server.sln -c Debug
```

第一条命令只构建服务端框架及其依赖。两个 Demo 的解决方案各自包含所需框架工程，可直接构建。局部修改可先构建受影响的 `.csproj`。

### C++ 引擎

```powershell
cmd /d /c "call Server\Engine\build_engine.bat Debug <nul"
```

批处理末尾有 `pause`，自动执行时用 `<nul` 避免等待键盘输入。需要 Release 时将参数改为 `Release`。

Windows Debug 下，MMO 和 MOBA 共用的 [Asio 构建配置](../Server/Engine/3rd/CMakeLists.txt) 使用 `select`。
事件循环按最近的定时器到期时间设置网络等待上限，等待返回时检查已到期的定时器，避免依赖 IOCP 定时器线程单独唤醒。
Windows Release 仍使用 IOCP。切换构建配置后需重新编译并重启节点。

### Unity 与生成器

Unity 刷新资源并重新生成 IDE 工程后，可以使用以下命令检查对应客户端的 C# 编译。

```powershell
dotnet build Client/MMO/MMO.sln -c Debug
dotnet build Client/MOBA/MOBA.sln -c Debug
```

- 修改生成器时更新目标工程 `Assets/Plugins` 中对应的分析器 DLL，保留现有 `.meta` 配置。MMO 和 MOBA 的插件独立维护。
- 修改 DataTableSG 或升级 ExcelDataReader 后，可执行以下同步脚本。

```powershell
./Server/Framework/sync_data_plugins.ps1 -Project MMO -Configuration Debug
```

通过 `-Project MMO` 或 `-Project MOBA` 选择一个工程。脚本只同步 `DE.Share.DataTableSG.dll` 和 `ExcelDataReader.dll`，其他生成器需单独同步。
不要手改生成的 C# 文件或 Unity 自动生成的工程文件。

[战斗属性生成器](../Server/MOBA/Moba.BattlePropertySG) 由 MOBA 服务端工程以 Analyzer 引用。修改生成器后先编译并更新 Unity 插件，再刷新 MOBA 工程。
同一插件中的 [BattleTagGenerator](../Server/MOBA/Moba.BattlePropertySG/BattleTagGenerator.cs) 通过 Unity 的 `csc.rsp` 和服务端的 `AdditionalFiles` 读取同一份[标签词典](../Data/MOBA/Json/BattleTags.json)。[词典校验代码](../Client/MOBA/Assets/Moba/Editor/BattleTagDictionary.cs) 由生成器和编辑器共用，改动后也需更新插件。仅修改词典时重新编译客户端和服务端即可。

仅修改战斗属性声明时，双端各自从共享源码生成快照，无需复制插件。协议或布局变化时同步更新[开局示例](Protocol/MobaBattleSerialization.md#开局数据)。

```powershell
dotnet build Server/MOBA/Moba.BattlePropertySG/Moba.BattlePropertySG.csproj -c Debug
Copy-Item Server/MOBA/Moba.BattlePropertySG/bin/Debug/netstandard2.0/Moba.BattlePropertySG.dll Client/MOBA/Assets/Plugins/ -Force
```

仓库保留 `DE.Share.Tests`、Unity EditMode 的 `Demo.Client.Tests.GameplayRegistrationTests` 和引擎冒烟测试。
`Server/Engine/build_test.bat` 会构建 `engine_smoke_tests` 并运行 CTest，当前编译检查不执行该脚本。

## 配置表与运行时

- `Data/MMO/Excel` 和 `Data/MOBA/Excel` 存放双端配置表。加载与缓存机制属于 `DE.Share.DataFramework`，框架与 Demo 的行定义分别放在各自数据工程中。
- 数据工程可依赖 DataFramework，不依赖实体或业务逻辑层。共享代码需兼容 Unity，不引入服务端专用 API 或 Unity 引擎依赖。
- `DataRuntime` 按单线程使用。后台预热必须完成后再访问数据或关闭运行时，每张表的 Provider 由工厂独立创建。
- ExcelDataReader 3.8.0 在构造读取配置时就会请求 Windows-1252 编码。两个客户端各自的 `Assets/Plugins` 保留 Unity 2022.3.62f3c1
  的 `Editor/Data/MonoBleedingEdge/lib/mono/unityaot-linux` 中的 `I18N.dll` 和 `I18N.West.dll`，仅供 Player 使用。
  [link.xml](../Client/Shared/DEFramework/Scripts/DE.Share.DataFramework/link.xml) 保留反射加载的编码实现。升级 Unity 时需同时核对这两个库。

配置行和插件更新见[数据表接入](Data/DataProjects.md)。加载策略、缓存和关闭顺序见[数据框架](Data/DataFrameworkDesign.md)。

## 集群配置与数据库

- 两个 Demo 各自的 `Config/local-dev.json` 是本地集群配置，包含节点、日志、KCP、托管程序集、预加载程序集、数据目录和 MongoDB 设置。
  `login` 为单例对象。Gate 的 `clientNetwork.publicEndpoint` 定义返回客户端的公开 KCP 端点，替代旧的 Gate `authNetwork`。
  根节点 `clientAdmission` 默认 reservationTtlMs=15000、loginTimeoutMs=10000、maxPendingPerGate=10000。
- 根节点 `architecture` 为必填字符串。[MMO 配置](../Server/MMO/Config/local-dev.json) 使用 `"MMO"`，[MOBA 配置](../Server/MOBA/Config/local-dev.json) 使用 `"MOBA"`。
  自定义配置也要显式填写。缺失、未知名称或数字值会导致托管运行时初始化失败。启动日志输出解析后的架构。
  同一集群所有节点使用相同配置。[架构选择](ServerArchitecture.md#集群启动顺序)控制常驻空间规划与登录行为，业务程序集和数据目录仍由原字段指定。
- 配置中的托管 DLL 和 `dataRoot` 相对路径以配置文件所在目录为基准。默认托管 DLL 指向 Debug/net10.0 输出。
- `database.enabled` 默认 `true`，仅 Login 和 Game 的托管运行时启动时连接并检查 MongoDB，GM / Gate 不创建数据库服务。
  可用 `DEGF_MONGODB_URI` 覆盖连接字符串。
  本地配置暂设为 `false`，用于无 DB 联调。跳过数据库参数校验、初始化和账号存在性查询，仍保留账号、密码非空检查与 Gate 路由校验。
  关闭时 `DatabaseService` 为 null，Login / Game 启动日志明确提示无 DB 开发模式。不能验证数据库读写或账号存在性，恢复 DB 时将其设回 `true`。

### 启停与日志

在相应的 `Server/MMO/Scripts` 或 `Server/MOBA/Scripts` 下使用 `start_server_cluster.py` 和 `kill_server_cluster.py`，也可使用同名批处理。
默认加载同一 Demo 的配置和公共 Debug 引擎。自定义 `--config` 和 `--exe` 时，停止命令也传入相同路径。停止脚本会强制结束匹配的节点。
Windows 启动脚本为每个节点创建独立控制台，按 GM、Login、Gate、Game 的顺序在主屏工作区排成两行三列。
窗口标题由启动脚本统一设置，保留 `DEGF-MMO-` 或 `DEGF-MOBA-` 前缀，供窗口排列和关闭时识别所属 Demo。
DEServer 运行时关闭当前控制台的快速编辑，避免鼠标选中文字时同步日志阻塞节点主线程。
如果旧版节点的控制台已进入选中状态，按 Esc 取消选区。已超时的登录需要重新发起。
`logging.rootDir` 和 `performance.outputDir` 的相对路径均以所加载的配置文件所在目录为基准。默认配置将日志和性能记录分别写入各自 Demo 的 `Scripts/logs` 和 `Scripts/performance`。例如，加载 `Server/MOBA/Config/local-dev.json` 时，`../Scripts/logs` 指向 `Server/MOBA/Scripts/logs`。启动命令和 Dashboard 地址见[项目首页](../README.md)。

## 编码规范

1. 左花括号另起一行。
2. 目录名和文件名禁止中文。
3. 类名和函数名采用大写驼峰，修改已有类型时保持周边命名风格。
4. 单行最大长度为 160 个字符。
5. Entity 和 Component 的 `PreInitialize`、`Initialize`、`PostInitialize`、`PreUnInitialize`、`UnInitialize`、`PostUnInitialize` 六个核心生命周期函数必须放在类型主文件中。
   不能放在功能拆分的 partial 文件中。功能逻辑可按现有目录结构拆分。
6. 初始化和清理遵循依赖顺序。先清理实体和节点，再关闭数据服务，最后注销程序集解析与异常处理、重置身份信息。
7. 异常只在操作入口、异步回调和跨语言边界统一记录 Error 并返回失败，不聚合、包装重抛或用默认成功结果掩盖错误。
   底层失败直接传递到所属操作边界。需要返回失败的接口由调用方检查后中止，不把日志后返回当作初始化、入场或落库成功。
   参数、协议和状态约束在负责其输入的入口检查一次。删除内部重复检查，不删除会话隔离、重入控制和资源所有权检查。

生命周期方法要注释职责，派生类调用对应的 base 方法，清理须兼容部分初始化。完整顺序见[服务端架构](ServerArchitecture.md)。
