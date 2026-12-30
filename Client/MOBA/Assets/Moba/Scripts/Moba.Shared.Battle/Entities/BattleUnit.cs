using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>共享技能、Buff 和行动状态。发出指令的控制器由对局独立管理。</summary>
    public abstract class BattleUnit : BattleEntity
    {
        public int TeamId { get; }
        public BattleEntityTransformComponent Transform { get; }
        public BattleEntityCollisionComponent Collision { get; }
        public BattleEntityMovementComponent Movement { get; } = new();
        public BattleEntityActionComponent Action { get; } = new();
        public BattleEntityAnimationComponent Animation { get; } = new();
        public BattleUnitIntentComponent Intent { get; } = new();
        public BattleEntityAttributeComponent Attributes { get; }
        public BattleEntityLifeComponent Life { get; } = new();
        public BattleEntityShieldComponent Shield { get; } = new();
        public BattleEntityResourceComponent Resources { get; } = new();
        public BattleUnitDefinition Definition { get; }
        public BattleUnitAbilityComponent Abilities { get; }
        public BattleUnitBuffComponent Buffs { get; } = new();
        public BattleControlArbiter Controls { get; } = new();

        protected BattleUnit(BattleEntityId id, int teamId, BattleUnitDefinition definition, FixedVector2 position, FixedVector2 direction,
            BattleEntityAttributeValues? initial = null)
            : base(id)
        {
            TeamId = teamId;
            Definition = definition;
            Attributes = new BattleEntityAttributeComponent(initial ?? definition.Attributes, Movement, Resources);
            Abilities = new BattleUnitAbilityComponent(this);
            Transform = new BattleEntityTransformComponent(position, direction);
            Collision = new BattleEntityCollisionComponent(definition.Attributes.CollisionRadius);
        }

        /// <summary>资源与移动依赖基础属性，碰撞注册依赖出生姿态。</summary>
        protected override void OnInit()
        {
            AddComponent(Attributes);
            AddComponent(Life);
            AddComponent(Shield);
            AddComponent(Resources);
            AddComponent(Abilities);
            AddComponent(Buffs);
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
