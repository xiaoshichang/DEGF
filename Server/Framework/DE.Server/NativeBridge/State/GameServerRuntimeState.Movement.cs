using System;
using System.Linq;
using DE.Server.Entities;
using DE.Share.Network;

namespace DE.Server.NativeBridge
{
    public sealed partial class GameServerRuntimeState
    {
        public bool HandleServerAvatarMovement(string sourceServerId, byte[] payload)
        {
            if (!AvatarMovementEnvelope.TryDeserialize(payload, out var message) || message.Kind != AvatarMovementKind.Report)
            {
                return false;
            }
            Avatars.TryGetValue(message.AvatarId, out var entity);
            // 移动是可替代的状态；Ghost、Teleporting 和已删除的源对象直接丢弃报告。
            if (entity is not ServerAvatarWithMovement avatar || !avatar.IsInitialized || avatar.IsLoggingOut
                || avatar.ImmigateCmpt.ImmigrationState != AvatarImmigrationState.Real)
            {
                return true;
            }
            if (sourceServerId != avatar.Proxy.BindingGate || !avatar.SessionCmpt.IsClientReady
                || avatar.SessionCmpt.ClientSessionId != message.ClientSessionId)
            {
                return true;
            }
            AvatarMovementProtocol.TryDeserializeReport(message.Data, out var state);
            // 切图前仍在途中的报告不属于目标空间，直接丢弃，不向新空间发送旧空间纠正。
            if (avatar.SpaceCmpt.CurrentSpace is not ServerSpaceWithMovement space || state.SpaceId != space.Guid)
            {
                return true;
            }
            if (!avatar.TransformCmpt.TryApplyClientMovement(state))
            {
                var correction = new AvatarMovementState(state.SpaceId, avatar.Guid,
                    avatar.TransformCmpt.Position, avatar.TransformCmpt.Rotation);
                return SendAvatarMovement(avatar, AvatarMovementKind.Correction, AvatarMovementProtocol.SerializeReport(correction));
            }
            return true;
        }

        internal void BroadcastAvatarMovement(ServerAvatarWithMovement avatar)
        {
            var agent = avatar.AOIAgentCmpt.Agent;
            var space = avatar.SpaceCmpt.CurrentSpace;
            if (space == null || agent == null || !CanPublishMovement(avatar))
            {
                return;
            }
            var state = new AvatarMovementState(space.Guid, avatar.Guid, avatar.TransformCmpt.Position, avatar.TransformCmpt.Rotation);
            byte[] data = AvatarMovementProtocol.SerializeState(state);
            foreach (var observer in agent.Observers.ToArray())
            {
                if (observer.Id != avatar.Guid && Avatars.TryGetValue(observer.Id, out var recipient)
                    && ReferenceEquals(recipient.SpaceCmpt.CurrentSpace, space) && CanReceiveMovement(recipient))
                {
                    SendAvatarMovement(recipient, AvatarMovementKind.State, data);
                }
            }
        }

        internal void CorrectAvatarMovement(ServerAvatarWithMovement avatar)
        {
            if (avatar.SpaceCmpt.CurrentSpace != null && CanReceiveMovement(avatar))
            {
                var state = new AvatarMovementState(avatar.SpaceCmpt.CurrentSpace.Guid, avatar.Guid,
                    avatar.TransformCmpt.Position, avatar.TransformCmpt.Rotation);
                SendAvatarMovement(avatar, AvatarMovementKind.Correction, AvatarMovementProtocol.SerializeReport(state));
            }
        }

        private static bool CanPublishMovement(ServerAvatar avatar)
        {
            return ServerEntity.CanSynchronizeAvatar(avatar)
                && avatar.ImmigateCmpt.ImmigrationState == AvatarImmigrationState.Real;
        }

        private static bool CanReceiveMovement(ServerAvatar avatar)
        {
            return CanPublishMovement(avatar) && avatar.SessionCmpt.IsClientReady;
        }

        private static bool SendAvatarMovement(ServerAvatar recipient, AvatarMovementKind kind, byte[] data)
        {
            var message = new AvatarMovementEnvelope
            {
                Kind = kind,
                AvatarId = recipient.Guid,
                ClientSessionId = recipient.SessionCmpt.ClientSessionId,
                Data = data,
            };
            return NativeAPI.SendAvatarMovementToServer(recipient.Proxy.BindingGate, message.Serialize());
        }
    }
}
