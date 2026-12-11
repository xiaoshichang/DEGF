using System;
using System.Linq;
using Assets.Scripts.DE.Share;
using DE.Server.Entities;
using DE.Share.Network;

namespace DE.Server.NativeBridge
{
    public sealed partial class GateServerRuntimeState
    {
        public bool HandleClientAvatarMovement(ulong clientSessionId, byte[] payload)
        {
            if (!AvatarMovementProtocol.TryDeserializeReport(payload, out _))
            {
                return false;
            }
            if (!ClientSessionIdToAvatarId.TryGetValue(clientSessionId, out var avatarId)
                || !AvatarIdToAccount.TryGetValue(avatarId, out var account) || account.ClientSessionId != clientSessionId
                || !account.ClientWorldReady || string.IsNullOrEmpty(account.GameServerId))
            {
                return true;
            }
            if (IsAvatarMigrating(avatarId) || IsAvatarLoggingOut(avatarId))
            {
                return true;
            }
            var message = new AvatarMovementEnvelope
            {
                Kind = AvatarMovementKind.Report,
                AvatarId = avatarId,
                ClientSessionId = clientSessionId,
                Data = payload,
            };
            byte[] envelope = message.Serialize();
            return NativeAPI.SendAvatarMovementToServer(account.GameServerId, envelope);
        }

        public bool HandleServerAvatarMovement(string sourceServerId, byte[] payload)
        {
            if (!_managedRuntimeState.GetGameServerIds().Contains(sourceServerId)
                || !AvatarMovementEnvelope.TryDeserialize(payload, out var message) || message.Kind == AvatarMovementKind.Report)
            {
                return false;
            }
            return DeliverClientMovement(sourceServerId, message);
        }

        private bool DeliverClientMovement(string sourceServerId, AvatarMovementEnvelope message)
        {
            if (!AvatarIdToAccount.TryGetValue(message.AvatarId, out var account)
                || account.ClientSessionId == 0 || account.ClientSessionId != message.ClientSessionId
                || IsAvatarMigrating(message.AvatarId) || IsAvatarLoggingOut(message.AvatarId))
            {
                return true;
            }
            if (account.GameServerId != sourceServerId || !_managedRuntimeState.GetGameServerIds().Contains(sourceServerId)
                || message.Kind == AvatarMovementKind.Report)
            {
                return false;
            }
            if (!account.LoginResponseSent)
            {
                return true;
            }
            if (!account.ClientWorldReady)
            {
                return true;
            }
            uint id = message.Kind == AvatarMovementKind.State ? (uint)MessageDef.MessageID.CS.AvatarMovementNtf
                : (uint)MessageDef.MessageID.CS.AvatarMovementCorrectionNtf;
            return NativeAPI.SendAvatarMovementToClient(account.ClientSessionId, id, message.Data);
        }
    }
}
