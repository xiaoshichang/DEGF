# Active client logout

## Ownership and normal flow

`AuthSystem.Logout()` enters `LoggingOut`, suspends player input and world dispatch, and sends a fresh LogoutId to the current Gate.
Retries reuse this identity. Gate derives the Avatar and session from the actual connection and installs an account-scoped barrier.
Other accounts continue normally. The Login service retains its fixed Account-to-Gate mapping.

Gate checks the barrier before creating or reusing a login reservation and again when handling LoginReq.
The HTTP reservation response is 409 / `logout_in_progress`; the established login response uses 409 / `LogoutInProgress`.
Existing reservation tokens cannot bypass the second check. After logout is accepted, a newer login cannot replace the outgoing session.
Before acceptance, the normal newer-session takeover wins and the stale session cannot log out that Avatar.

Game waits for an existing migration to finish, then stops the Avatar's activity and snapshots Persistent properties.
With DB enabled, the snapshot must be acknowledged by MongoDB before Game leaves the Space, unregisters the Avatar and runs
`UnInitializeEntity()`. Only successful completion of all lifecycle phases publishes `AvatarLogoutResult(200)`.
Gate then clears its Avatar/account/session route, replies to the client and closes the old connection after a two-second grace period.

The logout path suppresses the ordinary `AvatarRouteRemoved` notification because that notification otherwise disconnects the client
before its logout response. Ordinary disconnect and new-login takeover retain their previous behavior and do not destroy the Avatar.

## Wire format

| Message | ID | Payload |
| --- | --- | --- |
| LogoutReq | CS 0x0001000A | version u16, reserved u16, LogoutId Guid; 20 bytes |
| LogoutRsp | CS 0x0001000B | request fields followed by status i32; 24 bytes |

Payload version is 1, reserved must be zero, and LogoutId must be nonempty. Integers use the existing big-endian encoding;
Guid uses the existing Guid byte representation. Statuses are 200 complete, 202 pending, 409 stale and 503 save/dispatch failure.
Gate/Game use SystemCommand kinds 6 / 7 with version-1 JSON containing LogoutId, ClientSessionId and StatusCode.
The native bridge dynamically binds the two new managed entries; the NativeApiTable layout is unchanged.

## Persistence and quiescence

`ServerAvatarEntity.IsLoggingOut` blocks framework RPC execution, movement, space requests and further teleports.
`OnBeforeLogout()` is the business hook for stopping timers and asynchronous work and settling persistent business state.
After it returns, generated property writes are frozen. Leave and lifecycle cleanup must only release runtime relationships/resources;
business changes requiring persistence belong before snapshot creation.

The server-only Persistent profile selects exactly EntityPropertyFlag.Persistent, including SnapshotOnly pose values.
It requires the complete selected property tree and matching Guid, excludes client session and migration state, and has no Patch mode.
Its snapshot sequence is zero and does not restore the property synchronization sequence.

MongoDB collection `avatars` stores `_id` as the Avatar Guid D string, schemaVersion=1, binary snapshot, savedAtUtc and lastLogoutId.
Writes use majority acknowledgement. An internal persistent server-only PersistenceToken travels with migration snapshots and saves.
Each logout captures the previous token, writes its own LogoutId into the snapshot and conditionally advances lastLogoutId from
the previous token or the same LogoutId. This permits idempotent retries while rejecting delayed writes from earlier logouts.
A driver timeout therefore cannot allow an old write to overwrite a later session's committed save.

New Avatar creation loads the document asynchronously, then posts back to the Game I/O thread and restores properties between
PreInitialize and Initialize. Missing documents create a new character; invalid documents fail login without overwriting the save.
The latest pending login replaces an earlier pending request. A matching detach received during loading prevents that dead session
from being attached after the read completes. Initialization failure cleans the partially initialized entity.

## Migration and failure handling

Gate retains the logout request while Start/End rendezvous and successful SourceInputDrained complete. It sends logout to the final
Game after MigrationOver and the existing queued inputs, on the same ordered connection. If Start has not reached Gate yet,
Game replies pending rather than destroying a Ghost or Teleporting Avatar. Gate dispatches again after the handoff.
This does not add migration retries, recovery or change Real/Ghost/Teleporting roles.

Save failure preserves the frozen Avatar, immutable snapshot and Gate barrier. Game retries every five seconds without overlapping
save tasks; a connected client may request an earlier retry with the same LogoutId. Accepted logout continues after client disconnect.
Local dispatch failures and completed-result publication failures are also retried every five seconds. Lifecycle exceptions propagate
and do not publish success. Node failure/restart recovery remains outside this feature.

With DB disabled, saving is explicitly skipped and normal leave/destruction proceeds. No persistent read occurs on subsequent login.

## Client cleanup

Logout completion, disconnect or a 30-second local wait timeout queues a return to login. Timeout/disconnect is marked unconfirmed
and does not cancel the server operation. ApplicationRoot processes the request after network callbacks unwind.
It stops systems and Loading scheduling, cleans the player and all retained spaces/observers, releases scene/model resources,
clears panels and the old connection, and creates a new GameInstance through the registered gameplay factory.
Application-level asset, UI, data and logging services and discovered entity mappings are retained.
The Demo MainPanel provides Logout / Retry logout controls; LoginPanel displays an unconfirmed-exit reason when applicable.

## Verification

Per AGENTS.md, this change uses compile verification only; no tests are added or run.
The server framework, Unity-generated client solution and native engine are compiled. If the current cluster locks standard binaries,
use `-p:BaseOutputPath=bin/LogoutValidation/` for Framework.sln and a temporary MSBuild TargetName for the engine.
The generated EntityPropertySG analyzer is synchronized to Assets/Plugins while preserving its meta file.

Verified on 2026-12-09:

- Framework.sln Debug with independent BaseOutputPath: succeeded, zero warnings and errors.
- Client/Demo/Demo.sln Debug: succeeded, zero warnings and errors.
- DEServer Debug with TargetName=DEServerLogoutValidation: compilation and linking succeeded.
- EntityPropertySG plugin SHA256 matches the built analyzer; git diff --check succeeded.

The current cluster was left running. Standard outputs are locked by its processes; no DB integration, Unity PlayMode or tests were run.
