# RPC and SystemCommand

RPC addresses entity methods. SystemCommand addresses framework operations dispatched by Game or Gate RuntimeState.
They have separate message IDs, envelopes, native send APIs and managed receive entry points.

## Process performance

The root `performance` object in the cluster JSON config applies to all nodes at startup.
`enabled` defaults to true. `outputDir` defaults to `../Scripts/performance` relative to the configuration file.
With collection disabled, no process samples, reports, or flushes performance data. Existing archives remain readable.
The client heartbeat, Login maintenance timer, and Space statistics operate independently.

Every five seconds Login, Game and Gate send `SS::HeartBeatWithDataNtf` (0x00020003) to GM on the registered inner session.
The native payload uses 42 bytes in big-endian order. Deploy all nodes together because only v4 is accepted.

| Offset | Type | Field |
| --- | --- | --- |
| 0 | uint16 | version = 4 |
| 2 | uint16 | reserved = 0 |
| 4 | uint64 | workingSetBytes |
| 12 | uint64 | timestampMs, Unix milliseconds from the reporting process |
| 20 | uint16 | cpuBasisPoints, 0 to 10000 in 0.01% units, 65535 if unavailable |
| 22 | uint32 | sessionCount, connected Gate client sessions after handshake, including sessions still logging in |
| 26 | uint32 | entityCount, local registered Game entities including avatars and spaces, excluding stubs |
| 30 | uint32 | avatarCount, local registered avatars including retained disconnected avatars |
| 34 | uint32 | spaceCount, local registered spaces |
| 38 | uint32 | onlineCount, current logged-in accounts across the cluster, reported by Login |

Counts use 0xffffffff for unavailable or inapplicable fields. JSON omits these fields and preserves measured zeros.
Each Login sample sends GateOnlineCountReq (0x00020018) with the sample timestamp as a big-endian uint64 to every Gate.
GateOnlineCountRsp (0x00020019) echoes it and appends a big-endian uint32 count. Only current sessions with a successful LoginRsp count.
The permanent account-to-Gate assignment and current session per account make the Gate totals disjoint.
Login ignores duplicate or stale replies. If a Gate is disconnected or a reply is missing at the one-second timeout check,
Login still reports CPU and memory but omits onlineCount. The dashboard leaves gaps for missing values and older archives.

GM records its own samples locally. The server ID comes from the registered session.
GM writes pending rows every minute and during orderly shutdown, even without an HTTP listener.
Each UTC sample minute has a `yyyyMMddHHmm.jsonl` file.
Rows contain `serverId`, `timestampMs`, `workingSetBytes` and `cpuUsagePercent`, plus the applicable counts.
A serial worker merges pending rows with existing files, replaces them via temporary files, and releases each successful batch.
Failed writes stay queued for the next flush. Forced termination loses any rows still pending.
The 24-hour limit applies per query. There is no automatic archive deletion.

With local-dev settings, open [the dashboard](http://127.0.0.1:5101/performance/dashboard).
The dashboard displays local times, supports a rolling or fixed range, and polls every minute.
Each node has one chart with CPU on the left, memory and a separate integer count scale on the right.
All Game counts share one axis. Charts share the time window and the scale for each metric. Every metric has its own switch per node.
Both the snapshot endpoint and the archive use the same periodic samples, including GM. HTTP reads do not advance the CPU baseline.
On Windows, CPU usage is the change in process kernel plus user time divided by the elapsed monotonic time and active logical processor count.
The percentage ranges from 0 to 100 for the entire host. The first reading establishes the baseline.
CPU is null without a baseline, on collection failure or on unsupported platforms. Missing CPU fields in older archives are also gaps.
The dashboard excludes gaps from statistics. Working set memory displays in MiB and falls back to zero if unavailable.

| GM HTTP GET | Result |
| --- | --- |
| `/performance/dashboard` or `/api/performance/dashboard` | Embedded HTML dashboard |
| `/performance` or `/api/performance` | `enabled` and latest `nodes` by server ID. Missing samples have timestamp 0. |
| `/api/performance/history?minutes=60` | Samples from disk and pending memory within the requested range, inclusive |

History accepts `minutes` from 1 to 1440 (default 60), optional `end` in past Unix milliseconds (default now),
and an optional `since` cursor from the previous response's `revision`. Reset the cursor when changing the range.
Responses contain `start`, `end`, `revision`, `incremental` and `samples`. A full response replaces the local view.
Incremental responses include the contents of changed minutes, including late reports.
Merge by server ID and timestamp and discard samples outside the response range.

## Login admission

The cluster has one canonical `Login` process and one root `login` configuration object, with no `Login0` or ID-indexed Login map.
Login owns HTTP authentication at `/api/auth` (default port 4100); Gate owns KCP client admission and the existing Avatar login flow.
The client sends a version-1 JSON POST with `version`, `requestID`, `account` and `password`.
`requestID` is a client-generated nonempty GUID in hyphenated form, normalized to lowercase; it identifies this login attempt.
It is independent of the native/managed numeric authentication callback request ID.

Authentication currently checks nonempty account/password and, when the database is enabled, account existence only.
Login and Game initialize the enabled database service; GM and Gate do not create it.
After the asynchronous account query, managed completion posts only the authentication result to the I/O thread through DEThreadDispatcher.
After authentication succeeds, native Login collects the currently available Gates again and calls synchronous `SelectLoginGateNative`.
On that thread managed Login looks up the normalized Account-to-Gate mapping, or randomly selects from this fresh list and records the mapping
before issuing the native reservation request. The pre-authentication availability snapshot is not used for selection.
The mapping remains for the entire Login process lifetime, including reservation failures,
disconnects and Avatar destruction. An unavailable assigned Gate returns 503 without reassignment.
Mapping release, persistence, Login restart recovery and cross-Gate takeover are not implemented.

The asynchronous native/managed authentication bridge uses `BeginValidateLoginAuthNative` and `CompleteLoginAuthValidation`.
`SelectLoginGateNative` is a separate synchronous managed export with input/output buffer arguments; it adds no NativeApiTable slot.
The completion pointer retains the former authentication slot in NativeApiTable; the rename does not change table layout.
Authentication request JSON contains `account`, `password`; gate-selection request JSON contains `account`, `gateServerIds`.
Both use result JSON fields `isSuccess`, `statusCode`, `error`, `gateServerId`, `account` (normalized);
the authentication result has no assigned Gate until the separate selection call completes.

| SS message | ID | Sender → recipient | Payload |
| --- | --- | --- | --- |
| PrepareClientLoginReq | 0x00020012 | Login → Gate | Version-1 UTF-8 JSON |
| PrepareClientLoginRsp | 0x00020013 | Gate → Login | Version-1 UTF-8 JSON |
| GateClientReadyNtf | 0x00020014 | Gate → GM | Empty; client listener is actually listening |
| LoginReadyNtf | 0x00020015 | Login → GM | Empty; authentication, HTTP and all Gate links are ready |
| OpenLoginNtf | 0x00020016 | GM → Login | Empty; allow public authentication |
| LoginOpenedNtf | 0x00020017 | Login → GM | Empty; public login has opened |

PrepareClientLoginReq contains `version=1`, `requestID`, `account`.
PrepareClientLoginRsp contains `version=1`, `requestID`, `account`, `success`, `statusCode`, `code`, `error`,
`sessionId`, `conv`, `admissionToken`, `expiresAtUtc`. JSON field names use lower camel case, including the exact spelling `requestID`.
`sessionId` is a decimal string, `conv` is a uint32 JSON number, `admissionToken` is 64 lowercase hex characters encoding 32 random bytes,
and `expiresAtUtc` is a UTC timestamp. Gate accepts prepare requests only from the registered canonical Login connection.
The HTTP success body returns `version`, `requestID`, `account`, `gateServerId`, `clientHost`, `clientPort`, `sessionId`, `conv`,
`admissionToken`, `expiresAtUtc`; the public endpoint comes from that Gate's `clientNetwork.publicEndpoint`, replacing `authNetwork`.
HTTP failures carry `version`, `requestID`, `code`, `error` with the corresponding HTTP status.

| CS message | ID | Payload excluding the existing frame header |
| --- | --- | --- |
| HandShakeReq | 0x00010001 | Version 2 uint16, reserved uint16, SessionId uint64, token 32 bytes: exactly 44 bytes |
| HandShakeRsp | 0x00010002 | Version 2 uint16, reserved uint16, SessionId uint64: exactly 12 bytes |
| LoginReq | 0x00010004 | Version 2 uint16, reserved uint16: exactly 4 bytes; no account |
| LoginRsp | 0x00010005 | Existing version-1 response format remains unchanged |

After login, a development client can query its own connection using [NetworkStatsReq and NetworkStatsRsp](../Client/NetworkStatistics.md#实现和协议). Gate handles this exchange locally in the dev environment.

Integer fields in these binary payloads use big-endian encoding. Gate checks the reservation, expiry and matching token before
accepting the initial handshake, then consumes the token. LoginReq obtains the account solely from the corresponding reservation.
Root `clientAdmission` defaults are `reservationTtlMs=15000`, `loginTimeoutMs=10000`, `maxPendingPerGate=10000`.
The reservation expires before handshake; a separate deadline bounds login completion after handshake.
Expired or disconnected admissions release temporary session resources without removing the permanent Login account mapping.
`login.requestTimeoutMs` bounds the HTTP authentication/reservation exchange (3000 ms in the local configuration).
Login retains each RequestID's original account and retry-window deadline for its process lifetime, without retaining credentials or tokens.
Retries within that window reach Gate's reservation deduplication; expired RequestIDs require a new login attempt and cannot allocate another session.
The window is fixed at first receipt, and each pending request deadline is capped by that window.

GM preserves the existing Stub-distribution, Game-network and Game-Stub readiness barriers, then sends OpenGateNtf.
It waits for every GateClientReadyNtf and LoginReadyNtf before OpenLoginNtf, and considers startup complete only after LoginOpenedNtf.
Binding the HTTP listener alone does not open login; requests before the GM grant fail with LoginNotReady.
Avatar creation, same-account session takeover, world initialization and migration continue through their existing Gate/Game paths.

## MOBA battle messages

MOBA uses the existing [Avatar proxy routes](#rpc-targets) and RPC argument encoding. Each call carries the battle ID followed by one opaque byte array.

| Direction | RPC on the receiving Avatar | Payload length in bytes |
| --- | --- | --- |
| Client to Game | `ServerMOBAAvatar.SubmitBattleInput(Guid battleId, byte[] payload)` | 3–1,024 including the command header |
| Game to client | `ClientMOBAPlayerAvatar.ReceiveBattleState(Guid battleId, byte[] payload)` | 12–61,440 including the snapshot header |

The Gate identifies the sender and Game validates the Gate and session. Game resolves the controlled unit from the current room and battle.
Each ready room member receives a [full snapshot followed by per-frame deltas](MobaBattleFrameSnapshot.md), even before a local player binding exists.
The envelope carries the server frame ID, its monotonic time in microseconds, the recipient’s input acknowledgement, its signed arrival margin in frames and the snapshot type.
Both receivers discard messages for other battles.

Each input contains one [sequenced command](MobaBattleInput.md) with a suggested execution frame. Zero requests scheduling by arrival time.
Acknowledgements track completed processing on Game and do not trigger a separate RPC.
Lengths count only the array contents. The sender checks before serialization. The receiver checks after the RPC reader has decoded the array,
so these limits do not bound transport allocation. See [MOBA battle delivery](../MobaDemo.md#实时业务消息入口) for the driver callbacks
and [battle payload encoding](MobaBattleSerialization.md) for primitive formats and validation inside the byte array.

## Avatar movement

Only ServerAvatarWithMovement in ServerSpaceWithMovement uses this channel. Game discards reports for other Avatar or Space types.
The MMO client applies corrections to the local player and broadcasts to other MMO Avatars in the current Space.
Continuous Avatar movement uses a third, dedicated channel. It does not call entity RPC dispatch or generate property patches.
`Position` and `Rotation` keep their existing attribute names, callbacks, persistence flags and snapshot profiles.
The additional `EntityPropertyFlag.SnapshotOnly` prevents dirty tracking, single-property Patch serialization and Patch application;
Owner, Observer and Migration snapshots still include both values. The PropertySG analyzer DLL in Unity must match the generator.

The protocol follows KBEngine 2.5.12's separation of pose updates from ordinary properties. CS payloads have no timestamp,
sequence, velocity, method ID or client-provided identity. There is no ground flag until the client has a ground-aware motor.
Positions are absolute in the entity's logical Space coordinate system (mapped to Root.localPosition), not camera coordinates.
Rotation is encoded as pitch/yaw/roll radians, composed as Y * X * Z by shared Quaternion.CreateFromYawPitchRoll.
Float fields are big-endian IEEE 754 and Guid fields use the existing Guid.ToByteArray representation.

| Message | ID | Payload, excluding the existing frame header |
| --- | --- | --- |
| CS AvatarMovementReportNtf | 0x00010007 | SpaceId (16), XYZ (12), pitch/yaw/roll (12): 40 bytes |
| CS AvatarMovementNtf | 0x00010008 | SpaceId (16), EntityId (16), XYZ (12), pitch/yaw/roll (12): 56 bytes |
| CS AvatarMovementCorrectionNtf | 0x00010009 | Same 40-byte pose as Report; applies to the connection's own Avatar |
| SS AvatarMovementNtf | 0x00020011 | Kind (1), authenticated Avatar/recipient Guid (16), ClientSessionId (8), CS payload |

The internal Kind is Report=1, State=2 or Correction=3. Gate assigns the reporting Avatar and session from the connection.
Game validates the OwnerGate and current Ready session before processing input. Output identifies the recipient session,
and Gate validates its current associated Game before delivering the CS payload. NativeApiTable appends
SendAvatarMovementToServer and SendAvatarMovementToClient, so Engine and Framework must be rebuilt together.
These entry points are separate from the RPC and SystemCommand APIs.

The local player moves immediately and reports meaningful pose differences with a minimum interval of 100 ms between successful sends.
Starting movement or rotation follows the same reporting timer and pose thresholds; neither forces an immediate report.
Once the timer is full, it remains eligible until a meaningful change is sent successfully; entry readiness and Space checks still apply.
The presentation pose is compared with TransformCmpt's data pose: report only when position error exceeds 0.5 Space units
or rotation error exceeds 5 degrees. The two thresholds are client parameters, not synchronized entity properties.
After a successful report send, the owner's data pose advances to that reported pose without moving Root or firing correction callbacks.
This is a local reporting baseline, not a server acknowledgement; the next entry snapshot or authoritative correction overrides it.
There is no independent last-reported-pose copy. Stationary poses and differences within the thresholds do not send reports.
Client reports use AvatarMovementProtocol.ReportIntervalMilliseconds (100 ms), while server pose broadcasts use
AvatarMovementProtocol.BroadcastIntervalMilliseconds (100 ms). Server property synchronization has its own 100 ms timer.
MoveSpeed and TurnSpeed are regular AllClients entity properties on TransformCmpt, included in Owner, Observer and Migration snapshots.
Their defaults are 5 Space units/second and 720 degrees/second. Server setters reject negative and nonfinite values.
These properties broadcast changes through ordinary property patches; they are not repeated in movement packets.
Local-player movement reads both synchronized speeds; remote-avatar position chasing reads MoveSpeed.
Remote rotation uses client-side Slerp damping rather than TurnSpeed.
Game accepts finite poses for the current Space only. A server-clock distance budget enforces MoveSpeed,
with at most 300 ms of accumulated movement allowance; sending more packets does not grant more distance.
This checks three-dimensional distance, without server collision or navigation checks. Rejected movement sends a correction
without changing the accepted pose. Server-authored pose changes also correct the owner through the dedicated channel.

Each ServerSpaceWithMovement uses a dedicated 100 ms scheduling timer to broadcast the latest changed pose to AOI observers, independently of AutoSyncProperty.
The movement timer starts in PostInitialize and stops in PreUnInitialize, alongside the separate property timer.
Unchanged poses do not broadcast; multiple reports received before one movement tick still coalesce to the latest pose.
Normal accepted movement is not echoed to its owner. Observers update logical pose immediately and chase the latest Root
position with MoveTowards at MoveSpeed. Rotation uses Quaternion.Slerp(current, target, 8f * deltaTime),
following the [KBEngine Unity Demo GameEntity.Update implementation][kbe-rotation].
The damping coefficient is a client constant, not degrees/second or a synchronized property; angular speed decreases near the target.
New packets replace the target without restarting an interpolation timer or resetting the presentation pose.
If a remote presentation differs from the data position by more than 5 Space units, it immediately snaps the full pose
instead of chasing. This client position threshold is checked both when receiving a target and on every remote update, including while idle.
Rotation error alone never triggers a snap; even large turns continue through Slerp damping.
The local player also uses TurnSpeed to approach the requested movement-facing direction, continuing the turn after releasing movement input.
Both position and rotation stop at their respective targets without overshooting or extrapolation.
Snapshots establish poses immediately. A correction also resets the local player's saved movement pose and report baseline.
Model components keep their existing resource-only responsibility.

[kbe-rotation]: https://github.com/kbengine/kbengine_unity3d_demo/blob/6db595e5094c2bdb9e80e9749a2f17b8390be48f/Assets/Scripts/u3d_scripts/GameEntity.cs

Movement is replaceable state: Gate discards both input and output while the recipient Avatar is migrating;
Game discards input for Ghost or Teleporting entities. Movement never enters migration RPC FIFOs or Ghost forwarding routes.
Enter Space snapshots establish the initial poses. MigrationOver only completes the migration role handoff;
it does not refresh or resend movement. Normal reporting and broadcasts resume after migration. SpaceId rejects reports from the departed Space.
No same-Space teleport generation, movement replay, retry, acknowledgement or rollback protocol is introduced.

## Client session takeover

ServerRpcPayload v4 adds ClientSessionId (uint64) and DeliveryKind (uint16) to its 42-byte fixed header.
Delivery kinds are Normal and WorldInitialization. Outer messages, the NativeBridge ABI and client AvatarRpc stay unchanged.
Client-originated Avatar RPCs carry their source session; Game-to-Gate client RPCs carry their destination session.
Game dispatch, Gate delivery, Ghost forwarding and migration queues preserve and validate this identity.
The legacy unscoped internal AvatarRpc entry is rejected. Ordinary server-originated entity RPCs keep ClientSessionId=0.

A newly accepted session starts Initializing. Gate sends LoginRsp before forwarding InitializeClientWorld,
then opens ordinary input/output after successful initialization delivery. Game suppresses ordinary client output until initialization is queued.
No login message queue, client-ready acknowledgement, RPC replay or delivery retry is introduced.
Initialization exception recovery is outside this change; exceptions keep their existing propagation behavior.
World initialization uses existing EntitySerializer snapshots without changing the server Avatar's Space or AOI membership.
Actual entry still uses the normal lifecycle. A disconnected client's Avatar and its OwnerGate-to-Game route remain alive.
Real Avatar destruction removes the route; migration Ghost deletion does not. Delayed removal cannot delete a newer login's route.
Avatar migration protocol v4 transfers the current and last accepted session and initialization state.

## RPC targets

`RpcTargetKind` contains exactly these kinds:

| Kind | Address | Delivery |
| --- | --- | --- |
| ServerStub | Hosting Game ID and Stub name | Resolve the local singleton and invoke its ServerRpc method. |
| ServerMailbox | Game ID and entity Guid | Invoke the exact entity on that Game. |
| ServerAvatarProxy | OwnerGate ID and Avatar Guid | OwnerGate resolves the current Game, buffering during migration. |
| ClientAvatarProxy | OwnerGate ID and Avatar Guid | OwnerGate resolves the current client session, buffering during migration. |

`ServerStubCaller`, `ServerMailboxCaller`, `AvatarRpcCaller.CallAvatarProxy` and `ServerAvatar.CallClient` provide these paths.
Game-to-Game calls pass through a Gate. ServerMailbox is a fixed address; Avatar proxies follow the OwnerGate's dynamic route.
The Gate converts ClientAvatarProxy calls to the existing client Avatar RPC wire format; Login admission does not change that RPC format.
Client-originated Avatar RPCs are assigned the authenticated Avatar ID at the Gate and forwarded as ServerAvatarProxy calls.

The server RPC envelope version is 3. The target enum is independent of framework command categories.

## System commands

`SystemCommandNtf` is SS message ID `0x0002000F`, alongside `ServerRpcNtf` (`0x0002000B`).
`NativeAPI.SendSystemCommandToServer` and `ManagedAPI.HandleSystemCommandNative` form its native/managed boundary.
The native API table appends the new send pointer after CompleteLoginAuthValidation; Engine and Framework must be rebuilt together.

The version-2 envelope uses big-endian integer fields, the existing Guid byte representation, and UTF-8 server IDs:

| Field | Bytes |
| --- | --- |
| Version / Kind | 2 / 2 |
| EntityId | 16 |
| TargetServerId byte length | 2 |
| CommandId / Data byte length | 4 / 4 |
| TargetServerId / Data | Variable |

The fixed header is 30 bytes. Data is bounded to 16 MiB; the final destination server is mandatory.
RuntimeState dispatches these framework categories:

- AvatarMigration: freeze, prepare, activate, commit, complete and rollback, retaining the existing migration state machine.
- CreateEntity: generic remote construction with entity assembly/type, public constructor signature and typed JSON arguments.
- CreateAvatar / CreateAvatarResponse: remote Avatar creation and its result, including the existing login session checks.

SystemCommand does not invoke entity RPC methods. Migration still freezes and buffers business RPCs; queued RPCs replay on the RPC channel.
Native legacy message hooks remain available, but framework migration and remote creation call sites use the SystemCommand channel.

## Remote entities and Space management

`RemoteEntityCaller.Create(targetGameId, entityType, entityId, constructorArguments)` sends a CreateEntity system command.
Its boolean result means the command was sent/handled, not that an asynchronous remote creation has completed.
Constructor arguments must be JSON-serializable data. The caller records the exact public constructor signature;
the target resolves entity types only from configured framework, gameplay and preloaded assemblies.
Arguments use System.Text.Json with IncludeFields enabled, including DTO structs such as SpaceInitializer.
Live component instances should be composed on the target; they are not remote constructor data.

The target constructs the entity, runs InitializeEntity and registers it with a valid Mailbox.
Identical retried commands reuse the original entity; a conflicting request for an occupied Guid is rejected.
Creation failure is logged on the target. The owning service determines readiness through the entity's own RPC report and timeout policy.

The managed cluster reads `architecture` at startup. In MOBA mode, SpaceStub skips SpaceData and completes its empty creation plan through the usual Ready path.
In MMO mode, SpaceStub creates persistent instances using the following call.

```csharp
RemoteEntityCaller.Create(gameId, runtime.SpaceType, spaceId,
    new SpaceInitializer { SpaceNo = spaceNo });
```

SpaceStub directly owns the instance records; there is no separate SpaceRegistry.
Its main file keeps InitStub and allocation entry points, SpaceStub.Init.cs handles planning, remote creation and creation confirmations,
and SpaceStub.Stat.cs handles player statistics.
In MMO mode InitStub plans PersistentCount instances per SpaceNo, then sends CreateEntity commands to hosts selected by ISpaceCreationStrategy.
The default RoundRobinSpaceCreationStrategy distributes instances across the ordered Game list.
Host selection is separate from ISpaceAllocationStrategy, which chooses an existing instance for an Avatar.

After initialization and registration, GameServerRuntimeState explicitly completes Space creation.
ServerSpace starts its statistics timer and calls SpaceStub.ReportSpaceCreated with its Mailbox and SpaceNo.
SpaceEntityStubProxy represents each Space on the Stub and records Planned, Creating, Created or Failed, plus a creation error.
After planning all proxies, InitStub synchronously issues every creation request in one loop, without a pending-creation timer or retries.
It marks each proxy Creating before sending, so local creation can confirm inline; send/handling failures and exceptions mark only that proxy Failed.
One failure does not prevent requests for the other proxies. Readiness is checked after the loop and on subsequent confirmations.
SpaceStub.State tracks Created, Initializing, WaitingForPersistentSpaceCreation, Ready, Failed and UnInitialized.
Inline local confirmations update proxies during Initializing; only WaitingForPersistentSpaceCreation can advance to Ready.
After all requests are issued, a failed proxy leaves the Stub Failed; otherwise it waits for completion reports.
Only creation confirmations mark proxies Created; the Stub calls OnReady after all proxies are Created.
Remote creation remains asynchronous: a sent request stays Creating until its completion report arrives.
An identical repeated CreateEntity command still resends the confirmation and reuses the existing timer and entity.

ServerSpace sends an initial statistic and repeats every 60 seconds through SpaceStub.ReportSpaceStat.
Reports carry Mailbox, SpaceNo, UTC Unix milliseconds and current player count. SpaceEntityStubProxy stores PlayerCount and ReportTimeMilliseconds.
The Stub validates the planned identity and host, ignores reports older than the stored report time, and never uses a revision counter.
Membership changes no longer trigger immediate reports. ServerEntity.UnInitializeEntity cancels Space statistics timers through its PreUnInitialize hook.
Game runtime teardown invokes the same lifecycle for Stubs, registered entities and unregistered migration candidates, deduplicating shared references.
Entity lifecycle state prevents repeated cleanup and reuse; components carry no lifecycle state or initialization flag. `PreInitialize` prepares entity fields,
constructs components and immediately prepares each component's fields without component dependencies. Snapshot restoration
follows this stage. `Initialize` processes dependencies after all components have been constructed and properties restored;
`PostInitialize` runs finalization after all component dependency initialization has finished.
Cleanup reverses this order: `PreUnInitialize` undoes finalization and stops activity, `UnInitialize` releases dependencies,
and `PostUnInitialize` clears fields and detaches components. Each stage runs across components in reverse assembly order
before the next stage begins. Component collections aggregate errors within the current phase;
`UnInitializeEntity` does not catch exceptions, so a failed phase interrupts subsequent phases.
`ServerEntity` and `ClientEntity` drive components from their corresponding lifecycle methods. Components can only be added
in entity `PreInitialize`; derived entities call the corresponding base methods.
Callers clean up partially initialized entities through the same lifecycle entry point.

Avatar allocation requests use SpaceStub.RequestSpaceByNo/RequestSpaceById RPCs; the reply invokes ServerAvatar.OnRequestedSpaceReady through its Mailbox.
Space allocation and reporting do not use SystemCommand, and GameServerRuntimeState has no Space management partial or protocol.

## Client Space entry

ServerAvatar and ClientAvatar are separate types, as are ServerNpcEntity and ClientNpcEntity.
Snapshots carry concrete gameplay class names. ClientMMOAvatar maps to ServerMMOAvatar and ClientMOBAAvatar maps to ServerMOBAAvatar.
The same naming rule applies to Space. Deploy matching server and client builds when renaming these classes.
ServerEntity and ClientEntity manage their respective ServerEntityComponent and ClientEntityComponent collections.
ServerEntity and ClientEntity are independent inheritance roots, each owning its lifecycle, component collection and EntitySerializer.
Entity property markers are shared through DE.Share.Entities.
Transform components directly access their generated Position and Rotation properties using shared mathematics types.
EntityPropertySG generates specialized, strongly typed serialization and deserialization methods for each class. Each property is identified by
the pair of component-holding property-name hash and synchronized property-name hash, using UTF-8 FNV-1a 64-bit hashes with no incremental IDs.
The entity is the tree root; Guid is a direct leaf and [EntityComponent] holding properties are structural child nodes.
Inherited properties are flattened into their current node; different components may reuse leaf property names.
Components match by the entity property holding them, such as TransformCmpt; component class names and attachment order may differ across peers.
AddComponent(component) attaches a component without a protocol-name argument.
The SG emits TryGetComponentPropertyHash reference comparisons for [EntityComponent] properties, returning their unchanged property-name hash constants.
Derived routes fall back to base routes; components store only their owner entity, without a property-name string.
There is no cross-component property-name analyzer. Inheritance and property order may differ across peers;
matching component names, property names, compatible types and synchronization flags define the shared contract.
The generator checks sibling hash collisions across the inheritance chain, including component slots and leaves.
Business declarations, lifecycle and callbacks stay in handwritten files; typed accessors and codecs live in generated .g.cs files.
Entity property-tree version 4 rejects older snapshots; deploy matching protocol versions together.

After actual entry, ServerAvatarSpaceComponent.OnAfterEnterSpace sends a world snapshot through the session component.
Ready sessions receive OnEnterSpace for both initial entry and subsequent space changes. Existing membership is restored through InitializeClientWorld.
Space membership changes are bracketed by OnBeforeEnterSpace/OnAfterEnterSpace and OnBeforeLeaveSpace/OnAfterLeaveSpace.
Migration targets run entry after publishing MigrationEnd; client output may remain buffered by Gate until migration completion.
ServerSpace.GetVisibleEntities supplies the initial visible set. By default, members see all other members in their Space.
ServerSpaceWithMovement uses AOI for visibility. Both paths send NotifySpaceEntityAppeared and NotifySpaceEntityDisappeared to ready observers.
The arguments are the Space type name, serialized Space state, serialized Owner state, visible type names and visible entity states.
All entity states use EntitySerializer; string[] and byte[][] use the existing RPC binary reader, writer and generated dispatch.
Visibility deltas use the entity type name and serialized state directly. There is no separate Space snapshot codec.
Game sends the creation response before accepting the session and initializing the current world. No client-ready RPC is required.
Gate sends LoginRsp when handling the creation response, then waits for world initialization before forwarding ordinary client RPCs.
Old-session traffic is discarded by session identity; there is no automatic reconnect or login-stage RPC queue.
AuthModule constructs the Avatar and completes login callbacks while processing LoginRsp before dispatching later RPCs.
An RPC before Avatar creation is a protocol-order error. ClientPlayerAvatar applies the complete world snapshot immediately.
In both modes, InitializeClientWorld carries only the Owner snapshot when no Space is active. The Space type, Space bytes and both observer arrays are empty.
The client rejects a mixture of an empty Space type and nonempty Space or observer data.
The ready session can receive Owner patches while MMO waits for automatic map allocation or MOBA waits for room selection.
Only snapshots containing a Space publish ClientSpaceTransition. The business Loading DAG can then load scenes, models and camera presentation.
Visibility deltas continue updating the current logical Space while resources load; Owner state is restored before later patches arrive.

## Entity property-tree encoding

EntityPropertyAttribute, EntityComponentAttribute and EntityPropertyFlag are shared contracts in DE.Share/Entities (namespace DE.Share.Entities).
The SG identifies these shared markers and selects the server/client runtime from the declaring type's inheritance.
Server hash utilities, codecs, contexts and the entry point live in DE.Server/Entities/Serialization.
Their namespace remains DE.Server.Entities, and generated code continues to reference the same types.
All integer fields use big-endian encoding. Guid retains the existing .NET byte representation.
Profile selects the audience independently of Mode: Owner includes ClientServer and AllClients; Observer includes AllClients;
Migration includes server state, including Persistent fields, and excludes ClientOnly. Migration only supports Snapshot.

| Level | Fields | Encoding |
| --- | --- | --- |
| Packet header (24 bytes) | Version=4, Profile, Mode, BodyLength, BaseSequence, ThroughSequence | uint16, uint8, uint8, uint32, uint64, uint64 |
| Snapshot body / object payload | ChildCount, followed by entries | uint16, entries |
| Entry | PropertyNameHash, WireTag, PayloadLength, Payload | uint64, uint8, uint32, bytes |
| Patch body | ChangeCount, followed by change records | uint32, records |
| Dirty property | Last modification sequence, exactly one sparse root entry | uint64, entry |

WireTag 0 represents an object node. Each object on a Patch record's path has exactly one child.
A root leaf such as Guid has a one-element path; Position in TransformCmpt has the path
(hash("TransformCmpt"), hash("Position")). No empty component group or class-name key is used.
Names are case-sensitive UTF-8 FNV-1a 64-bit hashes, with offset 14695981039346656037 and prime 1099511628211,
using unchecked arithmetic. The SG emits hash constants. Inheritance and declaration order do not affect existing paths.
Renaming a holding property or leaf creates a new protocol identity; renaming a component class does not.

A Snapshot has equal BaseSequence and ThroughSequence. Sequence fields remain for diagnostics and migration continuity;
they do not describe a complete modification history, define application order, or establish a receive baseline.
Owner / Observer readers skip unknown nodes by length, preserve missing optional fields, and require Guid.
Migration readers reject unknown fields and require every selected field. Known type/profile mismatches, duplicate siblings,
bad lengths, invalid values and trailing bytes reject the complete packet. Live snapshots also enforce entity identity; snapshots are applied in receive order without sequence-age checks.
The reader owns a copy of the input, validates the entire tree first, and then runs the generated typed reader again to assign backing fields.

Generated hash switches call statically selected codecs. Enums use their underlying primitive codecs;
nullable value types use a presence byte. Strings encode presence 0 for null or 1 plus the remaining UTF-8 bytes, distinguishing null and empty.
There are no runtime property descriptors, reflection, boxed values or getter/setter delegates.
Business declares EntityProperty on private __ fields in partial classes; handwritten properties and auto-properties produce a compiler diagnostic.
Arrays, List, Dictionary and other container EntityProperty values are rejected at compilation; RPC argument arrays remain supported.

ServerEntity.AutoSyncProperty controls dirty tracking and automatic synchronization, and defaults to false.
ServerAvatar and ServerSpace enable it by default. ServerEntity.AutoSyncProperties.cs owns the dirty set, capacity limits and recipient selection.
GameServerRuntimeState.AutoSyncProperties.cs starts one repeating 100 ms timer per Game from HandleAllNodeReady.
Uninitialize cancels it before entity teardown. Movement broadcasts keep their own per-Space timers.
Generated component setters pass their component instance to OwnerEntity; the generated reference route supplies the component path hash.
Entities with the flag disabled do not mark properties dirty. Clients have no dirty set or Patch encoder.

A server setter validates the latest value's wire size, writes the backing field, marks that property dirty, and invokes OnAfterXChange.
OnBeforeXChange precedes assignment. Local callbacks still run for each actual value change, but setters do not serialize or retain values.
The dirty set is keyed by the complete path (optional component hash, property hash); repeated changes overwrite the same marker's size and revision.
At send time the SG-generated WriteProperty switch reads the current backing field and uses its statically selected codec.
For A → B → C only C is sent; A → B → A still leaves one dirty marker and may send A because no per-client baseline is compared.
Different components may have identically named properties and still have independent markers.
Writes and codecs use a simple single-threaded calling model without runtime thread binding or journal lifecycle guards.

Each synchronization sends all selected dirty properties once per Profile in one Patch. There is no batching or prefix acknowledgement.
BaseSequence is the minimum retained last-modification sequence minus one; ThroughSequence is the current entity revision.
Property enumeration order is an implementation detail. Sequences are not used for receiver deduplication, gap checks or cross-property event ordering.
The Game skips profiles with no selected dirty properties. After attempting the sends the dirty set is cleared without resetting its revision.
Property synchronization currently ignores send failures and does not retain markers for retry.
The client validates the complete packet and applies its current values directly to backing fields, bypassing local setters.
OnPropertiesApplied runs after commit with this packet's recognized state values, without intermediate assignments; repeated state notifications remain possible.
Snapshots report an empty change list. Locally serialized client snapshots have sequence zero.
RPCs and property synchronization do not guarantee mutual ordering; ordinary RPC sends do not flush pending properties.

Each interval, the Game selects registered Avatars and Spaces with pending changes. It skips Ghosts, invalid proxies and Avatars logging out.
A ready Avatar session receives Owner changes even outside a Space. In a Space, ServerSpace.GetObservers selects recipients of Avatar Observer changes.
The default recipients are other Space members. MMO uses the target agent’s AOI observers.
The Space itself has no Owner. Its Observer snapshot supplies initial values. Subsequent public changes go to every eligible member regardless of AOI.
Observers must be registered on this Game, still in that Space, notified of entry and ready to receive RPCs.
OnEntityPropertyPatch carries the target Guid and profile. The client resolves the local Avatar first, then the current Space and its members.
The Game encodes the Observer patch once per changed entity and reuses it across recipients. NPCs and Stubs do not participate.
The entry flow explicitly synchronizes dirty properties to the Owner and current observers before calling OnAfterEnterSpace.
Ordinary entry synchronizes after setting Space properties and publishing membership, including AOI registration for MMO.
Migration entry waits until the Gate route is committed and the target reaches Completed.
OnAfterEnterSpace still rejects pending dirty properties with an exception, then creates the entry snapshots directly.
The callback itself does not flush or clear dirty properties.
Migration snapshot preparation still synchronizes pending state before taking its snapshot.
OnAfterEnterSpace creates and sends the entry snapshot once; send failures are ignored, without a pending notification queue or retries.
Migration synchronizes dirty state before leaving, then freezes source writes and synchronizes remaining Owner state before taking its snapshot.
The target continues the source sequence. During rollback, pending state is synchronized before the restored Owner snapshot.
The model synchronizes current state; it does not preserve every intermediate transition, cross-property event order, or a reconnect replay history.

A scalar payload is limited to 1 MiB, an entity packet to 4 MiB, and depth to 16.
The dirty set uses a conservative one-packet budget (4 MiB minus header/count), with at most 65535 distinct property paths.
Wire-size checks occur before assignment and replace the previous dirty size for that path; repeated writes do not accumulate budget.
Oversized pending state is rejected instead of split into batches.
Both KCP endpoints enqueue each application frame as an uninterrupted sequence of MSS-sized chunks; existing length framing reassembles it.
A partial enqueue failure closes the session so later frames cannot be parsed as a truncated predecessor.
The native engine and NativeBridge transport property packets as opaque byte arrays without ABI changes.

## Verification

Migration protocol tests cover the envelope round trip and mismatched command rejection.
RPC array tests cover generated entry calls and invalid array lengths; component tests cover typed ownership and lifecycle ordering.
Verify the framework solution, client solution and native engine after changing the shared transport or native API table.
