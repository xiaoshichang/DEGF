using System;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Share;
using DE.Client.Entities;
using DE.Share.Network;

namespace Assets.Scripts.DE.Client.Framework
{
    public partial class AuthSystem
    {
        public bool SendAvatarMovement(AvatarMovementState state)
        {
            var player = _CurrentAccountInfo?.Avatar;
            if (!IsAuthenticated || player == null || !player.IsSpaceEntryComplete || player.SpaceCmpt.Space == null
                || player.SpaceCmpt.Space.Guid != state.SpaceId || NetworkManager.Instance?.IsConnected != true)
            {
                return false;
            }
            byte[] payload = AvatarMovementProtocol.SerializeReport(state);
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.AvatarMovementReportNtf, (uint)payload.Length).Serialize();
            var frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            NetworkManager.Instance.Send(frame);
            // 本人没有普通姿态回显，以本次已发送姿态作为数据基准，避免站定后重复上报。
            player.TransformCmpt.RecordReportedMovement(state.Position, state.Rotation);
            return true;
        }

        private void _HandleAvatarMovement(uint messageId, byte[] payload)
        {
            var player = _CurrentAccountInfo?.Avatar;
            if (!IsAuthenticated || player == null || !player.IsSpaceEntryComplete)
            {
                return;
            }
            bool correction = messageId == (uint)MessageDef.MessageID.CS.AvatarMovementCorrectionNtf;
            AvatarMovementState state;
            bool valid = correction ? AvatarMovementProtocol.TryDeserializeReport(payload, out state)
                : AvatarMovementProtocol.TryDeserializeState(payload, out state);
            if (!valid)
            {
                return;
            }
            var space = player.SpaceCmpt.Space;
            if (space == null || space.Guid != state.SpaceId)
            {
                return;
            }
            ClientAvatarEntity target = player;
            if (!correction)
            {
                if (state.EntityId == player.Guid || !space.Entities.TryGetValue(state.EntityId, out var entity)
                    || !(entity is ClientAvatarEntity avatar) || !avatar.IsInitialized)
                {
                    return;
                }
                target = avatar;
            }
            target.TransformCmpt.ApplyMovement(state.Position, state.Rotation, correction);
        }
    }
}
