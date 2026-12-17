using System;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>M3 只由权威端推进移动。客户端在帧前应用姿态、路径，逻辑步内不重复移动。</summary>
    public sealed class BattleMovementSystem : BattleSystem, IBattleFixedTick
    {
        public const int Speed = 7;
        private readonly bool _simulate;
        private BattleNavigationSystem _navigation;
        private BattleEntitySystem _entities;

        internal BattleMovementSystem(bool simulate)
        {
            _simulate = simulate;
        }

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

        /// <summary>输入队列在推进该帧前调用。执行者来自服务端主控绑定。</summary>
        public void ProcessCommand(FixedFrameContext frame, BattleEntityId id, BattleInput input)
        {
            if (!_entities.TryGetEntity(id, out var entity) || entity is not BattleHero hero)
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
            if (!_simulate)
            {
                return;
            }
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is BattleHero hero && hero.Movement.IsMoving)
                {
                    hero.Movement.Advance(hero.Transform, Speed, context.FrameID);
                }
            }
        }
    }
}
