using FixedTick;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>权威与预测实体共用方向和路径移动。代理只接收已验证的权威状态。</summary>
    public sealed class BattleMovementSystem : BattleSystem
    {
        private BattleNavigationSystem _navigation;
        private BattleEntitySystem _entities;

        protected override void OnInit()
        {
            _navigation = Battle.GetSystem<BattleNavigationSystem>();
            _entities = Battle.GetSystem<BattleEntitySystem>();
        }

        // 同一权威落点与阶段时钟驱动两端。移动前位置由 Movement.Advance 保留，供弹道相对扫掠。
        private void AdvanceDash(BattleHero hero, BattleActionState action)
        {
            var now = Battle.Time;
            if (now <= action.PhaseStartTime)
            {
                return;
            }
            var start = hero.Transform.Position;
            var query = _navigation.Query(hero.Definition.PathingRadius);
            var from = new NavPoint(start);
            var end = new NavPoint(action.Point);
            var remaining = action.PhaseStartTime + action.PhaseDuration - now;
            if (remaining > 0)
            {
                var previous = FixedPoint.FromRatio((long)Battle.CurrentFrameID, BattleInstance.FrameRate);
                var amount = (now - previous) / (remaining + now - previous);
                var next = query.Snap(from, new NavPoint(FixedVector2.Lerp(start, action.Point, amount)));
                if (query.CanMove(next, end))
                {
                    hero.Transform.SetPosition(next.Position);
                }
                return;
            }
            if (!query.CanMove(from, end))
            {
                hero.Action.End();
                return;
            }
            hero.Transform.SetPosition(action.Point);
            if (hero.SimulationMode == BattleEntitySimulationMode.Prediction)
            {
                hero.Action.PredictLanding(now);
                return;
            }
            var instance = hero.Action.Instance.Value;
            instance.Spec.Ability.Graph.Dash.Land(instance.Context);
            AbilityInstanceHandler.Recover(hero, instance, now);
        }

        protected override void OnUnInit()
        {
            _navigation = null;
            _entities = null;
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleHero hero && hero.Movement.ShouldSimulate)
                {
                    var action = hero.Action.Current;
                    hero.Movement.Advance(hero.Transform, _navigation, hero.Definition.PathingRadius);
                    if (action.Phase == AbilityPhase.Dashing && action.CommandSeq != 0)
                    {
                        AdvanceDash(hero, action);
                    }
                }
            }
        }
    }
}
