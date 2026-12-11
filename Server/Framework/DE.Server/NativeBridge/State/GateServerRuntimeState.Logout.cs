using System;
using System.Collections.Generic;
using System.Text.Json;
using Assets.Scripts.DE.Share;

namespace DE.Server.NativeBridge
{
    public sealed partial class GateServerRuntimeState
    {
        private readonly Dictionary<Guid, GateLogoutContext> _avatarLogouts = new();

        public bool IsAccountLoggingOut(string account)
        {
            return AccountToAvatarId.TryGetValue(account?.Trim() ?? string.Empty, out var avatarId) && IsAvatarLoggingOut(avatarId);
        }

        private bool IsAvatarLoggingOut(Guid avatarId) => _avatarLogouts.ContainsKey(avatarId);

        public bool HandleClientLogout(ulong clientSessionId, byte[] payload)
        {
            if (!MessageDef.LogoutReq.TryDeserialize(payload, 0, payload?.Length ?? 0, out var request))
            {
                return false;
            }
            if (!ClientSessionIdToAvatarId.TryGetValue(clientSessionId, out var avatarId)
                || !AvatarIdToAccount.TryGetValue(avatarId, out var account) || account.ClientSessionId != clientSessionId
                || account.CreateAvatarPending || !account.LoginResponseSent)
            {
                return SendLogoutResponse(clientSessionId, request.LogoutId, 409);
            }
            if (_avatarLogouts.TryGetValue(avatarId, out var existing))
            {
                if (existing.Command.ClientSessionId != clientSessionId || existing.Command.LogoutId != request.LogoutId)
                {
                    return SendLogoutResponse(clientSessionId, request.LogoutId, 409);
                }
                // A failed save retries the same immutable snapshot on Game. Never create a second logout.
                existing.Sent = false;
                return DispatchPendingLogout(account);
            }
            var context = new GateLogoutContext
            {
                Command = new AvatarLogoutCommand { LogoutId = request.LogoutId, ClientSessionId = clientSessionId },
            };
            _avatarLogouts.Add(avatarId, context);
            // Existing migration queues and drain receipts must finish before the control command is sent.
            return DispatchPendingLogout(account);
        }

        private bool DispatchPendingLogout(AvatarAccount account)
        {
            if (!_avatarLogouts.TryGetValue(account.AvatarId, out var context) || context.Sent || IsAvatarMigrating(account.AvatarId))
            {
                return true;
            }
            if (context.RetryTimer != 0)
            {
                DETimer.CancelTimer(context.RetryTimer);
                context.RetryTimer = 0;
            }
            context.Sent = NativeAPI.SendSystemCommandToServer(account.GameServerId, new SystemCommandPayload
            {
                Version = SystemCommandPayload.CurrentVersion,
                Kind = SystemCommandKind.AvatarLogout,
                EntityId = account.AvatarId,
                TargetServerId = account.GameServerId,
                Data = JsonSerializer.SerializeToUtf8Bytes(context.Command),
            }.Serialize());
            if (!context.Sent)
            {
                if (context.Connected)
                {
                    SendLogoutResponse(context.Command.ClientSessionId, context.Command.LogoutId, 503);
                }
                context.RetryTimer = DETimer.AddTimer(5000, () =>
                {
                    context.RetryTimer = 0;
                    if (_avatarLogouts.TryGetValue(account.AvatarId, out var current) && ReferenceEquals(current, context))
                    {
                        DispatchPendingLogout(account);
                    }
                });
            }
            return true;
        }

        private bool HandleAvatarLogoutResult(string sourceServerId, SystemCommandPayload envelope)
        {
            if (!AvatarLogoutCommand.TryRead(envelope, out var result))
            {
                return false;
            }
            if (!_avatarLogouts.TryGetValue(envelope.EntityId, out var context)
                || !AvatarIdToAccount.TryGetValue(envelope.EntityId, out var account)
                || context.Command.LogoutId != result.LogoutId || context.Command.ClientSessionId != result.ClientSessionId
                || account.GameServerId != sourceServerId)
            {
                return true;
            }
            switch (result.StatusCode)
            {
            case 202:
                context.Sent = false;
                return DispatchPendingLogout(account);
            case 503:
                context.Sent = false;
                return !context.Connected || SendLogoutResponse(result.ClientSessionId, result.LogoutId, 503);
            case 200:
                if (IsAvatarMigrating(envelope.EntityId))
                {
                    return false;
                }
                // Only a completed save AND full entity cleanup release the account barrier.
                ClearAvatarAccount(account);
                if (context.RetryTimer != 0)
                {
                    DETimer.CancelTimer(context.RetryTimer);
                }
                _avatarLogouts.Remove(envelope.EntityId);
                if (context.Connected)
                {
                    SendLogoutResponse(result.ClientSessionId, result.LogoutId, 200);
                    // Leave time for KCP delivery; a delayed close identifies the original session only.
                    DETimer.AddTimer(2000, () => NativeAPI.ActiveDisconnectClient(result.ClientSessionId));
                }
                return true;
            default:
                return false;
            }
        }

        private static bool SendLogoutResponse(ulong sessionId, Guid logoutId, int statusCode)
        {
            return NativeAPI.SendAvatarMovementToClient(sessionId, (uint)MessageDef.MessageID.CS.LogoutRsp, new MessageDef.LogoutRsp
            {
                Version = MessageDef.LogoutRsp.CurrentVersion,
                LogoutId = logoutId,
                StatusCode = statusCode,
            }.Serialize());
        }

        private sealed class GateLogoutContext
        {
            internal AvatarLogoutCommand Command;
            internal bool Sent;
            internal bool Connected = true;
            internal ulong RetryTimer;
        }
    }
}
