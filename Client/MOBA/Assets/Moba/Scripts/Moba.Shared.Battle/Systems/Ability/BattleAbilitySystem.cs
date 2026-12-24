using System;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>仅权威模拟注册。在本步全部指令处理后、常规移动前推进主动作。</summary>
    public sealed class BattleAbilitySystem : BattleSystem
    {
        private BattleEntitySystem _entities;
        private AbilityInstanceHandler _handler;

        /// <summary>每次出手提交后通知一次，命中和伤害结果由结算系统交付。</summary>
        public event Action<BattleHero, AbilityInstance> Released;

        protected override void OnInit()
        {
            _entities = Battle.GetSystem<BattleEntitySystem>();
            _handler = new AbilityInstanceHandler(Battle.GetSystem<BattleTargetingSystem>());
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var now = Battle.Time;
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is not BattleHero hero || !hero.Life.IsAlive) continue;
                if (_handler.Advance(hero, now) is AbilityInstance released)
                    Released?.Invoke(hero, released);
            }
        }

        protected override void OnUnInit()
        {
            Released = null;
            _handler = null;
            _entities = null;
        }
    }
}
