using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>移动指令编解码与方向预测字段校验。</summary>
    public static class BattleMovementCodec
    {
        public const byte MoveDirection = 3;
        public const int MaxCorners = 128;
        internal const int Precision = 10000;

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

        internal static bool IsValid(in BattleMovementValues movement)
        {
            return ValidDirection(movement.DirectionX, movement.DirectionY) && movement.Speed >= 0
                && movement.Remainder >= 0 && movement.Remainder < FixedPoint.FromRatio(BattleInstance.FrameRate, Precision)
                && (movement.DirectionX != 0 || movement.DirectionY != 0 || movement.Remainder == 0);
        }
    }
}
