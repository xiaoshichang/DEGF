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
            if (Ability.ManaCostTiming == timing && Ability.ManaCost > 0 && !_owner.Resources.TrySpendMana(Ability.ManaCost))
            {
                return false;
            }
            if (Ability.CooldownStartTiming == timing)
            {
                CooldownEnd = now + Ability.CooldownSeconds;
            }
            return true;
        }

        internal void CommitRelease(FixedPoint now)
        {
            if (AttackIntervalSeconds is FixedPoint interval)
            {
                _owner.Abilities.NextAttackTime = now + interval;
            }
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
        private readonly List<AbilitySpec> _basicAttackOverrides = new();
        private readonly AbilitySpec _skill1;
        private readonly AbilitySpec _skill2;
        private readonly AbilitySpec _skill3;

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint NextAttackTime { get; set; }

        /// <summary>最后添加且仍生效的普攻覆盖。移除任意一项不改变其他覆盖的优先级。</summary>
        public AbilitySpec OverrideBasicAttackState => _basicAttackOverrides.Count == 0 ? null : _basicAttackOverrides[^1];

        private AbilitySpec CreateOverride(int id) =>
            new((BattleHero)Owner, AbilitySlot.BasicAttack, ((BattleHero)Owner).Definition.OverrideAttacks[id]);

        // 每次授予都返回独立的 Spec。即使技能 ID 相同，也能按引用撤销并判断本击的来源。
        internal AbilitySpec AddBasicAttackOverride(int id)
        {
            var spec = CreateOverride(id);
            _basicAttackOverrides.Add(spec);
            return spec;
        }

        internal void RemoveBasicAttackOverride(AbilitySpec spec)
        {
            if (!_basicAttackOverrides.Remove(spec))
            {
                throw new InvalidOperationException("普攻覆盖已移除或不属于当前英雄。");
            }
        }

        // Buff 的创建顺序与授予普攻覆盖的顺序可以不同。0 表示没有覆盖，其余从 1 开始。
        internal byte BasicAttackOverrideOrder(AbilitySpec spec) =>
            spec == null ? (byte)0 : (byte)(_basicAttackOverrides.IndexOf(spec) + 1);

        // 代理和预测实体按实际授予顺序恢复，快照入口已校验序号连续且唯一。
        internal void RestoreBasicAttack()
        {
            Span<int> ids = stackalloc int[Buffs.Count];
            int count = 0;
            foreach (var buff in Buffs)
            {
                if (buff.OverrideOrder == 0)
                {
                    continue;
                }
                ids[buff.OverrideOrder - 1] = buff.OverrideBasicAttackId;
                ++count;
            }
            for (int i = 0; i < count; ++i)
            {
                if (i == _basicAttackOverrides.Count)
                {
                    AddBasicAttackOverride(ids[i]);
                }
                else if (_basicAttackOverrides[i].AbilityId != ids[i])
                {
                    _basicAttackOverrides[i] = CreateOverride(ids[i]);
                }
            }
            if (count < _basicAttackOverrides.Count)
            {
                _basicAttackOverrides.RemoveRange(count, _basicAttackOverrides.Count - count);
            }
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

        /// <summary>整局卸载时 Buff 不再逐个移除，由技能组件释放全部覆盖。</summary>
        protected override void OnUnInit()
        {
            _basicAttackOverrides.Clear();
            base.OnUnInit();
        }

        /// <summary>上层提交汇总后的状态开关。这里不管理来源、层数、持续时间或强制行为。</summary>
        public void SetStatusActive(BattleStatusKind kind, bool active)
        {
            var hero = (BattleHero)Owner;
            if (hero.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException("Only authority can change status restrictions.");
            }
            var rule = hero.Definition.ConflictRules[kind];
            if (!active)
            {
                if (_limits.Remove(rule))
                {
                    BattleCommandArbiter.RefreshMovementBlock(hero);
                }
                return;
            }
            if (!hero.Life.IsAlive || _limits.Contains(rule))
            {
                return;
            }
            _limits.Add(rule);

            // 状态自身的打断、清除立即生效，随后被拒绝的指令不回滚这些结果。
            var current = hero.Action.Current;
            if (current.ActionSequence != 0 && rule.Interrupts(this[current.Slot].Ability.Type, current.Phase))
            {
                hero.Action.End();
            }
            else if (rule.BlockMove)
            {
                BattleCommandArbiter.RefreshMovementBlock(hero);
            }
            if (rule.Policy != BlockedIntentPolicy.Clear)
            {
                return;
            }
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
                    if (hero.Movement.Control == BattleMovementControl.Chase)
                    {
                        hero.Movement.Stop();
                    }
                }
            }
        }

        internal BlockedIntentPolicy? Restriction(BattleOperation operation, BattleTagContainer tags = default)
        {
            BlockedIntentPolicy? result = null;
            foreach (var rule in _limits)
            {
                if (rule.Blocks(operation, tags) && (!result.HasValue || rule.Policy > result.Value))
                {
                    result = rule.Policy;
                }
            }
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
