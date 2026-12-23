using FixedTick;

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
                if (entities[i] is BattleHero hero && hero.IsSimulated)
                {
                    // 本人没有权威路径，保留快照位置和 Locomotion，直到手动接管。
                    if (hero.SimulationMode == BattleEntitySimulationMode.Prediction && hero.Movement.Control == BattleMovementControl.Chase)
                        continue;
                    hero.Movement.Advance(hero.Transform, _navigation, hero.Collision.Radius);
                }
            }
        }
    }
}
