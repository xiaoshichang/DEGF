namespace Moba.Battle
{
    /// <summary>真人与 AI 共用同一种英雄。真人主控关系由双端驱动维护。</summary>
    public sealed class BattleHero : BattleEntity
    {
        public override BattleEntityType EntityType => BattleEntityType.Hero;

        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleSeat Seat { get; }

        public BattleTransformComponent Transform { get; }
        public BattleCollisionComponent Collision { get; }
        public BattleMovementComponent Movement { get; } = new();
        public BattleAttributeComponent AttributeComponent { get; }
        public BattleAttributeSet Attributes => AttributeComponent.Set;
        public BattleResourceComponent Resources { get; } = new();

        public BattleHeroState CaptureState() =>
            new BattleHeroState(Transform.Position, Transform.Direction, Movement.State, AttributeComponent.State);

        internal override void RestoreState(BattleFrameState frame)
        {
            ref readonly var state = ref frame.Heroes[Seat.SeatId - 1];
            AttributeComponent.RestoreState(state.Attributes);
            if (Transform.Position != state.Position)
            {
                // 复用位置变更通知，同步更新本局碰撞体。
                Transform.SetPosition(state.Position);
            }
            Transform.Direction = state.Direction;
            Movement.RestoreState(state.Movement);
        }

        internal BattleHero(in HeroInitData hero) : base(hero.EntityId)
        {
            Seat = hero.Seat;
            AttributeComponent = new BattleAttributeComponent(hero.Attributes, Movement, Resources);
            Transform = new BattleTransformComponent(hero.SpawnPosition, hero.SpawnDirection);
            Collision = new BattleCollisionComponent(hero.CollisionRadius);
        }

        /// <summary>资源与移动依赖基础属性，碰撞注册依赖出生姿态。</summary>
        protected override void OnInit()
        {
            AddComponent(AttributeComponent);
            AddComponent(Resources);
            AddComponent(Transform);
            AddComponent(Collision);
            AddComponent(Movement);
        }
    }
}
