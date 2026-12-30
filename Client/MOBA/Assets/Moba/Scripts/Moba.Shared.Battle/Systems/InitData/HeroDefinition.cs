using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>同一英雄的多个席位共享四个能力定义，各自装配槽位和属性。</summary>
    public sealed class HeroDefinition : BattleUnitDefinition
    {
        public IReadOnlyDictionary<int, SummonDefinition> Summons { get; }

        public HeroDefinition(int id, in BattleEntityAttributeValues attributes, FixedPoint pathingRadius, Ability basicAttack,
            Ability skill1, Ability skill2, Ability skill3, BattleConflictRules conflictRules,
            IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> overrideAbilities, IReadOnlyDictionary<int, SummonDefinition> summons = null)
            : base(id, attributes, pathingRadius, basicAttack, skill1, skill2, skill3, conflictRules, overrideAbilities, BattleUnitMovementMode.Ground)
        {
            Summons = summons ?? new Dictionary<int, SummonDefinition>();
        }
    }
}
