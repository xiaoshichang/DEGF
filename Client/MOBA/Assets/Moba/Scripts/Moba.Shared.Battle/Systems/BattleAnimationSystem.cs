using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>移动完成后更新动画。代理直接恢复快照，预测与权威模拟使用相同规则。</summary>
    internal sealed class BattleAnimationSystem : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context)
        {
            // 本步移动结果描述刚走完的路段，动画从该段起点开始。
            var startTime = FixedPoint.FromRatio((long)context.FrameID - 1, context.FrameRate);
            var entities = Battle.GetSystem<BattleEntitySystem>().Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleHero hero && hero.Movement.ShouldSimulate)
                {
                    // 复活当步可能再次死亡。权威端按确认时刻区分两次死亡，预测端保留快照动画。
                    if (!hero.Life.IsAlive)
                    {
                        if (hero.Life.LastDeath is BattleDeathRecord death)
                            hero.Animation.Update(BattleAnimationType.Death, death.Time);
                        continue;
                    }
                    // 顶墙时仍有主动移动，移速为零、禁止移动或追击结束时回到待机。
                    var type = hero.Movement.State.CanAdvance ? BattleAnimationType.Run : BattleAnimationType.Idle;
                    hero.Animation.Update(type, hero.Animation.Current.Type == BattleAnimationType.Death ? Battle.Time : startTime);
                }
            }
        }
    }
}
