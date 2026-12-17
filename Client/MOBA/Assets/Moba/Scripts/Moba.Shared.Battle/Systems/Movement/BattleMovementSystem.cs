using System;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>权威与预测实体共用寻路和移动。代理只接收已验证的权威状态。</summary>
    public sealed class BattleMovementSystem : BattleSystem, IBattleFixedTick
    {
        public const int DefaultSpeed = 7;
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

        /// <summary>驱动层在推进该帧前调用，执行者来自当前主控绑定。</summary>
        public void ProcessCommand(FixedFrameContext frame, BattleEntityId id, BattleInput input)
        {
            if (!_entities.TryGetEntity(id, out var entity) || entity is not BattleHero hero || !hero.IsSimulated)
            {
                return;
            }
            var position = hero.Transform.Position;
            if (input.CommandType == BattleMovementCodec.Stop && input.Payload.IsEmpty)
            {
                hero.Movement.SetPath(position, Array.Empty<FixedVector2>(), frame.FrameID);
            }
            else if (input.CommandType == BattleMovementCodec.Move && BattleMovementCodec.TryReadTarget(input.Payload.Span, out var target))
            {
                var path = _navigation.FindPath(position, target, hero.Collision.Radius);
                if (path.Length <= BattleMovementCodec.MaxCorners)
                {
                    hero.Movement.SetPath(position, path, frame.FrameID);
                }
            }
        }

        public void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleHero hero && hero.IsSimulated && hero.Movement.IsMoving)
                {
                    hero.Movement.Advance(hero.Transform, context.FrameID);
                }
            }
        }
    }
}
