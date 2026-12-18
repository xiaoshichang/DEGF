using System;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>移动指令与移动组件的帧末数据。路径由换路帧标识，普通步进只写游标和积分状态。</summary>
    public static class BattleMovementCodec
    {
        public const byte MoveDirection = 3;
        public const int MaxCorners = 128;
        internal const int Precision = 10000;
        internal const int MaxStateBytes = 1 + 4 + 4 + 1 + 10 + 1 + 4 + 8 + 1 + MaxCorners * 8;

        private static bool ValidDirection(sbyte x, sbyte y) => x != sbyte.MinValue && y != sbyte.MinValue;

        public static byte[] WriteDirection(sbyte x, sbyte y)
        {
            if (!ValidDirection(x, y))
            {
                throw new ArgumentException("Expected direction components in [-127, 127].");
            }
            return new[] { unchecked((byte)x), unchecked((byte)y) };
        }

        public static bool TryReadDirection(ReadOnlySpan<byte> bytes, out sbyte x, out sbyte y)
        {
            if (bytes.Length != 2)
            {
                x = y = 0;
                return false;
            }
            x = unchecked((sbyte)bytes[0]);
            y = unchecked((sbyte)bytes[1]);
            return ValidDirection(x, y);
        }

        internal static bool InMap(FixedVector2 point) =>
            FixedMath.Abs(point.X) <= BattleNavigationMap.HalfExtent && FixedMath.Abs(point.Y) <= BattleNavigationMap.HalfExtent;

        internal static void WriteState(ref BattleWriter writer, in BattleMovementState state, bool full, ulong frameID)
        {
            writer.WriteByte((byte)state.Mode);
            writer.WriteFixedInt32(state.Remainder, Precision);
            writer.WriteFixedInt32(state.Speed, Precision);
            writer.WriteBool(state.IsBlocked);
            if (state.Mode == BattleMovementMode.Idle)
            {
                return;
            }
            if (state.Mode == BattleMovementMode.Direction)
            {
                writer.WriteByte(unchecked((byte)state.DirectionX));
                writer.WriteByte(unchecked((byte)state.DirectionY));
                return;
            }

            writer.WriteVarUInt64(state.PathID);
            writer.WriteByte((byte)state.NextCorner);
            writer.WriteFixedInt32(state.Traveled, Precision);
            if (full || state.PathID == frameID)
            {
                writer.WriteVector2Int32(state.PathStart, Precision);
                writer.WriteByte((byte)state.Path.Length);
                foreach (var corner in state.Path)
                {
                    writer.WriteVector2Int32(corner, Precision);
                }
            }
        }

        internal static bool TryReadState(ref BattleReader reader, ref BattleMovementState state, bool full, ulong frameID, FixedVector2 position)
        {
            var mode = (BattleMovementMode)reader.ReadByte();
            state.Remainder = reader.ReadFixedInt32(Precision);
            state.Speed = reader.ReadFixedInt32(Precision);
            state.IsBlocked = reader.ReadBool();
            if (state.Speed < 0 || state.Remainder < 0 || state.Remainder >= FixedPoint.FromRatio(BattleInstance.FrameRate, Precision))
            {
                return false;
            }
            switch (mode)
            {
                case BattleMovementMode.Idle:
                    if (state.Remainder != 0)
                    {
                        return false;
                    }
                    state.Stop();
                    return true;
                case BattleMovementMode.Direction:
                    // 零方向指令执行后已进入 Idle，方向移动快照只能携带非零向量。
                    if (!TryReadDirection(reader.ReadBytes(2), out var x, out var y) || (x == 0 && y == 0))
                    {
                        return false;
                    }
                    state.SetDirection(x, y);
                    return true;
                case BattleMovementMode.Path:
                    return TryReadPath(ref reader, ref state, full, frameID, position);
                default:
                    return false;
            }
        }

        private static bool TryReadPath(ref BattleReader reader, ref BattleMovementState state, bool full, ulong frameID, FixedVector2 position)
        {
            ulong pathID = reader.ReadVarUInt64();
            int next = reader.ReadByte();
            var traveled = reader.ReadFixedInt32(Precision);
            if (pathID == 0 || pathID > frameID || traveled < 0)
            {
                return false;
            }

            if (full || pathID == frameID)
            {
                var start = reader.ReadVector2Int32(Precision);
                int count = reader.ReadByte();
                if (!InMap(start) || count == 0 || count > MaxCorners || reader.Remaining < count * 8)
                {
                    return false;
                }
                var corners = new FixedVector2[count];
                for (int i = 0; i < count; ++i)
                {
                    corners[i] = reader.ReadVector2Int32(Precision);
                    if (!InMap(corners[i]) || corners[i] == (i == 0 ? start : corners[i - 1]))
                    {
                        return false;
                    }
                }
                state.SetPath(pathID, start, corners);
            }
            else if (pathID != state.PathID || next < state.NextCorner || (next == state.NextCorner && traveled < state.Traveled))
            {
                // 只有同一路径的连续差异可以沿用基准，禁止借用模拟实体上的路径。
                return false;
            }

            if (next >= state.Path.Length)
            {
                return false;
            }
            state.NextCorner = next;
            state.Traveled = traveled;

            // 位置和段内进度必须能从同一基准续算，不能用显示位置反推积分。
            var origin = state.SegmentOrigin;
            var target = state.Path[next];
            return traveled < FixedVector2.Distance(origin, target) && position == FixedVector2.MoveTowards(origin, target, traveled);
        }
    }
}
