namespace Moba.Battle
{
    /// <summary>真人与 AI 共用同一种英雄。真人主控关系由双端驱动维护。</summary>
    public sealed class BattleHero : BattleEntity
    {
        public override BattleEntityType EntityType => BattleEntityType.Hero;

        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleSeat Seat { get; }

        public BattleEntityTransformComponent Transform { get; }
        public BattleEntityCollisionComponent Collision { get; }
        public BattleEntityMovementComponent Movement { get; } = new();
        public BattleEntityActionComponent Action { get; } = new();
        public BattleEntityAnimationComponent Animation { get; } = new();
        public BattleHeroIntentComponent Intent { get; } = new();
        public BattleEntityAttributeComponent Attributes { get; }
        public BattleEntityLifeComponent Life { get; } = new();
        public BattleEntityShieldComponent Shield { get; } = new();
        public BattleEntityResourceComponent Resources { get; } = new();
        public HeroDefinition Definition { get; }
        public BattleHeroAbilityComponent Abilities { get; }
        public BattleControlArbiter Controls { get; } = new();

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
            Abilities.RestoreBasicAttack();
            Intent.RestoreAttack();
            Collision.SetRadius(state.CollisionRadius);
            Collision.SetEnabled(Life.IsAlive);
            Movement.RestoreControl(Intent.MoveIntent);
            Attributes.RestoreDerived(state.Attributes);
        }

        internal BattleHero(in HeroInitData hero) : base(hero.EntityId)
        {
            Seat = hero.Seat;
            Definition = hero.Definition;
            Attributes = new BattleEntityAttributeComponent(hero.Attributes, Movement, Resources);
            Abilities = new BattleHeroAbilityComponent(this);
            Transform = new BattleEntityTransformComponent(hero.SpawnPosition, hero.SpawnDirection);
            Collision = new BattleEntityCollisionComponent(hero.Attributes.CollisionRadius);
        }

        /// <summary>资源与移动依赖基础属性，碰撞注册依赖出生姿态。</summary>
        protected override void OnInit()
        {
            AddComponent(Attributes);
            AddComponent(Life);
            AddComponent(Shield);
            AddComponent(Resources);
            AddComponent(Abilities);
            AddComponent(Controls);
            AddComponent(Transform);
            AddComponent(Collision);
            AddComponent(Intent);
            AddComponent(Action);
            AddComponent(Movement);
            AddComponent(Animation);
        }
    }
}
