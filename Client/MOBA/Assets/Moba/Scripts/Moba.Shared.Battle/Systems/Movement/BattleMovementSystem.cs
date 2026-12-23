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

        /// <summary>输入系统在移动积分前提交方向，执行者来自当前主控绑定。</summary>
        public void ProcessCommand(FixedFrameContext frame, BattleEntityId id, BattleInput input)
        {
            if (input.CommandType == BattleMovementCodec.MoveDirection && BattleMovementCodec.TryReadDirection(input.Payload.Span, out var x, out var y))
            {
                FindMovement(id)?.SetDirection(x, y);
            }
        }

        /// <summary>主控解绑或会话失效时清除旧控制者的移动。</summary>
        public void ClearMovement(BattleEntityId id) => FindMovement(id)?.Stop();

        private BattleMovementComponent FindMovement(BattleEntityId id) =>
            _entities.TryGetEntity(id, out var entity) && entity is BattleHero hero && hero.IsSimulated ? hero.Movement : null;

        public override void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleHero hero && hero.IsSimulated)
                {
                    hero.Movement.Advance(hero.Transform, _navigation, hero.Collision.Radius);
                }
            }
        }
    }
}
