using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BehaviorKind { AutoAttack, Priority }

    public sealed class BehaviorDefinition
    {
        public BehaviorKind Kind { get; }
        private readonly BehaviorDefinition[] _children;

        public BehaviorDefinition(BehaviorKind kind, params BehaviorDefinition[] children)
        {
            Kind = kind;
            _children = (BehaviorDefinition[])children.Clone();
        }

        internal IAIBehavior Create() => Kind == BehaviorKind.AutoAttack
            ? new AutoAttackBehavior()
            : new PriorityBehavior(Array.ConvertAll(_children, child => child.Create()));

        internal void Hash(Action<long> add)
        {
            add((int)Kind);
            add(_children.Length);
            foreach (var child in _children)
            {
                child.Hash(add);
            }
        }
    }

    public sealed class SummonDefinition : BattleUnitDefinition
    {
        public BehaviorDefinition Behavior { get; }

        public SummonDefinition(int id, in BattleEntityAttributeValues attributes, FixedPoint pathingRadius, Ability basicAttack,
            Ability skill1, Ability skill2, Ability skill3, BattleConflictRules rules,
            IReadOnlyDictionary<(AbilitySlot Slot, int AbilityId), Ability> overrides, BattleUnitMovementMode mode, BehaviorDefinition behavior)
            : base(id, attributes, pathingRadius, basicAttack, skill1, skill2, skill3, rules, overrides, mode)
        {
            Behavior = behavior;
        }
    }
}
