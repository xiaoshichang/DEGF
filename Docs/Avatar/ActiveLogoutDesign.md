# 主动 Logout 流程与会话边界

## 分析范围

本文根据当前源码梳理主动退出，重点覆盖跨 Game 迁移、同账号新登录接管、旧会话消息和客户端断线。
本轮按空间离场与实体生命周期清理能够正常完成的前提分析，不讨论清理失败的恢复。
节点崩溃、重启恢复、网络会话失效后的迁移恢复仍不在当前框架保证范围内。

| 场景 | 服务端 Avatar | Gate 路由 | 是否执行主动退出保存 |
| --- | --- | --- | --- |
| 普通断线 | 保留 | 保留 Game 路由，解除客户端绑定 | 否 |
| 同账号新登录接管 | 复用已有 Avatar，已有空间和 AOI 不重新进出 | 绑定新会话 | 否 |
| Gate 已受理的主动 Logout | 等迁移结束，保存后离场并销毁 | 收到完成结果后删除 | DB 开启时是；关闭时跳过保存 |

客户端回到登录界面不代表服务端一定完成 Logout；被顶号也不等于主动 Logout。

## 正常流程与两个受理时点

1. 客户端 `AuthModule.Logout()` 生成非空 `LogoutId`，进入 `LoggingOut`，按鉴权状态停止世界消息分发，再向当前 Gate 发送 `LogoutReq`。
   InputSystem 不依赖鉴权状态，动作和鼠标捕获在系统清理时释放；重试复用同一 `LogoutId`。
2. Gate 从实际连接确定 Avatar 和 `ClientSessionId`，要求该连接仍是当前会话、Avatar 创建请求已结束、成功 LoginRsp 已发送。
   校验通过后创建 `GateLogoutContext`，从这一刻起阻止该账号的新登录和新的客户端业务输入。
3. 若 Gate 已知 Avatar 正在迁移，保留请求等迁移完成；否则向当前路由的 Game 发送 `AvatarLogout`。
4. Game 校验 OwnerGate、当前会话和最近接受的会话，要求 Avatar 为 Real，且不再处于源端或目标端迁移上下文中。
   尚在迁移时回复内部 `202`，不在 Ghost 或 Teleporting 上开始退出。
5. Game 创建退出上下文，调用 `PrepareLogout()`：设置 `IsLoggingOut`，取消空间请求，执行 `OnBeforeLogout()`，
   更新 `PersistenceToken`，冻结属性写入，再生成一次 Persistent 快照。
6. DB 开启时等待 MongoDB 确认保存；关闭时跳过保存。随后正常离场，调用 `UnregisterLocalEntity(notifyGate: false)`，
   执行完整 `UnInitializeEntity()`，最后向 Gate 发送 `AvatarLogoutResult(200)`。
7. Gate 校验结果的 Game、`LogoutId` 和会话，删除账号、Avatar、客户端会话路由及退出上下文，解除账号登录限制，
   向仍连接的原客户端发送 `LogoutRsp(200)`，两秒后按原 `ClientSessionId` 关闭旧连接。
8. 客户端排队返回登录；网络回调退栈后由 ApplicationRoot 清理旧世界、关闭旧连接，并通过业务工厂创建新 GameInstance。

GameInstance 不维护退出、清理中或清理失败等保护状态，也不发布会话结束通知；logout 与清理调用顺序暂由业务保证。
加载流程在系统清理时统一中断，GameInstance.UnInit 按依赖顺序执行并直接外抛异常。

两个时点不能混用：Gate 受理时已经禁止账号接管；Game 准备退出时才停止 Avatar 业务并冻结属性。
在这两者之间，既有迁移及已经进入服务器的业务仍可推进，保存的是最终承载 Game 上准备退出时的状态。

```mermaid
sequenceDiagram
    participant C as 当前客户端
    participant G as OwnerGate
    participant S as 最终承载 Game
    participant D as MongoDB
    C->>C: LoggingOut，停止世界消息分发
    C->>G: LogoutReq(LogoutId)
    G->>G: 校验当前会话，锁住该账号
    Note over G,S: 已有迁移先完成；成功去目标 Game，失败留源 Game
    G->>S: AvatarLogout(LogoutId, ClientSessionId)
    S->>S: Real 且无迁移上下文；停止业务、冻结、生成快照
    opt DB 开启
        S->>D: 条件写入 Persistent 快照
        D-->>S: 保存确认
    end
    S->>S: 离场、注销、完整清理 Avatar
    S-->>G: AvatarLogoutResult(200)
    G->>G: 清除路由，允许该账号重新登录
    G-->>C: LogoutRsp(200)
    C->>C: 回调退栈后清理世界并返回登录
```

退出时不发送普通 `AvatarRouteRemoved`，避免 Gate 提前断开连接导致客户端收不到 LogoutRsp。
Gate 不要求 `ClientWorldReady`，成功 LoginRsp 已发送后即可受理 Logout，不必等待客户端场景加载完成。
客户端自身仍处于 HTTP 鉴权、握手或 LoggingIn 时，`AuthModule.Logout()` 返回 false。

## 迁移期间的消息交错

| Logout 到达时的状态 | 当前处理 | 最终退出位置 |
| --- | --- | --- |
| Game 尚未开始迁移，先处理 AvatarLogout | Game 设置 `IsLoggingOut`，后续 Teleport 和空间请求被拒绝 | 当前 Game |
| Gate 已受理 Logout，但 Game 在处理它之前开始迁移 | Game 回复 `202`；Gate 等迁移完成后重新发送 | 由迁移结果决定 |
| 源 Game 已发 Start，但 Gate 尚未收到 | Gate 可能先发给源 Game；源因迁移角色或上下文回复 `202` | 由迁移结果决定 |
| Gate 已收到 Start，尚未收到 End | Gate 保留 Logout，不对中间状态的 Avatar 执行退出 | 由迁移结果决定 |
| 成功 End 先于 Start 到达 Gate | Gate 已建立迁移上下文，仍等会合；Logout 不能绕过该上下文 | 目标 Game |
| Start、成功 End 已会合，源输入尚未排空 | 继续等待 `SourceInputDrained` | 目标 Game |
| 目标已入场但仍是 Teleporting | 等 MigrationOver 使其变为 Real，不能提前退出 | 目标 Game |
| 迁移失败，源 Avatar 恢复 | Gate 会合失败 Start/End，保留源路由；源完成恢复后处理 Logout | 源 Game |
| 迁移中客户端断开或本地等待超时 | 保留受理的 Logout 身份，迁移结束后继续退出 | 由迁移结果决定 |

Start 尚在途时的保护依赖现有有序连接：源 Game 发给 Gate 的 Start 排在其 `202` 之前。
Gate 收到 `202` 时重新尝试派发，若迁移上下文尚在就继续等待；若迁移已完成，则使用更新后的 Game 路由。
结果处理还校验来源 Game，旧源 Game 的延迟回复不能覆盖已经切换的目标路由。

成功迁移的 Gate 发送顺序是：

```text
Start / End 会合 + SourceInputDrained
  → MigrationOver
  → 迁移中已缓存的客户端 RPC FIFO
  → 更新 Game 路由、移除迁移上下文
  → AvatarLogout
```

MigrationOver、缓存输入和 Logout 走同一 Gate → Game 有序连接，目标先恢复为 Real，再处理先前输入，最后开始退出。
Gate 受理 Logout 后到达的新客户端 RPC、移动输入和发给退出客户端的世界输出会被丢弃；已经缓存的输入仍按原迁移规则处理。
若先前缓存的 RPC 又发起一次迁移，Logout 会再次等待，不能把“等已有迁移完成”理解为强制只允许一轮迁移。
不能仅因客户端已点退出，就提前销毁源 Ghost、跳过源输入排空，或在目标 Teleporting 状态保存销毁。

失败路径不等待成功路径的源输入排空确认；源恢复、失败 End 发布与上下文撤销沿用原迁移协议。
既有迁移失败路径对旧 RPC 的丢失或顺序限制不因 Logout 改变。
Logout 不增加迁移超时、自动重发或回滚；迁移若未能收尾，Logout 也不会越过它执行销毁。

## 同账号新登录期间的消息交错

“其他人登录”需要按账号区分：不同账号继续正常登录；同一账号的请求统一进入 Login 服务为该账号固定分配的 Gate。
判定点是 Gate 按串行顺序受理 Logout 或 LoginReq，不能按客户端点击时间或 HTTP 开始时间判定。

| 同账号请求的顺序 | 当前结果 |
| --- | --- |
| Gate 先受理旧客户端 Logout，另一个客户端才请求 HTTP 登录预约 | 预约返回 HTTP `409 / logout_in_progress`，旧退出继续 |
| 新客户端已取得预约或完成握手，但 Gate 先受理旧客户端 Logout | 实际 LoginReq 再检查，返回 `409 / LogoutInProgress`，旧预约不能绕过限制 |
| 新客户端正在鉴权或等待预约响应，旧客户端 Logout 到达 | 实际 LoginReq 尚未接管，旧会话仍可受理退出；新登录随后在 Gate 被拒绝 |
| Gate 先受理新客户端 LoginReq，再收到旧客户端 Logout | 旧会话映射已移除；旧请求不能退出新会话的 Avatar，进入托管校验时返回 `409` |
| 新登录已经接管，但 Game 仍在创建或读库 | 旧会话无退出权；新会话在 `CreateAvatarPending` 阶段也不能受理 Logout |
| 新客户端成功 LoginRsp 已发，世界初始化或场景加载尚未结束 | 新会话可发起自己的 Logout，不必等待世界表现就绪 |
| 保存或最终完成结果尚未到达 Gate | 账号限制继续保留，新登录不能提前接管 |
| Gate 已收到完成结果，旧客户端尚未收到 LogoutRsp 或仍在清理本地世界 | 已允许新登录；新 Avatar 按数据库配置恢复，旧连接不再有服务端路由 |

Logout 一旦受理，连接断开也不撤销账号限制，所以本地超时后立即重新登录，仍可能得到 `logout_in_progress`。
限制只在 Gate 确认服务端退出完成后解除，不能在客户端返回登录界面时解除。
两秒延迟断开按旧 `ClientSessionId` 定位，不按账号定位，不会把此时已经登录的新客户端一起踢掉。

### 新登录、迁移、Logout 三者同时发生

1. Gate 已知道迁移进行中：同账号新登录被拒绝，原会话仍可受理 Logout，等待迁移收尾。
2. Game 已开始迁移但 Start 尚未到 Gate：Gate 可能先接管新登录。
   随后到达的权威迁移消息可撤销仍处于创建等待的新会话，保留原迁移继续推进，防止源 Ghost 和目标 Avatar 被悬置。
   该分支要求新会话尚未世界就绪且处于 `CreateAvatarPending`；不是任意旧迁移消息都可以覆盖新会话。
3. 新登录先被 Gate 接管后，旧客户端的 Logout 已失去权限；即使新登录随后因迁移被拒绝，也不会把旧 Logout 自动转成有效退出。
   普通解绑继续保留 Avatar 和 Game 路由，后续需由有效登录会话重新发起 Logout。
4. Logout 先被 Gate 受理，则同账号接管被阻止；迁移仍按原身份完成，最终由正确 Game 执行退出。

新登录只是接管在线 Avatar，不触发主动退出保存，也不要求 Avatar 重新 Leave / Enter。
Game 对 attach 检查 `IsLoggingOut`、迁移角色、会话新旧及 OwnerGate，是 Gate 检查之外的第二层保护。

## 旧消息、重复请求与断线

| 边界 | 当前处理 |
| --- | --- |
| 同一连接重复发送相同 LogoutId | 复用 Gate / Game 上下文；已有快照复用，保存任务不并发，必要时提前重试 |
| 退出中改用另一个 LogoutId，或其他会话试图复用该请求 | Gate 返回 `409`，不能替换已受理的退出 |
| 退出完成后再次发送旧请求 | Gate 不再保留原路由和退出上下文，不保证再次回复 `200`；幂等重试主要覆盖操作进行期间 |
| 新登录后旧连接的断线通知才到 | 按旧会话映射和当前会话校验处理，不解绑新客户端 |
| 旧 CreateAvatarRsp 延迟到达 | Gate 校验会话、当前 Game 和创建等待状态，不把旧结果应用给新会话 |
| DB 读取期间又有同账号新登录 | Game 保留最新待绑定请求；旧 session 的 detach 不撤销新的待绑定请求 |
| DB 读取期间当前待绑定客户端断开 | 匹配该 session 的 detach 标记 pending load，读库回调不复活已失效的会话 |
| Gate 受理 Logout 后客户端断开 | 只标记退出客户端已断开，保留身份和路由；服务端继续退出，完成后不再向该连接回包 |
| Logout 尚未被 Gate 受理，客户端先断开 | 按普通断线保留 Avatar；客户端无法据此认定服务端执行了主动退出 |
| 客户端等待超过 30 秒 | 本地以“退出未确认”返回登录，不取消服务端操作，也不解除 Gate 的账号限制 |
| 保存失败 | 保留冻结 Avatar、相同快照和账号限制，五秒后自动重试；客户端可用相同 LogoutId 提前重试 |

客户端只接受当前 LoggingOut 状态且匹配本次 LogoutId 的 LogoutRsp。
服务器成功退出后，客户端仍可能因回包未收到而显示“未确认”；这不代表服务器保存失败或取消退出。

## 保存与业务静止约定

`OnBeforeLogout()` 是停止业务定时器、异步活动并结算持久状态的业务钩子。
它返回后冻结生成属性的写入；后续离场与生命周期清理只解除运行时关系和资源，不再产生需要追加保存的业务状态。
Game 的 RPC 入口、移动处理、空间请求和传送均检查退出状态；业务自行创建的活动仍需在钩子中停止。

Persistent Profile 只选择带 `EntityPropertyFlag.Persistent` 的属性，包括 SnapshotOnly 坐标属性。
它要求完整属性树和匹配 Guid，不包含客户端会话、迁移状态，不支持 Patch；快照序号为零，不恢复同步序号。
MongoDB `avatars` 文档包含 Avatar Guid 的 D 格式 `_id`、`schemaVersion=1`、二进制 snapshot、savedAtUtc 和 lastLogoutId，写入使用 majority 确认。
服务端 `PersistenceToken` 随迁移快照传递；保存以先前 token 或本次 LogoutId 为条件更新，使同一次保存可重试，
并阻止更早退出的延迟写覆盖后来退出已提交的状态。

后续登录在 `PreInitialize` 和 `Initialize` 之间恢复 Persistent 快照。无文档时创建新角色；损坏文档导致登录失败，不覆盖原存档。
当前 `Server/MMO/Config/local-dev.json` 的 `database.enabled=false`：退出仍销毁 Avatar，但不写库，重新登录也不读库，不能据此验证持久化连续性。
因此 `200` 表示按当前数据库配置完成退出；只有 DB 开启时包含数据库保存确认。

## 协议与客户端清理

| 消息 | ID | 载荷 |
| --- | --- | --- |
| LogoutReq | CS 0x0001000A | version u16、reserved u16、LogoutId Guid，共 20 字节 |
| LogoutRsp | CS 0x0001000B | 请求字段后加 status i32，共 24 字节 |

载荷版本为 1，reserved 必须为零，LogoutId 非空；整数沿用大端编码，Guid 沿用既有字节表示。
状态码：200 完成、202 处理中、409 会话失效或冲突、503 保存或派发失败。
Game 的迁移等待 `202` 在 Gate 内处理，不保证逐次转发给客户端；客户端发起时的“处理中”提示也会在本地生成。
Gate / Game 使用 SystemCommand kind 6 / 7、版本 1 JSON，携带 LogoutId、ClientSessionId、StatusCode。
本机桥接动态绑定相关入口，不改变 NativeApiTable 布局。

客户端完成、断线或本地超时后，由 AuthModule 保留返回登录状态，在网络回调退栈后的 Tick 通知 ApplicationRoot 停止系统与 Loading 调度，
清理本人、全部旧空间与观察者、场景和模型资源、面板和旧连接，再创建新的 GameInstance。
应用级资源、UI、数据、日志服务和已发现的实体映射保留。MainPanel 提供 Logout / Retry logout，LoginPanel 展示退出未确认原因。

## 源码入口与验证范围

- 客户端请求、超时与返回登录通知：`AuthModule.cs` 的 `Logout`、`Tick`、`_HandleLogoutRsp`；世界重建：`ApplicationRoot._ReturnToLogin`。
- Gate 受理与完成：`GateServerRuntimeState.Logout.cs`；登录、断线和路由：`GateServerRuntimeState.cs`。
- 登录预约检查：C++ `GateServer::HandlePrepareClientLogin`；账号固定 Gate：`LoginServerRuntimeState.SelectGate`。
- 迁移会合及退出派发顺序：`GateServerRuntimeState.AvatarImmigrate.cs` 的 `CompleteGateMigration`。
- Game 退出：`GameServerRuntimeState.Logout.cs`；业务钩子：`ServerAvatarEntity.Logout.cs`。
- Game 新会话绑定与异步读库：`GameServerRuntimeState.SystemCommand.cs`、`GameServerRuntimeState.Persistence.cs`。
- 条件保存与读库：`Database/AvatarPersistence.cs`。

2026-12-13 本轮只做源码交叉分析和文档整理，未修改运行时代码，未编译、未新增或运行测试，未进行双客户端或迁移联调。
以上交错结果属于基于现有串行分发、有序连接和正常清理前提的源码推导，不能替代运行时联调结论。

历史编译记录（2026-12-09）：Framework.sln Debug 和 Unity 生成的 Demo.sln Debug 均零警告、零错误；
DEServer Debug 使用独立 TargetName 编译链接成功；EntityPropertySG 插件与构建产物 SHA256 一致，`git diff --check` 通过。
当时集群保持运行，未进行 DB 集成、Unity PlayMode 或测试。
