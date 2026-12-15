using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Share;
using System.Security.Cryptography;
using System.Text;
using DE.Server.Entities;

namespace DE.Server.NativeBridge
{
    public sealed class AvatarAccount
    {
        public Guid AvatarId { get; set; }
        public string Account { get; set; } = string.Empty;
        public ulong ClientSessionId { get; set; }
        public ulong LastClientSessionId { get; set; }
        public bool ClientWorldReady { get; set; }
        public bool LoginResponseSent { get; set; }
        public string GameServerId { get; set; } = string.Empty;
        public bool CreateAvatarPending { get; set; }
        public Guid LastMigrationId { get; set; }
        public bool LastMigrationCommitted { get; set; }
    }

    public sealed partial class GateServerRuntimeState
    {
        private const int ReplacedByNewLoginStatusCode = 409;

        private readonly ManagedRuntimeState _managedRuntimeState;

        public GateServerRuntimeState(ManagedRuntimeState managedRuntimeState)
        {
            _managedRuntimeState = managedRuntimeState;
        }

        public Dictionary<Guid, AvatarAccount> AvatarIdToAccount { get; } = new();
        public Dictionary<ulong, Guid> ClientSessionIdToAvatarId { get; } = new();

        public int GetOnlineCount()
        {
            // Disconnected avatars can keep their route, including while a logout save is pending.
            var count = 0;
            foreach (var session in ClientSessionIdToAvatarId)
            {
                if (AvatarIdToAccount.TryGetValue(session.Value, out var account)
                    && account.ClientSessionId == session.Key && account.LoginResponseSent)
                {
                    count++;
                }
            }
            return count;
        }

        public Dictionary<string, Guid> AccountToAvatarId { get; } = new(StringComparer.Ordinal);

        public bool HandleAvatarLoginReq(ulong clientSessionId, string account)
        {
            var accountName = string.IsNullOrWhiteSpace(account)
                ? "account-" + Guid.NewGuid().ToString("N")
                : account.Trim();
            var avatarId = GenerateStableAvatarId(accountName);

            if (IsAccountLoggingOut(accountName))
            {
                return NativeAPI.SendAvatarLoginRsp(clientSessionId, avatarId, false, 409, "LogoutInProgress", Array.Empty<byte>());
            }

            if (AvatarIdToAccount.TryGetValue(avatarId, out var currentAccount)
                && clientSessionId <= currentAccount.LastClientSessionId)
            {
                return true;
            }

            if (AccountToAvatarId.TryGetValue(accountName, out var migratingAvatarId)
                && IsAvatarMigrating(migratingAvatarId))
            {
                return NativeAPI.SendAvatarLoginRsp(
                    clientSessionId,
                    migratingAvatarId,
                    false,
                    ReplacedByNewLoginStatusCode,
                    "Avatar migration is in progress",
                    Array.Empty<byte>()
                );
            }

            var createAvatarPending = false;
            var existingGameServerId = string.Empty;
            var lastMigrationId = Guid.Empty;
            var lastMigrationCommitted = false;
            if (AccountToAvatarId.TryGetValue(accountName, out var existedAvatarId)
                && AvatarIdToAccount.TryGetValue(existedAvatarId, out var existedAccount))
            {
                createAvatarPending = existedAccount.CreateAvatarPending;
                existingGameServerId = existedAccount.GameServerId;
                lastMigrationId = existedAccount.LastMigrationId;
                lastMigrationCommitted = existedAccount.LastMigrationCommitted;
                if (existedAccount.ClientSessionId != clientSessionId)
                {
                    if (existedAccount.ClientSessionId != 0)
                    {
                        NotifyAvatarClientDetached(existedAccount, AvatarClientDetachReason.ReplacedByNewLogin);
                    }

                    if (existedAccount.ClientSessionId != 0)
                    {
                        NativeAPI.SendAvatarLoginRsp(
                            existedAccount.ClientSessionId,
                            avatarId,
                            false,
                            ReplacedByNewLoginStatusCode,
                            "account logged in from another client",
                            Array.Empty<byte>()
                        );
                        ClientSessionIdToAvatarId.Remove(existedAccount.ClientSessionId);
                        NativeAPI.ActiveDisconnectClient(existedAccount.ClientSessionId);
                    }

                    DELogger.Info(
                        nameof(GateServerRuntimeState),
                        $"Kicked previous login session, account={accountName}, oldClientSessionId={existedAccount.ClientSessionId}, newClientSessionId={clientSessionId}, avatarId={avatarId}."
                    );
                }
            }

            var avatarAccount = new AvatarAccount
            {
                AvatarId = avatarId,
                Account = accountName,
                ClientSessionId = clientSessionId,
                LastClientSessionId = clientSessionId,
                GameServerId = existingGameServerId,
                CreateAvatarPending = createAvatarPending,
                LastMigrationId = lastMigrationId,
                LastMigrationCommitted = lastMigrationCommitted,
            };
            AvatarIdToAccount[avatarId] = avatarAccount;
            AccountToAvatarId[accountName] = avatarId;
            ClientSessionIdToAvatarId[clientSessionId] = avatarId;

            DELogger.Info(
                nameof(GateServerRuntimeState),
                $"Avatar login request accepted, account={accountName}, clientSessionId={clientSessionId}, avatarId={avatarId}."
            );

            if (avatarAccount.CreateAvatarPending)
            {
                DELogger.Info(
                    nameof(GateServerRuntimeState),
                    $"Rebound account to new client session while avatar creation is pending, account={accountName}, clientSessionId={clientSessionId}, avatarId={avatarId}."
                );
                return CreateAvatarRemote(avatarId);
            }

            return CreateAvatarRemote(avatarId);
        }

        public bool CreateAvatarRemote(Guid avatarId)
        {
            if (avatarId == Guid.Empty)
            {
                return NativeAPI.SendAvatarLoginRsp(0, Guid.Empty, false, 400, "avatar id is empty", Array.Empty<byte>());
            }

            AvatarIdToAccount.TryGetValue(avatarId, out var avatarAccount);
            var gameServerId = avatarAccount == null || string.IsNullOrWhiteSpace(avatarAccount.GameServerId)
                ? _managedRuntimeState.SelectGameServerId(avatarId)
                : avatarAccount.GameServerId;
            if (string.IsNullOrWhiteSpace(gameServerId))
            {
                var sent = TrySendLoginRspByAvatarId(avatarId, false, 503, "no game server is available");
                if (AvatarIdToAccount.TryGetValue(avatarId, out var failedAvatarAccount))
                {
                    DetachClientConnection(failedAvatarAccount);
                }

                return sent;
            }

            if (avatarAccount != null)
            {
                avatarAccount.GameServerId = gameServerId;
            }

            var createAvatarReqSent = GameServerRuntimeState.SendCreateAvatarCommand(
                gameServerId, avatarId, _managedRuntimeState.ServerId, avatarAccount == null ? 0 : avatarAccount.ClientSessionId);
            if (!createAvatarReqSent)
            {
                var loginRspSent = TrySendLoginRspByAvatarId(avatarId, false, 503, "failed to send create avatar request");
                if (avatarAccount != null)
                {
                    DetachClientConnection(avatarAccount);
                }

                return loginRspSent;
            }

            if (avatarAccount != null)
            {
                avatarAccount.CreateAvatarPending = true;
            }

            DELogger.Info(
                nameof(GateServerRuntimeState),
                $"Requested avatar creation, avatarId={avatarId}, gameServerId={gameServerId}."
            );
            return true;
        }

        public bool HandleCreateAvatarRsp(string sourceServerId, Guid avatarId, ulong clientSessionId, bool isSuccess, int statusCode, string error, byte[] avatarData)
        {
            if (!AvatarIdToAccount.TryGetValue(avatarId, out var avatarAccount))
            {
                DELogger.Warn(
                    nameof(GateServerRuntimeState),
                    $"Received CreateAvatarRsp for unknown avatarId={avatarId}, sourceServerId={sourceServerId}."
                );
                return false;
            }

            if (clientSessionId != 0 && avatarAccount.ClientSessionId != clientSessionId)
            {
                DELogger.Info(
                    nameof(GateServerRuntimeState),
                    $"Ignored stale CreateAvatarRsp, account={avatarAccount.Account}, avatarId={avatarId}, responseClientSessionId={clientSessionId}, currentClientSessionId={avatarAccount.ClientSessionId}, sourceServerId={sourceServerId}."
                );
                return true;
            }

            if (!avatarAccount.CreateAvatarPending || avatarAccount.GameServerId != sourceServerId || avatarAccount.ClientSessionId == 0)
            {
                return true;
            }

            avatarAccount.CreateAvatarPending = false;

            DELogger.Info(
                nameof(GateServerRuntimeState),
                $"Received avatar creation result, account={avatarAccount.Account}, clientSessionId={avatarAccount.ClientSessionId}, avatarId={avatarId}, success={isSuccess}, sourceServerId={sourceServerId}."
            );
            var sent = NativeAPI.SendAvatarLoginRsp(avatarAccount.ClientSessionId, avatarId, isSuccess, statusCode, error, avatarData);
            avatarAccount.LoginResponseSent = sent && isSuccess;
            if (!isSuccess || !sent)
            {
                NotifyAvatarClientDetached(avatarAccount, AvatarClientDetachReason.Disconnected);
                DetachClientConnection(avatarAccount);
            }

            return sent;
        }

        public bool HandleClientDisconnect(ulong clientSessionId)
        {
            if (!ClientSessionIdToAvatarId.TryGetValue(clientSessionId, out var avatarId))
            {
                return true;
            }

            ClientSessionIdToAvatarId.Remove(clientSessionId);
            if (_avatarLogouts.TryGetValue(avatarId, out var logout) && logout.Command.ClientSessionId == clientSessionId)
            {
                // Preserve the accepted identity and migration session until save/destruction finish.
                logout.Connected = false;
                return true;
            }
            if (!AvatarIdToAccount.TryGetValue(avatarId, out var avatarAccount)
                || avatarAccount.ClientSessionId != clientSessionId)
            {
                return true;
            }

            NotifyAvatarClientDetached(avatarAccount, AvatarClientDetachReason.Disconnected);

            DetachClientConnection(avatarAccount);

            DELogger.Info(
                nameof(GateServerRuntimeState),
                $"Detached avatar client and retained Game route, account={avatarAccount.Account}, "
                + $"clientSessionId={clientSessionId}, avatarId={avatarId}."
            );
            return true;
        }

        public bool HandleClientAvatarRpc(ulong clientSessionId, byte[] payload)
        {
            if (!ClientSessionIdToAvatarId.TryGetValue(clientSessionId, out var avatarId)
                || !AvatarIdToAccount.TryGetValue(avatarId, out var avatarAccount))
            {
                DELogger.Warn(
                    nameof(GateServerRuntimeState),
                    $"Received avatar RPC for unauthenticated clientSessionId={clientSessionId}."
                );
                return false;
            }

            if (avatarAccount.ClientSessionId != clientSessionId || !avatarAccount.ClientWorldReady)
            {
                return true;
            }

            if (IsAvatarLoggingOut(avatarId))
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(avatarAccount.GameServerId))
            {
                DELogger.Warn(
                    nameof(GateServerRuntimeState),
                    $"Received avatar RPC before game route is available, avatarId={avatarId}, clientSessionId={clientSessionId}."
                );
                return false;
            }

            if (!MessageDef.AvatarRpc.TryDeserialize(payload, 0, payload?.Length ?? 0, out var clientRpc))
            {
                return false;
            }
            var managedPayload = new ServerRpcPayload
            {
                Version = ServerRpcPayload.CurrentVersion,
                TargetKind = RpcTargetKind.ServerAvatarProxy,
                EntityId = avatarId,
                MethodId = clientRpc.MethodId,
                ArgsPayload = clientRpc.ArgsPayload,
                ClientSessionId = clientSessionId,
            }.Serialize();

            return TryBufferAvatarClientInput(avatarId, managedPayload)
                || NativeAPI.SendServerRpcToServer(avatarAccount.GameServerId, managedPayload);
        }

        public bool HandleServerAvatarRpc(string sourceServerId, byte[] payload)
        {
            // Keep the native entry for ABI stability, but never infer a session from the current connection.
            DELogger.Warn(nameof(GateServerRuntimeState), "Rejected unscoped legacy client Avatar RPC.");
            return false;
        }

        public bool HandleServerRpc(string sourceServerId, byte[] payload)
        {
            if (!ServerRpcPayload.TryDeserialize(payload, 0, payload == null ? 0 : payload.Length, out var serverRpc))
            {
                DELogger.Warn(nameof(GateServerRuntimeState), $"Received invalid server RPC payload, sourceServerId={sourceServerId}.");
                return false;
            }

            return HandleServerRpcRelay(sourceServerId, serverRpc, payload);
        }

        public void Uninitialize()
        {
            foreach (var context in _avatarLogouts.Values)
            {
                if (context.RetryTimer != 0)
                {
                    DETimer.CancelTimer(context.RetryTimer);
                }
            }
            _avatarLogouts.Clear();
            ClearGateAvatarImmigrations();
            AvatarIdToAccount.Clear();
            ClientSessionIdToAvatarId.Clear();
            AccountToAvatarId.Clear();
        }

        private bool TrySendLoginRspByAvatarId(Guid avatarId, bool isSuccess, int statusCode, string error)
        {
            if (!AvatarIdToAccount.TryGetValue(avatarId, out var avatarAccount))
            {
                return false;
            }

            return NativeAPI.SendAvatarLoginRsp(avatarAccount.ClientSessionId, avatarId, isSuccess, statusCode, error, Array.Empty<byte>());
        }

        private void ClearAvatarAccount(AvatarAccount avatarAccount)
        {
            if (avatarAccount == null)
            {
                return;
            }

            AvatarIdToAccount.Remove(avatarAccount.AvatarId);
            ClientSessionIdToAvatarId.Remove(avatarAccount.ClientSessionId);
            if (!string.IsNullOrWhiteSpace(avatarAccount.Account)
                && AccountToAvatarId.TryGetValue(avatarAccount.Account, out var avatarId)
                && avatarId == avatarAccount.AvatarId)
            {
                AccountToAvatarId.Remove(avatarAccount.Account);
            }
        }

        private void DetachClientConnection(AvatarAccount account)
        {
            ClientSessionIdToAvatarId.Remove(account.ClientSessionId);
            account.ClientSessionId = 0;
            account.ClientWorldReady = false;
            account.LoginResponseSent = false;
            account.CreateAvatarPending = false;
        }

        private bool NotifyAvatarClientDetached(AvatarAccount avatarAccount, AvatarClientDetachReason reason)
        {
            if (avatarAccount == null || string.IsNullOrWhiteSpace(avatarAccount.GameServerId))
            {
                return false;
            }

            var payload = RpcCaller.BuildServerRpcPayload(
                RpcTargetKind.ServerAvatarProxy,
                avatarAccount.AvatarId,
                avatarAccount.GameServerId,
                string.Empty,
                "OnAvatarClientDetached",
                new object[] { avatarAccount.ClientSessionId, reason }
            );

            return NativeAPI.SendServerRpcToServer(avatarAccount.GameServerId, payload);
        }

        private bool HandleServerRpcRelay(string sourceServerId, ServerRpcPayload serverRpc, byte[] payload)
        {
            if (serverRpc.TargetKind == RpcTargetKind.ClientAvatarProxy)
            {
                if (!string.IsNullOrEmpty(serverRpc.TargetServerId) && serverRpc.TargetServerId != _managedRuntimeState.ServerId)
                {
                    return false;
                }
                return DeliverClientRpc(sourceServerId, serverRpc);
            }
            if (serverRpc.TargetKind == RpcTargetKind.ServerStub || serverRpc.TargetKind == RpcTargetKind.ServerMailbox)
            {
                if (string.IsNullOrWhiteSpace(serverRpc.TargetServerId))
                {
                    DELogger.Warn(
                        nameof(GateServerRuntimeState),
                        $"Received server RPC without target server id, targetKind={serverRpc.TargetKind}, stubName={serverRpc.StubName}, entityId={serverRpc.EntityId}, sourceServerId={sourceServerId}."
                    );
                    return false;
                }

                return NativeAPI.SendServerRpcToServer(serverRpc.TargetServerId, payload);
            }

            if (serverRpc.TargetKind != RpcTargetKind.ServerAvatarProxy)
            {
                DELogger.Warn(
                    nameof(GateServerRuntimeState),
                    $"Received unsupported server RPC target kind {serverRpc.TargetKind} on gate, sourceServerId={sourceServerId}."
                );
                return false;
            }

            if (!AvatarIdToAccount.TryGetValue(serverRpc.EntityId, out var avatarAccount)
                || string.IsNullOrWhiteSpace(avatarAccount.GameServerId))
            {
                DELogger.Warn(
                    nameof(GateServerRuntimeState),
                    $"Received avatar proxy RPC for unknown avatar route, avatarId={serverRpc.EntityId}, sourceServerId={sourceServerId}."
                );
                return false;
            }


            return NativeAPI.SendServerRpcToServer(avatarAccount.GameServerId, payload);
        }

        private static bool TryReadAvatarIdFromPayload(byte[] payload, out Guid avatarId)
        {
            avatarId = Guid.Empty;
            if (payload == null || payload.Length < 20)
            {
                return false;
            }

            var avatarBytes = new byte[16];
            Buffer.BlockCopy(payload, 4, avatarBytes, 0, avatarBytes.Length);
            avatarId = new Guid(avatarBytes);
            return avatarId != Guid.Empty;
        }

        private static Guid GenerateStableAvatarId(string account)
        {
            var normalizedAccount = account == null ? string.Empty : account.Trim();
            var source = Encoding.UTF8.GetBytes("DEGF:Avatar:" + normalizedAccount);
            var hash = SHA256.HashData(source);
            var bytes = new byte[16];
            Buffer.BlockCopy(hash, 0, bytes, 0, bytes.Length);
            bytes[7] = (byte)((bytes[7] & 0x0F) | 0x40);
            bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
            return new Guid(bytes);
        }
    }
}
