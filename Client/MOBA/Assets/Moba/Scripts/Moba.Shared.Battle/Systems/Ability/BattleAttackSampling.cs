using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅用于表现的绝对时间采样。联机和回放都不依赖上一次渲染进度。</summary>
    public static class BattleAttackSampling
    {
        // 前摇到期后的首个逻辑步才出手，不能用未量化的配置时长提前越过出手姿势。
        public static double StepTime(FixedPoint time) =>
            ((time.Raw * BattleInstance.FrameRate + FixedPoint.Scale - 1) / FixedPoint.Scale) / (double)BattleInstance.FrameRate;

        public static double ClipProgress(FixedPoint start, FixedPoint windup, FixedPoint recovery,
            double seconds, double releasePoint)
        {
            double begin = StepTime(start);
            double release = StepTime(start + windup);
            if (seconds < release && release > begin)
            {
                return releasePoint * Math.Max(0, (seconds - begin) / (release - begin));
            }
            if (recovery == 0)
            {
                return releasePoint;
            }
            return releasePoint + (1 - releasePoint) * Math.Min(1, (seconds - release) / recovery.ToDouble());
        }

        public static FixedVector2 LinearProjectilePosition(in BattleProjectileState shot, float alpha) =>
            shot.Position + shot.Step * (FixedPoint)alpha;

        // 用全局 ID 关联相邻帧。目标可能已被别的攻击击杀，最后一步至多前进一个步长。
        public static FixedVector2 ProjectilePosition(in BattleProjectileState shot, in BattleWorldState next,
            FixedVector2 target, FixedPoint speed, float alpha)
        {
            var destination = next.TryProjectile(shot.Id, out var end) ? end.Position :
                FixedVector2.MoveTowards(shot.Position, target, speed / BattleInstance.FrameRate);
            return FixedVector2.Lerp(shot.Position, destination, (FixedPoint)alpha);
        }
    }
}
