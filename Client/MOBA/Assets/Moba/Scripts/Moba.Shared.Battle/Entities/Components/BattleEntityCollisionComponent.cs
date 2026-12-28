using Collision2D;
using FixedNumerics;

namespace Moba.Battle
{
    public sealed class BattleEntityCollisionComponent : BattleEntityComponent
    {
        private BattleCollisionSystem _collision;
        private BattleEntityTransformComponent _transform;

        public FixedPoint Radius { get; private set; }

        public ColliderId ColliderId { get; private set; }

        internal BattleEntityCollisionComponent(FixedPoint radius)
        {
            Radius = radius;
        }

        /// <summary>在本局单位层注册圆形碰撞体。</summary>
        protected override void OnInit()
        {
            _collision = Owner.Battle.GetSystem<BattleCollisionSystem>();
            _transform = Owner.GetComponent<BattleEntityTransformComponent>();
            ColliderId = _collision.AddCollider(Owner.Id, ColliderShape2D.CreateCircle(Radius), _transform.Position, BattleCollisionSystem.UnitLayer);
            _transform.PositionChanging += SetPosition;
        }

        public bool Enabled { get; private set; } = true;

        internal void SetRadius(FixedPoint radius)
        {
            if (Radius == radius)
            {
                return;
            }
            _collision.SetShape(ColliderId, ColliderShape2D.CreateCircle(radius));
            Radius = radius;
        }

        internal void SetEnabled(bool enabled)
        {
            if (Enabled == enabled)
            {
                return;
            }
            _collision.SetEnabled(ColliderId, enabled);
            Enabled = enabled;
        }

        private void SetPosition(FixedVector2 position) => _collision.SetPosition(ColliderId, position);

        /// <summary>释放碰撞体以及对应的实体映射。</summary>
        protected override void OnUnInit()
        {
            if (_transform != null)
            {
                _transform.PositionChanging -= SetPosition;
                _transform = null;
            }
            _collision?.RemoveCollider(ColliderId);
            ColliderId = default;
            _collision = null;
        }
    }
}
