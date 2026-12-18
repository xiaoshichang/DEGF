# 客户端 KCP 弱网模拟

MMO 和 MOBA 共用同一套 `net.debug` 指令。只在 Unity 编辑器和 Development Build 中编译，默认关闭。登录建立 KCP 连接后，按反引号打开 GM 控制台，输入 `search net.debug.` 查看命令。每次输入一条。

用 `net.debug.stats on` 打开[网络链路统计](NetworkStatistics.md)，查看实际 UDP 流量、两端 KCP 排队和重传。与 `net.debug.status` 的模拟器统计分开读取。

## 快速使用

以下示例给当前客户端的上行额外增加 20 ms，下行额外增加 50 ms 和 0～30 ms 抖动。最后一次性暂扣下行 300 ms。

```text
net.debug.reset
net.debug.seed 12345
net.debug.delay 20 50
net.debug.jitter 0 30
net.debug.enable on
net.debug.status
net.debug.hold down 300
```

结束后执行 `net.debug.reset`。同一连接内切换房间或重开战斗不会清除设置。断开连接后队列随会话销毁，下一条连接以默认参数启动。第二个客户端要独立配置。

## 命令与单位

双参数顺序固定为**上行、下行**。上行指客户端发往 Gate，下行指 Gate 返回客户端。时间用毫秒，丢包率用百分数。命令在网络线程下一轮应用，收到排队提示后可用 `net.debug.status` 查看已生效的值。

| 命令示例 | 行为 |
| --- | --- |
| `net.debug.enable on` | 使用已设置的参数。单改 delay、jitter、loss 或 seed 不会自动开启模拟 |
| `net.debug.enable off` | 取消临时事件，按原顺序立即交付尚在队列内的数据，保留参数和计数 |
| `net.debug.delay 50 50` | 各方向固定增加 50 ms，可取 0～2000。预期在原有应用层 RTT 上增加约 100 ms |
| `net.debug.jitter 10 20` | 各包独立抽取附加延迟，分别为 0～10、0～20 ms。可配置上限为 1000 ms，取整数且含两端 |
| `net.debug.loss 0.1 2` | 分别按 0.1% 和 2% 概率丢弃 UDP 数据报，允许 0～100，支持小数 |
| `net.debug.seed 12345` | 用一个 int 重置两条独立的随机序列，默认种子 1。不修改已排队数据 |
| `net.debug.profile poor` | 启用模拟并覆盖双向持续参数。保留种子、统计、已排队数据和未结束的临时事件 |
| `net.debug.hold down 300` | 暂扣下行 300 ms，期间继续收包。恢复后按顺序交付已到期的数据，其余等待原定时刻 |
| `net.debug.blackout both 500` | 双向断流 500 ms。直接丢弃新数据和期间到期的排队数据，随后由 KCP 自行重传 |
| `net.debug.status` | 报告开关、种子、双向参数、事件剩余时间、处理与队列统计。已注册校时系统时还会显示校时进度 |
| `net.debug.reset` | 关闭模拟，释放暂存数据，恢复默认种子、零延迟、零抖动、零丢包并清空模拟器计数 |

`hold` 和 `blackout` 都要求方向为 `up`、`down` 或 `both`，时长为正整数毫秒。它们会自动开启模拟。每个方向同一时间只保留一个事件，新事件替换该方向的旧事件。到期后继续按持续参数运行。长时间断流可能导致真实连接超时。

| 预设 | 单向固定延迟 | 单向额外抖动 | 每方向丢包率 |
| --- | ---: | ---: | ---: |
| `good` | 10 ms | 0～5 ms | 0% |
| `normal` | 30 ms | 0～10 ms | 0.1% |
| `poor` | 60 ms | 0～30 ms | 1% |
| `extreme` | 100 ms | 0～60 ms | 5% |

## 弱网下检查校时

`net.debug.status` 的 `Clock` 行按顺序显示最近一次请求尝试 `req`、最近收到的响应 `reply` 和最近通过校验的响应 `valid`。三者都是请求序号，初始为 0。`pending` 表示有请求在途，`idle` 表示当前没有在途请求。`age` 是最近一次有效采样距今的毫秒数，当前没有样本时显示 `--`。登录或本人快照尚未完成时显示 `waiting for world`。

隔几秒比较两次结果。若只有 `req` 持续增长，先检查校时 RPC 有没有返回。若 `reply` 在变而 `valid` 停滞，检查回包是否匹配当前请求、是否超时以及时间戳顺序。一个在途请求造成的短暂差距很正常。模拟器的包计数包含 KCP 确认和重传，不能代替校时响应序号。

## 数据报如何流动

```text
上行    KCP 输出 → 上行模拟队列 → UDP Socket → Gate
下行    Gate → UDP Socket → 下行模拟队列 → KCP Input
```

[连接工作线程](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/KcpSession.cs)负责两向交付。延迟期间仍执行 KCP 更新。模拟覆盖校时、心跳、业务负载、传输 ACK 和重传。不会干预 HTTP、Gate 到 Game 的内部通道，或在已解码的 RPC 中删除差异快照。

[单向队列](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/Simulation/NetworkSimulationQueue.cs)先判断断流，再判随机丢包，最后计算延迟。每包计划时间取 `max(当前单调时间 + 固定延迟 + 随机附加延迟, 队尾计划时间)`。后包可以追上先包并在同一轮释放，不能超过先包。调整参数只影响后续数据。降低延迟后，队首旧包仍可能让新包等待。要立即结束等待可关闭模拟。

模拟器只为延迟交付的数据复制和租用数组，直接放行不复制。每方向最多暂存 4096 个数据报和 4 MiB 有效载荷，任一限制触发即丢弃新包。断开时回收缓冲区，不再交付旧包。固定种子只能复现相同输入序列下的随机抽取，实际调度、重传和数据报数量可能变化。

## 状态读数

| 字段 | 含义 |
| --- | --- |
| `Packets` | 模拟开启后经过该方向的数据报数，包含被丢弃的数据报 |
| `random drops` / `blackout drops` | 随机丢弃和断流丢弃，分别累计。断流优先，不重复计入随机丢弃 |
| `queued` | 当前暂存的数据报数量和有效字节数。暂扣结束后应逐渐回落 |
| `overflow` | 因队列容量不足而丢弃的新包数。非零时需要单独说明，不能归因于配置的随机丢包 |
| `hold` / `blackout` | 对应临时事件剩余毫秒数，0 表示没有该事件 |

[模拟器](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/Simulation/NetworkSimulator.cs)在网络线程应用命令并发布状态副本，启用时约每 50 ms 刷新。业务层通过 `NetworkModule.Instance.SimulationStatus` 读取。[GM 入口](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/Simulation/NetworkDebugCommands.cs)只向当前连接投递命令。统计不包含 KCP 内部重传次数，也不区分被丢弃数据报的业务类型。
