using System;
using DE.Share.Foundation.Mathematics;

namespace DE.Share.Network
{
    /// <summary>空间内的权威姿态；上报的身份由 Gate 从连接取得，广播才携带 EntityId。</summary>
    public readonly struct AvatarMovementState
    {
        public AvatarMovementState(Guid spaceId, Guid entityId, Vector3 position, Quaternion rotation)
        {
            SpaceId = spaceId;
            EntityId = entityId;
            Position = position;
            Rotation = rotation;
        }

        public Guid SpaceId { get; }
        public Guid EntityId { get; }
        public Vector3 Position { get; }
        public Quaternion Rotation { get; }
    }

    /// <summary>
    /// 独立移动协议：Space Guid + XYZ + pitch/yaw/roll 弧度，广播额外携带 Entity Guid。
    /// float 使用大端 IEEE 754，Guid 沿用框架 ToByteArray 格式；无时间戳、序号或客户端速度。
    /// </summary>
    public static class AvatarMovementProtocol
    {
        public const int ReportWireSize = 40;
        public const int StateWireSize = 56;
        public const int ReportIntervalMilliseconds = 100;
        public const float ReportIntervalSeconds = ReportIntervalMilliseconds / 1000f;
        public const int BroadcastIntervalMilliseconds = 100;

        public static byte[] SerializeReport(AvatarMovementState state)
        {
            return Serialize(state, false);
        }

        public static byte[] SerializeState(AvatarMovementState state)
        {
            return Serialize(state, true);
        }

        public static bool TryDeserializeReport(byte[] data, out AvatarMovementState state)
        {
            return TryDeserialize(data, false, out state);
        }

        public static bool TryDeserializeState(byte[] data, out AvatarMovementState state)
        {
            return TryDeserialize(data, true, out state);
        }

        private static byte[] Serialize(AvatarMovementState state, bool includeEntity)
        {
            if (state.SpaceId == Guid.Empty || (includeEntity && state.EntityId == Guid.Empty)
                || !IsFinite(state.Position) || !IsFinite(state.Rotation) || !Quaternion.TryNormalize(state.Rotation, out var rotation))
            {
                throw new ArgumentException("A movement state requires a space, finite position and nonzero rotation.", nameof(state));
            }
            var bytes = new byte[includeEntity ? StateWireSize : ReportWireSize];
            Buffer.BlockCopy(state.SpaceId.ToByteArray(), 0, bytes, 0, 16);
            int offset = 16;
            if (includeEntity)
            {
                Buffer.BlockCopy(state.EntityId.ToByteArray(), 0, bytes, offset, 16);
                offset += 16;
            }
            WriteSingle(bytes, ref offset, state.Position.X);
            WriteSingle(bytes, ref offset, state.Position.Y);
            WriteSingle(bytes, ref offset, state.Position.Z);
            var angles = GetEulerAngles(rotation);
            WriteSingle(bytes, ref offset, angles.X);
            WriteSingle(bytes, ref offset, angles.Y);
            WriteSingle(bytes, ref offset, angles.Z);
            return bytes;
        }

        private static bool TryDeserialize(byte[] data, bool includeEntity, out AvatarMovementState state)
        {
            state = default;
            if (data == null || data.Length != (includeEntity ? StateWireSize : ReportWireSize))
            {
                return false;
            }
            var guidBytes = new byte[16];
            Buffer.BlockCopy(data, 0, guidBytes, 0, 16);
            var spaceId = new Guid(guidBytes);
            var entityId = Guid.Empty;
            int offset = 16;
            if (includeEntity)
            {
                Buffer.BlockCopy(data, offset, guidBytes, 0, 16);
                entityId = new Guid(guidBytes);
                offset += 16;
            }
            var position = new Vector3(ReadSingle(data, ref offset), ReadSingle(data, ref offset), ReadSingle(data, ref offset));
            var angles = new Vector3(ReadSingle(data, ref offset), ReadSingle(data, ref offset), ReadSingle(data, ref offset));
            if (spaceId == Guid.Empty || (includeEntity && entityId == Guid.Empty) || !IsFinite(position) || !IsFinite(angles)
                || Math.Abs(angles.X) > Math.PI || Math.Abs(angles.Y) > Math.PI + 0.000001 || Math.Abs(angles.Z) > Math.PI + 0.000001)
            {
                return false;
            }
            state = new AvatarMovementState(spaceId, entityId, position, Quaternion.CreateFromYawPitchRoll(angles.Y, angles.X, angles.Z));
            return true;
        }

        // 与共享 Quaternion.CreateFromYawPitchRoll 的 Y * X * Z 组合保持一致；万向节锁时将 roll 归零。
        private static Vector3 GetEulerAngles(Quaternion rotation)
        {
            double sine = Math.Max(-1, Math.Min(1, 2 * ((double)rotation.W * rotation.X - (double)rotation.Y * rotation.Z)));
            double pitch = Math.Asin(sine);
            double yaw;
            double roll;
            if (Math.Abs(sine) > 0.9999999)
            {
                yaw = Math.Atan2(2 * ((double)rotation.W * rotation.Y - (double)rotation.X * rotation.Z),
                    1 - 2 * ((double)rotation.Y * rotation.Y + (double)rotation.Z * rotation.Z));
                roll = 0;
            }
            else
            {
                yaw = Math.Atan2(2 * ((double)rotation.X * rotation.Z + (double)rotation.W * rotation.Y),
                    1 - 2 * ((double)rotation.X * rotation.X + (double)rotation.Y * rotation.Y));
                roll = Math.Atan2(2 * ((double)rotation.X * rotation.Y + (double)rotation.W * rotation.Z),
                    1 - 2 * ((double)rotation.X * rotation.X + (double)rotation.Z * rotation.Z));
            }
            return new Vector3((float)pitch, (float)yaw, (float)roll);
        }

        private static bool IsFinite(Vector3 value)
        {
            return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z);
        }

        private static bool IsFinite(Quaternion value)
        {
            return IsFinite(value.X) && IsFinite(value.Y) && IsFinite(value.Z) && IsFinite(value.W);
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        private static void WriteSingle(byte[] bytes, ref int offset, float value)
        {
            uint bits = unchecked((uint)BitConverter.SingleToInt32Bits(value));
            bytes[offset++] = (byte)(bits >> 24);
            bytes[offset++] = (byte)(bits >> 16);
            bytes[offset++] = (byte)(bits >> 8);
            bytes[offset++] = (byte)bits;
        }

        private static float ReadSingle(byte[] bytes, ref int offset)
        {
            uint bits = ((uint)bytes[offset++] << 24) | ((uint)bytes[offset++] << 16) | ((uint)bytes[offset++] << 8) | bytes[offset++];
            return BitConverter.Int32BitsToSingle(unchecked((int)bits));
        }
    }
}
