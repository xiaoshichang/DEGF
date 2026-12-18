# DEGF

在 `main` 上维护 MMO 和 MOBA 两个 Demo。MMO 保留原有角色、地图、登录、移动和玩法。
[MOBA](Docs/MobaDemo.md) 已接入登录大厅、5v5 自定义房间、聊天、选角就绪和开局 AI 补位。开局后可在[单路地图](Docs/MobaNavigation.md)用左侧摇杆移动，松手停止。客户端预测本人移动，服务器按方向和地形推进并同步十名英雄的状态。

| 模块 | MMO | MOBA |
| --- | --- | --- |
| Unity 工程 | [Client/MMO](Client/MMO) | [Client/MOBA](Client/MOBA) |
| 客户端业务 | `Assets/Demo/Scripts` | `Assets/Moba/Scripts` |
| 服务端解决方案 | [mmo-server.sln](Server/MMO/mmo-server.sln) | [moba-server.sln](Server/MOBA/moba-server.sln) |
| 服务端业务程序集 | `Demo.Server` | `Moba.Server` |
| 双端配置表 | [Data/MMO/Excel](Data/MMO/Excel) | [Data/MOBA/Excel](Data/MOBA/Excel) |
| 本地集群 | [MMO 配置](Server/MMO/Config/local-dev.json) | [MOBA 配置](Server/MOBA/Config/local-dev.json) |
| 登录 HTTP 端口 | 4100 | 14100 |
| 性能监控 | [MMO Dashboard](http://127.0.0.1:5101/performance/dashboard) | [MOBA Dashboard](http://127.0.0.1:15101/performance/dashboard) |

## 首次打开客户端

从仓库根目录执行以下命令。需要 Python 3.8 或更高版本。

```powershell
python Client/setup_links.py
```

用 Unity Hub 分别添加 `Client/MMO` 和 `Client/MOBA`，使用 Unity `2022.3.62f3c1` 打开各自的 `Assets/Scenes/Runtime.unity`。
旧工程 `Client/Demo` 已迁到 `Client/MMO`。首次导入需等待 Package Manager 解析依赖。

两个工程只共享 DEGF 自有源码。`Assets/DEFramework/Scripts` 链接到 [Client/Shared/DEFramework/Scripts](Client/Shared/DEFramework/Scripts)。
从旧版升级时，关闭 Unity 并重新运行上面的命令，脚本会移除指向旧公共插件目录的联接。

脚本优先建立相对目录符号链接。Windows 缺少符号链接权限时使用目录联接（Junction）。链接仅在本地创建。
可重复执行，也可传入 `MMO` 或 `MOBA` 只处理一个工程。脚本遇到目标不同的已有目录会停止，避免覆盖文件。
如果移动仓库导致联接失效，先确认它是旧联接，仅移除联接本身，再运行脚本。

两个项目各自管理 `Assets/Plugins`、场景、角色、材质、UI、输入、Packages、ProjectSettings 和资源包。
各自的插件目录包含生成器 DLL、ExcelDataReader、Kcp2k 源码和 ParrelSync 设置。更新数据插件时指定[目标工程](Docs/Data/DataProjects.md#构建与-unity-接入)。
MOBA 双端分别编译 [Moba.Shared.Battle](Client/MOBA/Assets/Moba/Scripts/Moba.Shared.Battle) 中的同一份源码，详见[构建说明](Docs/Infrastructure.md#moba-战斗逻辑库)。
服务端构建不依赖本地 Unity 链接。MMO 沿用 `Demo.*` 程序集名和资源路径。

## 构建服务器

需要 .NET 10 SDK、CMake、MSVC 和 Windows SDK。从仓库根目录构建公共引擎和需要的 Demo。

```powershell
cmd /d /c "call Server\Engine\build_engine.bat Debug <nul"
dotnet build Server/MMO/mmo-server.sln -c Debug
dotnet build Server/MOBA/moba-server.sln -c Debug
```

两套解决方案都引用 `Server/Framework`，互不依赖。单独编译框架可使用 `dotnet build Server/Framework/DE.Server/DE.Server.csproj -c Debug`。
默认集群配置使用 Debug 输出。切换构建配置时同步调整托管程序集路径和引擎路径。

## 启停集群

各 Demo 的 `Scripts` 目录提供 Python 和 Windows 批处理入口。以下命令分别控制两套集群。

```powershell
python Server/MMO/Scripts/start_server_cluster.py
python Server/MOBA/Scripts/start_server_cluster.py

python Server/MMO/Scripts/kill_server_cluster.py
python Server/MOBA/Scripts/kill_server_cluster.py
```

默认端口互不重叠。各自的日志和性能记录写入本 Demo 的 `Scripts/logs` 和 `Scripts/performance`。
启动和停止均支持 `--config`、`--exe`。使用自定义路径时，停止命令传入相同参数。停止脚本按程序与配置路径匹配并强制结束节点。
默认配置关闭数据库。启用时两套配置使用不同数据库名。

完整目录见[文档索引](Docs/README.md)。常用入口包括[启动注册](Docs/Client/ClientStartup.md)、[配置表接入](Docs/Data/DataProjects.md)和 [MMO 物理层](Docs/Client/ClientLayers.md)。
