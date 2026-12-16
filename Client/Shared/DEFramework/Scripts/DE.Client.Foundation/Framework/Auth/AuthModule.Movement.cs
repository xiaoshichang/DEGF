using System;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Share;
using DE.Client.Entities;
using DE.Share.Network;

namespace Assets.Scripts.DE.Client.Framework
{
    public partial class AuthModule
    {
        public bool SendAvatarMovement(AvatarMovementState state)
        {
            if (!IsAuthenticated || _CurrentAccountInfo?.Avatar is not ClientPlayerAvatarWithMovement player || !player.IsSpaceEntryComplete
                || player.SpaceCmpt.Space is not ClientSpaceWithMovement space || space.Guid != state.SpaceId
                || NetworkModule.Instance?.IsConnected != true)
            {
                return false;
            }
            byte[] payload = AvatarMovementProtocol.SerializeReport(state);
            byte[] header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.AvatarMovementReportNtf, (uint)payload.Length).Serialize();
            var frame = new byte[header.Length + payload.Length];
            Buffer.BlockCopy(header, 0, frame, 0, header.Length);
            Buffer.BlockCopy(payload, 0, frame, header.Length, payload.Length);
            NetworkModule.Instance.Send(frame);
            // 本人没有普通姿态回显，以本次已发送姿态作为数据基准，避免站定后重复上报。
            player.TransformCmpt.RecordReportedMovement(state.Position, state.Rotation);
            return true;
        }

        private void _HandleAvatarMovement(uint messageId, byte[] payload)
        {
            if (!IsAuthenticated || _CurrentAccountInfo?.Avatar is not ClientPlayerAvatarWithMovement player || !player.IsSpaceEntryComplete
                || player.SpaceCmpt.Space is not ClientSpaceWithMovement space)
            {
                return;
            }
            bool correction = messageId == (uint)MessageDef.MessageID.CS.AvatarMovementCorrectionNtf;
            AvatarMovementState state;
            bool valid = correction ? AvatarMovementProtocol.TryDeserializeReport(payload, out state)
                : AvatarMovementProtocol.TryDeserializeState(payload, out state);
            if (valid)
            {
                space.ApplyMovement(player, state, correction);
            }
        }
    }
}
