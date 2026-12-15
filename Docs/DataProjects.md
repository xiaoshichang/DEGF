# 数据配置工程

## 源码和依赖

Unity 侧共享代码位于 `Client/Demo/Assets/DEFramework/Scripts`。服务端 `Server/Framework` 中的同名工程链接这些源文件。

| 程序集 | 职责 |
| --- | --- |
| DE.Share.DataFramework | 表描述、Provider、加载、缓存和 DataRuntime |
| DE.Share.Data | 引用 DataFramework，定义 SpaceDataRow 与 NpcDataRow |
| DE.Share.DataTableSG | 在编译期生成强类型表和行读取代码 |

数据工程不依赖实体或项目逻辑。使用共享表的 Unity 程序集需要在 asmdef 中显式声明引用。
`Assets/csc.rsp` 定义 `DE_CLIENT`，服务端通过 `Directory.Build.props` 定义 `DE_SERVER`。
项目扩展表可使用独立的共享数据程序集，由项目业务引用。

## 框架表

- `SpaceData.xlsx` 保留一个默认逻辑空间，Id 为 1，PersistentCount 为 1，MaxPlayers 为 0（不限人数）。ScenePrefabPath 留空。
- `NpcData.xlsx` 保留表头。使用该表的项目自行配置 NPC。

## 读取配置表

例如从仓库根目录运行：

```csharp
using System.IO;
using DE.Share.Data;
using DE.Share.DataFramework;
using DE.Share.DataFramework.DataProvider;

// 启动时初始化一次。
DataRuntime.Initialize(() => new ExcelDataProvider());
DataRuntime.SetRootDirectory(Path.GetFullPath("Data/Excel"));

// 其他位置直接通过静态入口获取。
SpaceDataTable spaces = DataRuntime.GetTable<SpaceDataTable>();
DataTableKey key = DataTableKey.FromInt32(1);
SpaceDataRow row = spaces.GetRow(key);
```

Initialize 接收 Provider 工厂，每次调用必须返回新实例；每张表独立持有并释放自己的 Provider。Excel 文件在首次读取时打开，后续缓存未命中通过 Reset 复用同一 Reader 和文件句柄，直到加载失败或 Shutdown 时关闭。IDataTableReader 不再负责 Dispose，释放入口统一为 IDataProvider.Dispose。Shutdown 会尝试释放全部表，完成清理后再报告释放异常。

仓库的 `Data/Excel/SpaceData.xlsx` 是可直接读取的示例，工作表名为 `SpaceData`。默认资源名和 Sheet 名均为 attribute 的表名；可以用 `[DataTable("SpaceData", Source = "World/SpaceData", Sheet = "SpaceData")]` 指定映射。Source 不含扩展名。第 1 行是列名，第 2 行开始是数据，列名默认匹配属性名，也可以用 `[DataColumn("DisplayName")]` 覆盖映射。

SpaceData 的 Id 对应 SpaceNo。业务可在 ScenePrefabPath 中填写相对于 Unity Assets 的 Prefab 路径，服务端不加载 Unity 资源。

`DataRuntime` 是静态类，当前按单线程使用，不包含锁或多线程同步。启动时只需 Initialize 和设置根目录，各处直接调用 GetTable。无需逐表注册，SG 不再生成 Register 方法。首次 GetTable 自动创建表句柄；Full 同时加载所有行，Row 在 GetRow 未命中时加载对应批次，后续 GetTable 复用句柄。重复初始化会报错；应用结束时调用 `DataRuntime.Shutdown()` 清理 Provider、根目录和已加载表。Shutdown 可以重复调用，之后允许重新初始化；旧句柄仍可读取已缓存行和已知 Count，但不能再从数据源加载；重新初始化后需要重新 GetTable。

数据加载同步执行，行缓存遵循 Row attribute 策略。每次初始化后，根目录只能成功设置一次；再次调用 SetRootDirectory 会报错，即使传入相同目录或尚未加载数据。根目录设置失败时仍可重试。需要另一套目录或 Provider 时，先 Shutdown，再重新 Initialize 和设置根目录。加载期间不允许 Shutdown。缺失键时 GetRow 抛出含表名和主键的 KeyNotFoundException。任一批次或 Count 扫描失败时记录整张表的失败状态，不发布失败批次；后续 GetTable、GetRow 和 Count（包括此前已缓存行）直接重新抛出原错误，不再访问数据源，即使文件已修正也不重试。Shutdown 会清除失败状态，重新初始化后才能再次加载。

当前支持 xlsx 的基础数值、bool、string、enum 和可空值类型。非空整数不能缺失或溢出；超过 15 位的整数以文本保存。额外具名列忽略；空 Id 不会因其他列被忽略而跳过。公式只读取已保存结果，不执行计算。二进制 Provider 留作后续扩展。

## Row 策略与预热

`NpcDataRow` 使用 Row 和 Lru，最多缓存 3 行。

- 加载：`Full` 全量（默认）、`Row` 逐行。
- 缓存：`KeepAlive` 不卸载（默认）、`Lru` 每张表按最近访问顺序淘汰行。
- `CacheCapacity` 默认 1024，是 Lru 缓存行数上限；缓存容量必须为正数，非法策略由 SG 报 DSG010。

`Count` 始终是表的总行数，首次读取可能扫描主键。Excel 仍需顺序扫描，但仅构建目标批次的 DataRow；缓存容量不限制读取批次的临时内存。Full + Lru 未命中会重新全量读取。淘汰仅释放缓存引用，已取到的行对象仍有效。

`SpaceDataRow` 已显式声明 Full + KeepAlive，可由调用方预热：

```csharp
// Initialize 和 SetRootDirectory 之后，同步预热。
SpaceDataTable spaces = DataRuntime.Prewarm<SpaceDataTable>();

// 或在异步初始化方法中调用，同一个预热接口由用户选择调度方式。
SpaceDataTable warmed = await System.Threading.Tasks.Task.Run(
    () => DataRuntime.Prewarm<SpaceDataTable>());
```

预热只允许 Full + KeepAlive；重复调用复用表，错误不会自动重试。运行时仍不提供并发访问保证：后台预热期间不能调用其他数据入口，必须等待 await 完成后再读取或 Shutdown；多表在一个任务中顺序预热。集群 `_InitDataRuntime()` 仍只配置 Provider 工厂和根目录，预热时机由用户决定。

## 集群启动配置

集群 JSON 顶层通过 `dataRoot` 指定数据目录。`Server/Config/local-dev.json` 已配置：

```json
"dataRoot": "../../Data/Excel"
```

相对路径以集群配置文件所在目录为基准，也支持绝对路径。该字段必填，目录必须存在；ManagedClusterConfig.Load 将它规范化为绝对路径。现有启动脚本和 native bridge 已传递配置文件路径，无需再增加命令行参数。

ManagedRuntimeState 的 `_InitDataRuntime()` 使用该路径配置 ExcelDataProvider 工厂并设置 DataRuntime 根目录，随后框架逻辑可直接调用 `DataRuntime.GetTable<SpaceDataTable>()`。框架表和项目自定义表都在首次访问时按策略自动加载，无需在启动代码中维护表清单。各节点进程拥有自己的静态 DataRuntime；节点退出或初始化失败时，清理本次启动创建的数据运行时状态。

## 构建与 Unity 接入

声明 DataRow 的服务端数据项目需要显式引用生成器。DE.Share.Data 已接入。

```xml
<ProjectReference Include="..\DE.Share.DataTableSG\DE.Share.DataTableSG.csproj"
                  OutputItemType="Analyzer"
                  ReferenceOutputAssembly="false" />
```

Unity 的 Plugins 目录包含匹配版本的 `DE.Share.DataTableSG.dll` 与 `ExcelDataReader.dll`。前者标记 RoslynAnalyzer 并禁用运行时平台加载；后者由 DE.Share.DataFramework.asmdef 显式引用。ExcelDataReader 的许可证随 DLL 一同保存。服务端在打开 xlsx 前注册代码页支持，因为该库的配置构造函数会查询代码页 1252。

修改生成器或升级 ExcelDataReader 后，在仓库根目录执行：

```powershell
./Server/Framework/sync_data_plugins.ps1 -Configuration Debug
dotnet build Server/Framework/Framework.sln
```

同步脚本从还原结果定位包目录，复制 netstandard2.0 的 Excel DLL，并保留已有 Unity meta。不要修改 Unity 自动生成的 csproj 或把生成的 C# 文件写回 Assets。
