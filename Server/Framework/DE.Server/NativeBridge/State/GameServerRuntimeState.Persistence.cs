using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DE.Server.Database;
using DE.Server.Entities;
using DE.Share.Rpc;

namespace DE.Server.NativeBridge
{
    public sealed partial class GameServerRuntimeState
    {
        private readonly Dictionary<Guid, AvatarLoadContext> _pendingAvatarLoads = new();
        private static readonly uint PendingDetachMethodId = RpcMethodId.Compute(nameof(ServerAvatarSessionComponent.OnAvatarClientDetached),
            new object[] { 0UL, AvatarClientDetachReason.Disconnected });

        private bool TryDetachPendingAvatarLoad(string sourceServerId, ServerRpcPayload rpc)
        {
            if (rpc.TargetKind != RpcTargetKind.ServerAvatarProxy || rpc.MethodId != PendingDetachMethodId
                || !_pendingAvatarLoads.TryGetValue(rpc.EntityId, out var context)
                || sourceServerId != context.Request.OwnerGateId || rpc.ClientSessionId != 0 || rpc.ArgsPayload?.Length != 12)
            {
                return false;
            }
            var reader = new RpcBinaryReader(rpc.ArgsPayload);
            ulong sessionId = reader.ReadUInt64();
            if (sessionId == context.Request.ClientSessionId)
            {
                context.Detached = true;
            }
            return true;
        }

        private bool BeginAvatarLoad(Guid avatarId, CreateAvatarCommand request)
        {
            if (_pendingAvatarLoads.TryGetValue(avatarId, out var pending))
            {
                if (request.OwnerGateId != pending.Request.OwnerGateId)
                {
                    return CompleteCreateAvatar(avatarId, request,
                        new CreateAvatarResult(false, 409, "Avatar is being loaded by another owner", Array.Empty<byte>()));
                }
                if (request.ClientSessionId >= pending.Request.ClientSessionId)
                {
                    // Gate already retired the old connection; only the latest session may attach after the read.
                    if (request.ClientSessionId > pending.Request.ClientSessionId)
                    {
                        pending.Detached = false;
                    }
                    pending.Request = request;
                }
                return true;
            }
            var context = new AvatarLoadContext { AvatarId = avatarId, Request = request };
            _pendingAvatarLoads.Add(avatarId, context);
            _ = LoadAvatarAsync(context);
            return true;
        }

        private async Task LoadAvatarAsync(AvatarLoadContext context)
        {
            byte[] snapshot = null;
            Exception failure = null;
            try
            {
                var database = _managedRuntimeState.DatabaseService;
                using (var cancellation = database.CreateOperationCancellation())
                {
                    snapshot = await AvatarPersistence.LoadAsync(database, context.AvatarId, cancellation.Token).ConfigureAwait(false);
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }
            if (!DEThreadDispatcher.Post(() => OnAvatarLoaded(context, snapshot, failure)))
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Cannot dispatch Avatar load completion, avatarId={context.AvatarId}.");
            }
        }

        private void OnAvatarLoaded(AvatarLoadContext context, byte[] snapshot, Exception failure)
        {
            if (_stopping || !_pendingAvatarLoads.TryGetValue(context.AvatarId, out var current) || !ReferenceEquals(current, context))
            {
                return;
            }
            _pendingAvatarLoads.Remove(context.AvatarId);
            if (context.Detached)
            {
                // The matching Gate detach arrived while no entity existed; never revive that dead session.
                return;
            }
            if (failure != null)
            {
                DELogger.Error(nameof(GameServerRuntimeState), $"Avatar persistence load failed, avatarId={context.AvatarId}: {failure}");
                CompleteCreateAvatar(context.AvatarId, context.Request,
                    new CreateAvatarResult(false, 503, "Avatar persistence load failed", Array.Empty<byte>()));
                return;
            }
            var result = ValidateAvatarClientAttach(context.AvatarId, context.Request)
                ?? CreateAvatarLocal(context.AvatarId, context.Request.OwnerGateId, snapshot);
            CompleteCreateAvatar(context.AvatarId, context.Request, result);
        }

        private sealed class AvatarLoadContext
        {
            internal Guid AvatarId;
            internal CreateAvatarCommand Request;
            internal bool Detached;
        }
    }
}
