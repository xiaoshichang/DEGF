using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>校验移动快照及其对应的手动方向。</summary>
    public static class BattleMovementCodec
    {
        public const int MaxCorners = 128;
        internal const int Precision = BattleNavigationMap.Precision;

        internal static bool InMap(FixedVector2 point) =>
            point.X >= -BattleNavigationMap.HalfExtent && point.X <= BattleNavigationMap.HalfExtent
            && point.Y >= -BattleNavigationMap.HalfExtent && point.Y <= BattleNavigationMap.HalfExtent;

        internal static bool IsValid(in BattleEntityMovementValues movement, in BattleMoveIntent move)
        {
            if (!move.IsValid || movement.Speed < 0)
            {
                return false;
            }
            return movement.Control switch
            {
                BattleMovementControl.Manual => !move.IsZero && movement.Remainder >= 0
                    && movement.Remainder < FixedPoint.FromRatio(BattleInstance.FrameRate, Precision),
                BattleMovementControl.None or BattleMovementControl.Chase => move.IsZero && movement.Remainder == 0,
                _ => false
            };
        }
    }
}
