using System;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>移动指令与移动组件的帧末数据。路径由换路帧标识，普通步进只写游标和积分状态。</summary>
    public static class BattleMovementCodec
    {
        public const byte Move = 1;
        public const byte Stop = 2;
        public const int MaxCorners = 128;
        internal const int Precision = 10000;
        internal const int MaxStateBytes = 10 + 1 + 3 * 4 + 1 + 8 + 1 + MaxCorners * 8;

        public static byte[] WriteTarget(FixedVector2 target)
        {
            var bytes = new byte[8];
            var writer = new BattleWriter(bytes);
            writer.WriteVector2Int32(target, Precision);
            return bytes;
        }

        internal static bool InMap(FixedVector2 point) =>
            FixedMath.Abs(point.X) <= BattleNavigationMap.HalfExtent && FixedMath.Abs(point.Y) <= BattleNavigationMap.HalfExtent;

        public static bool TryReadTarget(ReadOnlySpan<byte> bytes, out FixedVector2 target)
        {
            target = default;
            if (bytes.Length != 8)
            {
                return false;
            }
            var reader = new BattleReader(bytes);
            target = reader.ReadVector2Int32(Precision);
            return InMap(target);
        }

        internal static void WriteState(ref BattleWriter writer, in BattleMovementState state, bool full, ulong frameID)
        {
            writer.WriteVarUInt64(state.PathID);
            writer.WriteByte((byte)state.NextCorner);
            writer.WriteFixedInt32(state.Traveled, Precision);
            writer.WriteFixedInt32(state.Remainder, Precision);
            writer.WriteFixedInt32(state.Speed, Precision);
            writer.WriteBool(state.IsBlocked);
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
            ulong pathID = reader.ReadVarUInt64();
            int next = reader.ReadByte();
            var traveled = reader.ReadFixedInt32(Precision);
            var remainder = reader.ReadFixedInt32(Precision);
            var speed = reader.ReadFixedInt32(Precision);
            bool blocked = reader.ReadBool();
            if (pathID > frameID || traveled < 0 || speed < 0 || remainder < 0 || remainder >= FixedPoint.FromRatio(BattleInstance.FrameRate, Precision))
            {
                return false;
            }

            if (full || pathID == frameID)
            {
                var start = reader.ReadVector2Int32(Precision);
                int count = reader.ReadByte();
                if (!InMap(start) || count > MaxCorners || (pathID == 0 && count != 0) || reader.Remaining < count * 8)
                {
                    return false;
                }
                var corners = count == 0 ? Array.Empty<FixedVector2>() : new FixedVector2[count];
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
            else if (pathID != state.PathID || next < state.NextCorner)
            {
                // 只有同一路径的连续差异可以沿用基准，禁止借用模拟实体上的路径。
                return false;
            }

            if (next > state.Path.Length)
            {
                return false;
            }
            state.NextCorner = next;
            state.Traveled = traveled;
            state.Remainder = remainder;
            state.Speed = speed;
            state.IsBlocked = blocked;

            // 位置和段内进度必须能从同一基准续算，不能用显示位置反推积分。
            var origin = state.SegmentOrigin;
            if (next == state.Path.Length)
            {
                return traveled == 0 && position == origin;
            }
            var target = state.Path[next];
            return traveled < FixedVector2.Distance(origin, target) && position == FixedVector2.MoveTowards(origin, target, traveled);
        }
    }
}
