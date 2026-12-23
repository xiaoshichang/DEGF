using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleTargetRelation { Enemy, Ally }

    /// <summary>观察者提供阵营与视野，搜索中心可以独立于观察者的位置。</summary>
    public readonly struct BattleTargetQuery
    {
        public BattleEntityId SourceId { get; }
        public FixedVector2 Center { get; }
        public FixedPoint Radius { get; }
        public BattleTargetRelation Relation { get; }
        public bool IncludeSelf { get; }

        public BattleTargetQuery(BattleEntityId sourceId, FixedVector2 center, FixedPoint radius,
            BattleTargetRelation relation, bool includeSelf = false)
        {
            SourceId = sourceId;
            Center = center;
            Radius = radius;
            Relation = relation;
            IncludeSelf = includeSelf;
        }

        public static BattleTargetQuery BasicAttack(BattleHero source)
        {
            var radius = FixedMath.Max(source.Abilities[AbilitySlot.BasicAttack].CastRange, source.Definition.ConflictRules.BasicAttackAcquireRange);
            return new BattleTargetQuery(source.Id, source.Transform.Position, radius, BattleTargetRelation.Enemy);
        }
    }
}
