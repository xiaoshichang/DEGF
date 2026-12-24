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
        public BattleActionComponent Action { get; } = new();
        public BattleAnimationComponent Animation { get; } = new();
        public BattleIntentComponent Intent { get; } = new();
        public BattleAttributeComponent Attributes { get; }
        public BattleResourceComponent Resources { get; } = new();
        public HeroDefinition Definition { get; }
        public BattleAbilityComponent Abilities { get; }

        public BattleHeroState CaptureState()
        {
            var state = new BattleHeroState();
            state.CaptureState(this);
            return state;
        }

        internal override void RestoreState(BattleFrameState frame)
        {
            ref readonly var state = ref frame.Heroes[Seat.SeatId - 1];
            state.Restore(this);
            Movement.RestoreControl(Intent.MoveIntent);
            Attributes.RestoreDerived(state.Attributes);
        }

        internal BattleHero(in HeroInitData hero) : base(hero.EntityId)
        {
            Seat = hero.Seat;
            Definition = hero.Definition;
            Attributes = new BattleAttributeComponent(hero.Attributes, Movement, Resources);
            Abilities = new BattleAbilityComponent(this);
            Transform = new BattleTransformComponent(hero.SpawnPosition, hero.SpawnDirection);
            Collision = new BattleCollisionComponent(hero.CollisionRadius);
        }

        /// <summary>资源与移动依赖基础属性，碰撞注册依赖出生姿态。</summary>
        protected override void OnInit()
        {
            AddComponent(Attributes);
            AddComponent(Resources);
            AddComponent(Abilities);
            AddComponent(Transform);
            AddComponent(Collision);
            AddComponent(Intent);
            AddComponent(Action);
            AddComponent(Movement);
            AddComponent(Animation);
        }
    }
}
