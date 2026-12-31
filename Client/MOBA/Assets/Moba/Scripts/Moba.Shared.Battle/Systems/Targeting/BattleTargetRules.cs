using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>单位锁定规则。范围命中、伤害免疫和地形通行各自独立。</summary>
    public static class BattleTargetRules
    {
        public static bool IsAlive(BattleUnit unit) => unit.Life.IsAlive;
        public static bool IsAlly(BattleUnit source, BattleUnit target) => source.TeamId == target.TeamId;
        public static bool IsEnemy(BattleUnit source, BattleUnit target) => !IsAlly(source, target);

        public static bool IsVisible(BattleUnit source, BattleUnit target) =>
            IsAlly(source, target) || !target.Buffs.HasTag(BattleTags.State_Stealth) || target.Buffs.HasTag(BattleTags.State_Revealed);
        public static bool IsSelectable(BattleUnit target) => IsAlive(target) && !target.Buffs.HasTag(BattleTags.State_Untargetable);

        internal static BattleTargetFailure CheckUnit(BattleUnit source, BattleUnit target, BattleTargetRelation relation, bool includeSelf)
        {
            if (source == target && !includeSelf)
            {
                return BattleTargetFailure.InvalidTeam;
            }
            if (IsEnemy(source, target) != (relation == BattleTargetRelation.Enemy))
            {
                return BattleTargetFailure.InvalidTeam;
            }
            if (!IsSelectable(target))
            {
                return IsAlive(target) ? BattleTargetFailure.TargetNotSelectable : BattleTargetFailure.TargetDead;
            }
            if (!IsVisible(source, target))
            {
                return BattleTargetFailure.TargetNotVisible;
            }
            return BattleTargetFailure.None;
        }

        internal static FixedVector2 DisplacementEnd(BattleUnit unit, FixedVector2 end)
        {
            var start = unit.Transform.Position;
            var query = unit.Battle.GetSystem<BattleNavigationSystem>().Query(unit.Definition.PathingRadius);
            return end == start || query.TraceSegment(new NavPoint(start), new NavPoint(end), out var hit) ? end : hit.Position.Position;
        }

        public static bool IsWithinRange(FixedVector2 center, FixedVector2 position, FixedPoint range) =>
            FixedVector2.WithinDistance(center, position, range);

        // 地图内坐标的万分位原值可直接用 long 比较平方和，避免定点乘法提前截断造成假平局。
        public static bool TryGetCandidateDistance(BattleUnit source, BattleUnit target, in BattleTargetQuery query, out long squared)
        {
            squared = 0;
            if (CheckUnit(source, target, query.Relation, query.IncludeSelf) != BattleTargetFailure.None
                || !IsWithinRange(query.Center, target.Transform.Position, query.Radius))
            {
                return false;
            }

            var delta = target.Transform.Position - query.Center;
            squared = delta.X.Raw * delta.X.Raw + delta.Y.Raw * delta.Y.Raw;
            return true;
        }
    }
}
