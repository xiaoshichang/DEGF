using System.Linq;

namespace DE.Server.NativeBridge
{
    public sealed partial class GateServerRuntimeState
    {
        private bool DeliverClientRpc(string sourceServerId, ServerRpcPayload rpc, bool allowMigrationBuffer = true)
        {
            if (!AvatarIdToAccount.TryGetValue(rpc.EntityId, out var account)
                || account.ClientSessionId == 0 || account.ClientSessionId != rpc.ClientSessionId)
            {
                return true;
            }
            if (IsAvatarLoggingOut(rpc.EntityId))
            {
                return true;
            }
            bool validSource = account.GameServerId == sourceServerId;
            if (_gateAvatarMigrations.TryGetValue(rpc.EntityId, out var migration))
            {
                validSource |= sourceServerId == migration.Message.SourceGameServerId || sourceServerId == migration.Message.TargetGameServerId;
            }
            if (!validSource || !_managedRuntimeState.GetGameServerIds().Contains(sourceServerId))
            {
                return false;
            }
            if (!account.LoginResponseSent)
            {
                return true;
            }
            if (rpc.DeliveryKind == ClientRpcDeliveryKind.WorldInitialization && account.ClientWorldReady)
            {
                return true;
            }
            // End-before-Start migration output keeps the bootstrap and following deltas in one FIFO.
            if (allowMigrationBuffer && TryBufferAvatarClientRpc(rpc.EntityId, sourceServerId, rpc.Serialize()))
            {
                return true;
            }
            if (rpc.DeliveryKind == ClientRpcDeliveryKind.Normal && !account.ClientWorldReady)
            {
                return true;
            }
            bool sent = NativeAPI.SendAvatarRpcToClient(account.ClientSessionId,
                RpcCaller.BuildAvatarRpcPayload(rpc.EntityId, rpc.MethodId, rpc.ArgsPayload));
            if (sent && rpc.DeliveryKind == ClientRpcDeliveryKind.WorldInitialization)
            {
                account.ClientWorldReady = true;
            }
            return sent;
        }
    }
}
