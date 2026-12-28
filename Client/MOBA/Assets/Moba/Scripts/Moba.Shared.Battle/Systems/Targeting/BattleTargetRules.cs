using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>单位锁定规则。范围命中、伤害免疫和地形通行各自独立。</summary>
    public static class BattleTargetRules
    {
        public static bool IsAlive(BattleHero hero) => hero.Life.IsAlive;
        public static bool IsAlly(BattleHero source, BattleHero target) => source.Seat.TeamId == target.Seat.TeamId;
        public static bool IsEnemy(BattleHero source, BattleHero target) => !IsAlly(source, target);

        // 当前英雄互见，尚无禁止锁定的技能状态。接入时保留观察者与被观察者的区别。
        public static bool IsVisible(BattleHero source, BattleHero target) => true;
        public static bool IsSelectable(BattleHero target) => IsAlive(target);

        internal static BattleTargetFailure CheckUnit(BattleHero source, BattleHero target, BattleTargetRelation relation, bool includeSelf)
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

        public static bool IsWithinRange(FixedVector2 center, FixedVector2 position, FixedPoint range) =>
            FixedVector2.WithinDistance(center, position, range);

        // 地图内坐标的万分位原值可直接用 long 比较平方和，避免定点乘法提前截断造成假平局。
        public static bool TryGetCandidateDistance(BattleHero source, BattleHero target, in BattleTargetQuery query, out long squared)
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
