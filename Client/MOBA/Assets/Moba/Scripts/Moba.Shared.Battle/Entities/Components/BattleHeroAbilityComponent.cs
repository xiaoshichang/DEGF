using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>授予一个单位的能力槽。普攻直接读取当前属性，攻速变化后无需刷新定义或重建槽位。</summary>
    public sealed class AbilitySpec
    {
        private readonly BattleHero _owner;

        public BattleEntityId OwnerId => _owner.Id;
        public AbilitySlot Slot { get; }
        public Ability Ability { get; }
        public int AbilityId => Ability.Id;

        public FixedPoint CastRange => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackRange.CurrentValue : Ability.CastRange;
        public FixedPoint CastPointSeconds => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackWindupSeconds.CurrentValue : Ability.CastPointSeconds;

        public FixedPoint RecoverySeconds => Ability.RecoverySeconds;

        /// <summary>仅普攻有出手到出手的间隔。普通技能使用自己的冷却。</summary>
        public FixedPoint? AttackIntervalSeconds => Ability.Type == AbilityType.BasicAttack
            ? _owner.Attributes.AttackIntervalSeconds.CurrentValue : null;

        /// <summary>本槽两次出手之间的下限。开始前摇和取消动作都不修改它。</summary>
        public FixedPoint NextAttackTime => Slot == AbilitySlot.BasicAttack ? _owner.Abilities.NextAttackTime : default;

        public FixedPoint CooldownEnd { get; internal set; }

        internal bool CanStart(FixedPoint now) => Slot == AbilitySlot.BasicAttack
            ? now + CastPointSeconds >= NextAttackTime
            : now >= CooldownEnd && _owner.Resources.CurrentMana >= Ability.ManaCost;

        // 每个时机只由动作流程调用一次。同一时机先扣蓝，失败时不登记冷却。
        internal bool ApplyCastTiming(AbilityCastTiming timing, FixedPoint now)
        {
            if (Ability.ManaCostTiming == timing && Ability.ManaCost > 0 && !_owner.Resources.TrySpendMana(Ability.ManaCost)) return false;
            if (Ability.CooldownStartTiming == timing) CooldownEnd = now + Ability.CooldownSeconds;
            return true;
        }

        internal void CommitRelease(FixedPoint now)
        {
            if (AttackIntervalSeconds is FixedPoint interval) _owner.Abilities.NextAttackTime = now + interval;
        }

        internal AbilitySpec(BattleHero owner, AbilitySlot slot, Ability ability)
        {
            _owner = owner;
            Slot = slot;
            Ability = ability;
        }
    }

    public sealed partial class BattleHeroAbilityComponent : BattleEntityComponent
    {
        private readonly List<BattleStatusRule> _limits = new();
        private readonly AbilitySpec _basicAttack;
        private readonly AbilitySpec _skill1;
        private readonly AbilitySpec _skill2;
        private readonly AbilitySpec _skill3;

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint NextAttackTime { get; set; }

        /// <summary>由生效中的 Buff 授予。新普攻使用覆盖技能，已开始的动作仍持有自己的 Spec。</summary>
        public AbilitySpec OverrideBasicAttackState { get; internal set; }

        internal AbilitySpec CreateOverride(int id) =>
            new((BattleHero)Owner, AbilitySlot.BasicAttack, ((BattleHero)Owner).Definition.OverrideAttacks[id]);

        // 代理从已同步的 Buff 恢复覆盖，不重放 OnApply 或重置攻击时钟。
        internal void RestoreBasicAttack()
        {
            for (int i = Buffs.Count - 1; i >= 0; --i)
            {
                int id = Buffs[i].OverrideBasicAttackId;
                if (id == 0) continue;
                if (OverrideBasicAttackState?.AbilityId != id) OverrideBasicAttackState = CreateOverride(id);
                return;
            }
            OverrideBasicAttackState = null;
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown1 { get => _skill1.CooldownEnd; private set => _skill1.CooldownEnd = value; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown2 { get => _skill2.CooldownEnd; private set => _skill2.CooldownEnd = value; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown3 { get => _skill3.CooldownEnd; private set => _skill3.CooldownEnd = value; }

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleProjectileSystem.MaxPerHero)]
        internal List<BattleProjectileState> Projectiles { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleBuffSystem.MaxPerHero)]
        internal List<BattleBuffState> Buffs { get; } = new();

        internal BattleHeroAbilityComponent(BattleHero owner)
        {
            var definition = owner.Definition;
            _basicAttack = new AbilitySpec(owner, AbilitySlot.BasicAttack, definition.BasicAttack);
            _skill1 = new AbilitySpec(owner, AbilitySlot.Skill1, definition.Skill1);
            _skill2 = new AbilitySpec(owner, AbilitySlot.Skill2, definition.Skill2);
            _skill3 = new AbilitySpec(owner, AbilitySlot.Skill3, definition.Skill3);
        }

        /// <summary>上层提交汇总后的状态开关。这里不管理来源、层数、持续时间或强制行为。</summary>
        public void SetStatusActive(BattleStatusKind kind, bool active)
        {
            var hero = (BattleHero)Owner;
            if (hero.SimulationMode != BattleEntitySimulationMode.Authority)
                throw new InvalidOperationException("Only authority can change status restrictions.");
            var rule = hero.Definition.ConflictRules[kind];
            if (!active)
            {
                if (_limits.Remove(rule)) BattleCommandArbiter.RefreshMovementBlock(hero);
                return;
            }
            if (!hero.Life.IsAlive || _limits.Contains(rule)) return;
            _limits.Add(rule);

            // 状态自身的打断、清除立即生效，随后被拒绝的指令不回滚这些结果。
            var current = hero.Action.Current;
            if (current.ActionSequence != 0 && rule.Interrupts(this[current.Slot].Ability.Type, current.Phase))
                hero.Action.End();
            else if (rule.BlockMove) BattleCommandArbiter.RefreshMovementBlock(hero);
            if (rule.Policy != BlockedIntentPolicy.Clear) return;
            if (rule.BlockMove)
            {
                hero.Intent.SetMove(default);
                hero.Movement.Stop();
            }
            if (hero.Intent.AbilityIntent is BattleAbilityIntent pending)
            {
                var ability = this[pending.Slot].Ability;
                if (rule.Blocks(hero.Definition.ConflictRules.Operation(ability), ability.Tags))
                {
                    hero.Intent.AbilityIntent = null;
                    if (hero.Movement.Control == BattleMovementControl.Chase) hero.Movement.Stop();
                }
            }
        }

        internal BlockedIntentPolicy? Restriction(BattleOperation operation, BattleTagContainer tags = default)
        {
            BlockedIntentPolicy? result = null;
            foreach (var rule in _limits)
                if (rule.Blocks(operation, tags) && (!result.HasValue || rule.Policy > result.Value))
                    result = rule.Policy;
            return result;
        }

        public bool IsStatusActive(BattleStatusKind kind) =>
            _limits.Contains(((BattleHero)Owner).Definition.ConflictRules[kind]);

        internal void ClearStatuses() => _limits.Clear();

        public AbilitySpec this[AbilitySlot slot] => slot switch
        {
            AbilitySlot.BasicAttack => OverrideBasicAttackState ?? _basicAttack,
            AbilitySlot.Skill1 => _skill1,
            AbilitySlot.Skill2 => _skill2,
            AbilitySlot.Skill3 => _skill3,
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }
}
