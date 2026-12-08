using System;
using System.Buffers.Binary;
using DE.Share.Network;

namespace DE.Server.Entities
{
    internal enum AvatarMovementKind : byte
    {
        Report = 1,
        State = 2,
        Correction = 3,
    }

    /// <summary>仅内网携带连接身份；移动负载不包含 RPC 方法或参数，不经过 Ghost 转发。</summary>
    internal sealed class AvatarMovementEnvelope
    {
        private const int HeaderSize = 25;

        public AvatarMovementKind Kind;
        public Guid AvatarId;
        public ulong ClientSessionId;
        public byte[] Data;

        public byte[] Serialize()
        {
            if (AvatarId == Guid.Empty || ClientSessionId == 0 || Data == null
                || Kind < AvatarMovementKind.Report || Kind > AvatarMovementKind.Correction
                || Data.Length != (Kind == AvatarMovementKind.State ? AvatarMovementProtocol.StateWireSize : AvatarMovementProtocol.ReportWireSize))
            {
                throw new InvalidOperationException("Invalid Avatar movement envelope.");
            }
            var result = new byte[HeaderSize + Data.Length];
            result[0] = (byte)Kind;
            AvatarId.TryWriteBytes(result.AsSpan(1, 16));
            BinaryPrimitives.WriteUInt64BigEndian(result.AsSpan(17, 8), ClientSessionId);
            Data.CopyTo(result, HeaderSize);
            return result;
        }

        public static bool TryDeserialize(byte[] data, out AvatarMovementEnvelope envelope)
        {
            envelope = null;
            if (data == null || data.Length < HeaderSize || data[0] < (byte)AvatarMovementKind.Report
                || data[0] > (byte)AvatarMovementKind.Correction)
            {
                return false;
            }
            var kind = (AvatarMovementKind)data[0];
            int payloadSize = kind == AvatarMovementKind.State ? AvatarMovementProtocol.StateWireSize : AvatarMovementProtocol.ReportWireSize;
            var avatarId = new Guid(data.AsSpan(1, 16));
            ulong session = BinaryPrimitives.ReadUInt64BigEndian(data.AsSpan(17, 8));
            if (data.Length != HeaderSize + payloadSize || avatarId == Guid.Empty || session == 0)
            {
                return false;
            }
            var payload = data.AsSpan(HeaderSize, payloadSize).ToArray();
            bool valid = kind == AvatarMovementKind.State
                ? AvatarMovementProtocol.TryDeserializeState(payload, out _)
                : AvatarMovementProtocol.TryDeserializeReport(payload, out _);
            if (!valid)
            {
                return false;
            }
            envelope = new AvatarMovementEnvelope
            {
                Kind = kind,
                AvatarId = avatarId,
                ClientSessionId = session,
                Data = payload,
            };
            return true;
        }
    }

}
