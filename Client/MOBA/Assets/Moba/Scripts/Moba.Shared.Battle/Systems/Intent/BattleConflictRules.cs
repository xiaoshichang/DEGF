using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleOperation { Move, BasicAttack, Skill, Independent }
    public enum BattleIntentKind { None, BasicAttack, Skill }
    public enum BattleIntentConflict { Keep, Replace, Clear, Reject }
    public enum BattleActionConflict { Allow, Interrupt, Reject }
    public enum BattleExistingMovement { Continue, Suspend, Clear }
    public enum AbilityActivationGroup { Exclusive, Independent }
    public enum AbilityPhase { Windup, Charging, Holding, Channeling, Dashing, Recovery }

    [Flags]
    public enum AbilityTag
    {
        None = 0, Displacement = 1, Defense = 2, Channel = 4, Charge = 8,
        Toggle = 16, Cleanse = 32, EnhanceAttack = 64
    }

    /// <summary>按新操作读取一行。意图行决定旧请求去留，动作行决定正在执行的动作去留。</summary>
    public readonly struct BattleRuleRow<T> where T : struct, Enum
    {
        private readonly T _move, _basicAttack, _skill, _independent;

        public BattleRuleRow(T move, T basicAttack, T skill, T independent)
        {
            _move = move;
            _basicAttack = basicAttack;
            _skill = skill;
            _independent = independent;
        }

        public T this[BattleOperation operation] => operation switch
        {
            BattleOperation.Move => _move,
            BattleOperation.BasicAttack => _basicAttack,
            BattleOperation.Skill => _skill,
            BattleOperation.Independent => _independent,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    public readonly struct BattleActionRule
    {
        public BattleRuleRow<BattleActionConflict> Incoming { get; }
        public BattleExistingMovement ExistingMovement { get; }

        public BattleActionRule(BattleRuleRow<BattleActionConflict> incoming, BattleExistingMovement existingMovement)
        {
            Incoming = incoming;
            ExistingMovement = existingMovement;
        }
    }

    /// <summary>装载时逐字段合并完成。没有对应阶段时不提供动作行。</summary>
    public sealed class AbilityConflictRules
    {
        private readonly Dictionary<AbilityPhase, BattleActionRule> _actions;

        public AbilityActivationGroup ActivationGroup { get; }
        public AbilityTag Tags { get; }
        public BattleRuleRow<BattleIntentConflict> Intent { get; }

        public AbilityConflictRules(AbilityActivationGroup group, AbilityTag tags, BattleRuleRow<BattleIntentConflict> intent,
            Dictionary<AbilityPhase, BattleActionRule> actions)
        {
            ActivationGroup = group;
            Tags = tags;
            Intent = intent;
            _actions = new Dictionary<AbilityPhase, BattleActionRule>(actions);
        }

        public bool TryGetAction(AbilityPhase phase, out BattleActionRule action) => _actions.TryGetValue(phase, out action);
    }

    /// <summary>同一套静态配置创建的英雄共享一份规则。近战与远程普攻使用相同规则。</summary>
    public sealed class BattleConflictRules
    {
        private readonly Dictionary<int, AbilityConflictRules> _skills;
        public BattleRuleRow<BattleIntentConflict> EmptyIntent { get; }
        public AbilityConflictRules BasicAttack { get; }
        public FixedPoint BasicAttackAcquireRange { get; }
        public FixedPoint ChaseRepathInterval { get; }
        public FixedPoint ChaseRepathDistance { get; }

        public BattleConflictRules(BattleRuleRow<BattleIntentConflict> emptyIntent, AbilityConflictRules basicAttack,
            Dictionary<int, AbilityConflictRules> skills, FixedPoint basicAttackAcquireRange, FixedPoint chaseRepathInterval, FixedPoint chaseRepathDistance)
        {
            BasicAttackAcquireRange = basicAttackAcquireRange;
            ChaseRepathInterval = chaseRepathInterval;
            ChaseRepathDistance = chaseRepathDistance;
            EmptyIntent = emptyIntent;
            BasicAttack = basicAttack;
            _skills = new Dictionary<int, AbilityConflictRules>(skills);
        }

        public AbilityConflictRules this[Ability ability] =>
            ability.Type == AbilityType.BasicAttack ? BasicAttack : _skills[ability.Id];

        public BattleOperation Operation(Ability ability) => ability.Type == AbilityType.BasicAttack
            ? BattleOperation.BasicAttack
            : this[ability].ActivationGroup == AbilityActivationGroup.Independent ? BattleOperation.Independent : BattleOperation.Skill;
    }
}
