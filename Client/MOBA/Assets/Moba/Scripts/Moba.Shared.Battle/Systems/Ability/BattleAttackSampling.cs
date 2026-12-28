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

        // 两端列表的索引可能不同。新弹在发射步才出现，消失前的最后一段插值到命中点。
        public static FixedVector2 ProjectilePosition(in BattleProjectileState shot, in BattleHeroState next,
            in BattleHeroState target, FixedPoint speed, float alpha)
        {
            for (int i = 0; i < next.ProjectileCount; ++i)
            {
                var end = next.Projectile(i);
                if (end.Id == shot.Id)
                {
                    return FixedVector2.Lerp(shot.Position, end.Position, (FixedPoint)alpha);
                }
            }
            // 目标可能被别的攻击击杀。最后一步只前进一个步长，避免远处的箭瞬移到尸体。
            var destination = FixedVector2.MoveTowards(shot.Position, target.Position, speed / BattleInstance.FrameRate);
            return FixedVector2.Lerp(shot.Position, destination, (FixedPoint)alpha);
        }
    }
}
