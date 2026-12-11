using System.Linq;
using DE.Server.Entities;

namespace DE.Server.NativeBridge
{
    public sealed partial class GateServerRuntimeState
    {
        public bool HandleSystemCommand(string sourceServerId, byte[] payload)
        {
            if (!SystemCommandPayload.TryDeserialize(payload, 0, payload?.Length ?? 0, out var command)
                || !_managedRuntimeState.GetGameServerIds().Contains(sourceServerId))
            {
                return false;
            }
            if (command.TargetServerId == _managedRuntimeState.ServerId)
            {
                switch (command.Kind)
                {
                case SystemCommandKind.AvatarLogoutResult:
                    return HandleAvatarLogoutResult(sourceServerId, command);
                case SystemCommandKind.AvatarMigration:
                    return HandleAvatarMigrationGateMessage(sourceServerId, command);
                case SystemCommandKind.CreateAvatarResponse:
                    return GameServerRuntimeState.TryReadCreateAvatarCommand(command, out var response)
                        && response.OriginServerId == _managedRuntimeState.ServerId
                        && HandleCreateAvatarRsp(sourceServerId, command.EntityId, response.ClientSessionId,
                            response.Success, response.StatusCode, response.Error, response.AvatarData);
                case SystemCommandKind.AvatarRouteRemoved:
                    if (AvatarIdToAccount.TryGetValue(command.EntityId, out var account)
                        && account.GameServerId == sourceServerId && !IsAvatarMigrating(command.EntityId) && !IsAvatarLoggingOut(command.EntityId)
                        && command.Data?.Length == 8
                        && account.LastClientSessionId <= System.Buffers.Binary.BinaryPrimitives.ReadUInt64BigEndian(command.Data))
                    {
                        if (account.ClientSessionId != 0)
                        {
                            NativeAPI.ActiveDisconnectClient(account.ClientSessionId);
                        }
                        ClearAvatarAccount(account);
                    }
                    return true;
                default:
                    return false;
                }
            }
            if (!_managedRuntimeState.GetGameServerIds().Contains(command.TargetServerId))
            {
                return false;
            }
            if (command.Kind == SystemCommandKind.AvatarMigration)
            {
                if (!AvatarMigrationProtocol.TryDeserialize(command, out var migration)
                    || migration.GateServerId != _managedRuntimeState.ServerId)
                {
                    return false;
                }
                var isTransfer = migration.Command == AvatarMigrationCommand.TeleportToGame
                    && sourceServerId == migration.SourceGameServerId && command.TargetServerId == migration.TargetGameServerId;
                var isResult = migration.Command == AvatarMigrationCommand.TeleportResult
                    && sourceServerId == migration.TargetGameServerId && command.TargetServerId == migration.SourceGameServerId;
                if (!isTransfer && !isResult)
                {
                    return false;
                }
            }
            if (command.Kind == SystemCommandKind.CreateEntity
                && (!RemoteEntityCaller.TryReadCommand(command, out var creation) || creation.OriginServerId != sourceServerId))
            {
                return false;
            }
            if (command.Kind == SystemCommandKind.CreateAvatar
                && (!GameServerRuntimeState.TryReadCreateAvatarCommand(command, out var request) || request.OriginServerId != sourceServerId
                    || request.ClientSessionId != 0 || !string.IsNullOrEmpty(request.OwnerGateId)))
            {
                return false;
            }
            return NativeAPI.SendSystemCommandToServer(command.TargetServerId, payload);
        }
    }
}
