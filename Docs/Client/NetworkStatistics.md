# 网络链路统计与读图指南

在 Unity 编辑器或 Development Build 中登录 MMO 或 MOBA，按反引号打开 GM 控制台。输入 `net.debug.stats on`，收起控制台即可查看 **NETWORK LINK**。用 `net.debug.stats off` 关闭。无需进入 Space 或开始战斗。

- 面板挂在 `DebugInfoLayer`，使用全屏半透明黑底，鼠标可以点穿。打开 [MOBA 战斗面板](../MobaNetworkPanel.md) 会替换链路面板，反向切换同理。关闭当前页不恢复上一页。
- 本地与 Gate 各自从连接创建时开始累计。关闭面板停止查询并释放曲线，切换房间和开新局保留连接统计。断开连接自动关页，重连从零开始。
- 用 `net.debug.profile poor` 引入额外时延、抖动和丢包，用 `net.debug.status` 查看模拟丢弃计数。结束模拟用 `net.debug.reset`。模拟器与链路统计分别维护计数，详见[模拟器说明](NetworkSimulation.md)。

## 先判断数据是否新鲜

客户端网络线程约每 100 ms 发布一次本地快照，主线程补充完整接收消息统计。Gate 在自身网络事件循环中采样。打开页面后客户端约每秒查询一次当前连接，Gate 直接回复。查询和回复会经过同一条 KCP 连接，拥塞时也会排队。

| 读数 | 含义与判断 |
| --- | --- |
| `GATE WAITING` / `NO REPLY` | 尚无有效回复。打开 3 秒后仍无回复，检查会话、Gate 版本及 `env.environment` 是否为 `dev`。本地数据仍然可读 |
| `Seq` | 最近有效回复对应的查询序号。递增表示回复在抵达。跳号可能来自限频或过期，无法据此计算 UDP 丢包率 |
| `Stats RTT` | 查询发起到主线程解析回复的往返耗时。含双向排队和重传，不经过 Game |
| `Age` | 距上次解析有效回复的时间。约一秒一轮的锯齿正常。刚收到旧回复时 Age 很小，仍要看 Stats RTT |
| `GATE LIVE` / `STALE` | 收到过回复后，Age 或 Stats RTT 达到 3000 ms 即视为过期。远端曲线断开、数值隐藏，等新鲜回复后恢复。这里的 LIVE 只描述统计回复，与战斗是否已校时无关 |

曲线横轴保留最近 12 秒，每格 3 秒，纵轴按各图可见数据独立扩展。青、橙、蓝、粉依次对应图例。图表约 10 Hz 刷新，Gate 读数在两次回复之间保持，阶梯变化正常。横坐标使用客户端读到数据的时间，不能把两条线的水平距离当作单向时延。缺失值显示 `--`，采样间隔超过 250 ms 时断线。

## 区分三种统计单位

| 单位 | 计数位置 | 包含内容 |
| --- | --- | --- |
| UDP 数据报 | Socket 实际收发 | UDP 载荷，包括 KCP 头、ACK、重传及探测，不计 IP 和 UDP 头。客户端上行在模拟器之后统计，下行在模拟器之前统计 |
| KCP 数据段 | KCP 发送与接收队列 | 一个大消息可能拆为多个段，一个 UDP 数据报也可能装入多个段。首次发送和重传只统计 PUSH |
| CS 消息 | 完整客户端协议帧 | 含 24 字节框架头和载荷。发送按提交给 KCP 的完整帧计，接收按重组后的完整帧计。心跳、RPC 和统计查询也会占用流量 |

每个方向独立结算约 1 秒的非重叠周期，按实际经过时间换算每秒速率。客户端主线程、网络线程和 Gate 的周期边界可能错开。首次周期结束前速率留空。关闭再开不会清除历史累计量。

顶部四行的 TX 是对应端发出，RX 是对应端收到。上行配对看 Client TX 和 Gate RX，下行配对看 Gate TX 和 Client RX。`UDP avg / max` 为周期内数据报平均和最大字节数，`KiB total` 为连接累计量，1 KiB = 1024 B。`CS` 依次显示完整消息频率、流量、平均和最大字节数。空周期的数量、流量、大小记 0。

## 八张图

| 图表 | 各曲线含义 | 上升、下降如何读 |
| --- | --- | --- |
| RTT / ms | App 复用已同步的 [NetworkClock](../Foundation/NetworkTime.md)，包含 Avatar RPC 经 Gate 到 Game 的往返并扣除 Game 回调内的处理间隔。Client、Gate 是各自 KCP 的平滑 RTT | 同涨先看网络路径。App 单独升高再查发送等待、主线程和内部转发。没有注册校时系统或正在校时时 App 留空。某端没有新数据段得到确认时，旧的 KCP 估计可能保持不变 |
| KCP TIMERS / ms | C 和 G 分别为 Client 和 Gate。Var 是 KCP 的 RTT 偏差估计，RTO 是重传超时基准 | Var 上升表示往返样本不稳定，RTO 增大可能拉长丢包后的等待。恢复后随样本逐渐回落。Var 与战斗页的 Jitter 使用不同算法 |
| UDP / KiB/s | Up、Down 为客户端发、收，Gate TX、RX 为 Gate 发、收 | 结合 CS 流量判断增长来自业务还是协议开销。暂扣释放会产生短时峰值。不要用两端同一秒的差值推算丢包 |
| UDP / packets/s | 同一组方向的数据报频率 | 频率涨而流量平稳，多为平均包变小。频率降而大小涨，可能有更多段合包。配合重传与队列判断 |
| CLIENT SEND / seg | 青线 Queue 为客户端等待首次发送的段数，橙线 Flight 为已发待确认的段数。顶部 Limit 显示有效发送窗口 | Flight 随 RTT 或发送量增长。Queue 和等待时间持续增长，说明上行交付跟不上提交。Limit 下降要对照 remote 与 cwnd |
| GATE SEND / seg | 与上图相同，方向为 Gate 发往当前客户端 | 重点检查逐帧快照在下行是否排队。Queue 回落代表积压在消化。战斗页 Backlog 只看已到客户端的快照，两者可以完全不同 |
| RETRANSMIT / % | 各端本周期的 (快速重传 + 超时重传) / (首次发送 + 快速重传 + 超时重传) × 100% | 上升说明重复发送占比增加，原因也可能是 ACK 延迟或乱序。无 PUSH 时留空。只有 ACK 的周期没有有效分母 |
| QUEUE DELAY / ms | Client、Gate 是最早等待首次发送的段的年龄，按各自 KCP 更新时间估算。Dispatch TX、RX 为客户端主线程与网络线程之间的等待 | 前两条增长表示数据尚未首次发出。后两条取本次发布间隔内已派发最大等待与当前队首年龄的较大值。TX 高检查网络线程，RX 高检查 Unity 主线程。队列清空后应回落 |

### 发送图的刻度与预警

两张发送图各自按最近 12 秒可见的 Queue 和 Flight 峰值缩放。纵轴从 0 开始，最小范围为 0～4 段，上限向上取到 4 的倍数，让每格都是整数段。Limit 仅在顶部显示，不画线，也不参与缩放。例如 Gate 的 Limit 为 128，最近峰值为 6 段时，纵轴显示 0、2、4、6、8。峰值移出时间窗口后，纵轴随剩余数据收缩。

| 顶部颜色 | 触发条件 | 如何解读 |
| --- | --- | --- |
| Limit 由灰白变橙 | Flight 达到有效窗口的 80%，或 Limit 为 0 | 可用空间较少，或当前窗口已关闭。结合 Queue、remote 和 cwnd 判断，短时接近上限不一定有积压 |
| Queue 由青变红 | 队列非空且最早等待首次发送的段已等待至少 1000 ms | 对照 QUEUE DELAY 的同端曲线。依据采样时的队首年龄判断，Gate 回复之间的显示时间不计入等待 |

预警只改变顶部读数颜色，曲线保持原色。条件解除后恢复常色。Gate 数据缺失或过期时，三个读数均显示 `--`，清除预警并断开曲线。这些提示不改变 KCP 的窗口或发送行为。

## 底部详细读数

- `Wnd send / recv / remote / cwnd` 分别为本端发送窗口、本端接收窗口、对端通告的剩余接收窗口、动态拥塞窗口，单位都是段。`OFF` 表示动态拥塞窗口不参与限流。Limit 取 send、remote 以及启用时的 cwnd 的最小值。窗口上限不等于可用带宽，remote 接近 0 时应检查对端消费。
- `TX pending` 是 Queue 与 Flight 之和。`peak queue / flight` 为最近周期内各自观测峰值，两项峰值可能处于不同时刻。短时突发可使峰值升高，当前值和等待时间同时回落通常说明已恢复。
- `RX buffer / ready` 是等待补齐序号或等待转入接收队列的段数，以及已可供读取的段数。`peak` 是对应周期峰值。buffer 增长常见于缺段，ready 长时间不降应检查 KCP 读取逻辑。
- `PUSH first / fast / timeout` 是当前连接的首次发送、快速重传和超时重传累计段数。比较增量。KCP 原有的全局 xmit 只累计超时重传，两端在三个发送分支分别计数。
- `Dispatch TX / RX` 分别是等待网络线程处理的完整发送消息数和等待主线程派发的接收块数。接收块仍需按框架头重组，不能与完整消息数量等同。

## 如何定位一次 RTT 持续攀升

1. 观察 Gate 回复的新鲜度，先记一次正常网络的基线。开启弱网后同时比较 App、Client、Gate 与 Stats RTT。它们有不同的采样和平滑方式，直接相减不能得到准确的 Game 耗时。
2. 如果 Gate Queue、Gate 发送等待和 Stats RTT 一起增长，检查 Flight、Limit 和重传。按每秒 30 份快照、每份一个段、RTT 180 ms 估算，仅快照就要约 6 个在途段。窗口持续不足时允许的发送量会跟不上出帧速度。
3. 如果 KCP 和 Gate 查询稳定而 App 上升，先看 Dispatch。若它也稳定，再排查 Gate 到 Game 的转发与 Game 排队。当前面板没有直接测量内部 TCP 或战斗帧耗时。
4. 用 `battle.debug.net on` 查看 MOBA 业务载荷、确认进度与校时状态。切换页面会停止链路查询。战斗页的 Input 和 Snapshot 仅统计战斗二进制载荷，不含 RPC、CS 头和重传。

## 实现和协议

[客户端采样](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/Statistics/NetworkStatistics.cs)由 KCP 工作线程维护值快照，主线程通过 `NetworkModule.LocalStatistics` 读取。访问 `RemoteStatistics` 时先检查 `HasFreshRemoteStatistics`。[查询解码](../../Client/Shared/DEFramework/Scripts/DE.Client.Foundation/Network/Statistics/NetworkStatsQuery.cs)和 [Gate 编码](../../Server/Engine/src/network/client/NetworkStatistics.cpp)使用现有 CS 头和大端整数。

- `NetworkStatsReq` 为 `0x0001000C`，载荷 8 字节，依次为版本 1 和序号，均为 uint32。Gate 仅允许已登录连接查询自身，不接受目标会话参数。同一连接每 500 ms 最多回复一次。非 dev 环境、版本或长度不合要求、超频请求均不回复。
- `NetworkStatsRsp` 为 `0x0001000D`，载荷固定 228 字节。客户端只接纳本次打开面板后最近 16 个请求中未被更新回复覆盖的序号。统计查询本身每轮额外产生 32 字节上行和 252 字节下行的 CS 数据，另有 KCP 开销。上行稀疏时会影响 KCP 采样频率。

| 载荷偏移 | 长度 | 内容，未特别说明时为 uint32 |
| --- | ---: | --- |
| 0 | 12 | 版本、查询序号、上个统计周期的实际毫秒数 |
| 12 | 112 | UDP 发、UDP 收、CS 发、CS 收各 28 字节。依次为累计数量和字节数各 uint64，周期数量、周期字节数、周期最大长度 |
| 124 | 36 | 首次发送、快速重传、超时重传累计值各 uint64，接着为同序的三个周期增量 |
| 160 | 32 | 平滑 RTT、RTT 偏差、RTO、发送窗口、接收窗口、远端窗口、拥塞窗口、nocwnd |
| 192 | 20 | snd_queue、snd_buf、rcv_buf、rcv_queue 当前数量，发送队首年龄毫秒数 |
| 212 | 16 | 上述四个队列同序的周期峰值 |

统计不调整窗口、限速或重传行为，不丢弃过期快照。更新 Kcp2k 或原生 KCP 时，需要保留两端的发送分支计数以及首次发送前的入队时间记录。
