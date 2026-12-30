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
        internal BuffInstance ActiveToggle { get; set; }
        public bool IsToggleActive
        {
            get
            {
                if (Ability.Graph?.ToggleBuffId is not > 0)
                {
                    return false;
                }
                foreach (var buff in _owner.Abilities.Buffs)
                {
                    if (buff.Slot == Slot && buff.SourceId == _owner.Id.Value && buff.BuffId == Ability.Graph.ToggleBuffId)
                    {
                        return true;
                    }
                }
                return false;
            }
        }

        public uint OverrideBuffInstanceId { get; internal set; }
        internal BuffInstance OverrideBuff { get; set; }
        public FixedPoint OverrideEnd
        {
            get
            {
                foreach (var buff in _owner.Abilities.Buffs)
                {
                    if (buff.Id == OverrideBuffInstanceId)
                    {
                        return buff.End;
                    }
                }
                return default;
            }
        }

        internal FixedPoint NextResetTime { get; set; }

        internal bool CanStart(FixedPoint now) => Slot == AbilitySlot.BasicAttack
            ? now + CastPointSeconds >= NextAttackTime
            : ActiveToggle != null || now >= CooldownEnd && _owner.Resources.CurrentMana >= Ability.ManaCost;

        // 独立技能不占主动作。绑定 Buff 即时生效，同帧的下一条指令能看到本次切换。
        internal bool TryToggle(uint command, BattleTarget target)
        {
            if (ActiveToggle != null)
            {
                return _owner.Battle.GetSystem<BattleBuffSystem>().Remove(ActiveToggle.Id, BuffRemoveReason.Cancelled);
            }
            var cast = new AbilityInstance(_owner.Action.NextSequence(), this, command, target, _owner);
            cast.Context.Origin = new BattleEffectContext(_owner.Id, _owner.Battle.Time,
                abilityId: AbilityId, actionSequence: cast.ActionSequence);
            cast.Graph.AbilityWindupEndSeq();
            if (ActiveToggle != null)
            {
                _owner.Battle.GetSystem<BattleBuffSystem>().OnAbilityCommit(_owner, this);
            }
            return ActiveToggle != null;
        }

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

    public struct BattleAbilityOverrideState
    {
        [BattleProperty] public uint BuffInstanceId;
        [BattleProperty] public AbilitySlot Slot;
        [BattleProperty] public int AbilityId;
        [BattleProperty] public FixedPoint CooldownEnd;
    }

    public sealed partial class BattleHeroAbilityComponent : BattleEntityComponent
    {
        private readonly AbilitySpec _basicAttack;
        private readonly List<AbilitySpec> _overrides = new();
        private readonly AbilitySpec _skill1;
        private readonly AbilitySpec _skill2;
        private readonly AbilitySpec _skill3;

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint NextAttackTime { get; set; }

        // 同一槽位最后授予的覆盖优先。每个 Buff 可为多个槽位各授予一次。
        public AbilitySpec GetOverride(AbilitySlot slot)
        {
            for (int i = _overrides.Count - 1; i >= 0; --i)
            {
                if (_overrides[i].Slot == slot)
                {
                    return _overrides[i];
                }
            }
            return null;
        }

        internal bool AddAbilityOverride(BuffInstance buff, AbilitySlot slot, int id)
        {
            foreach (var entry in _overrides)
            {
                if (entry.Slot == slot && entry.OverrideBuff == buff)
                {
                    return false;
                }
            }
            var hero = (BattleHero)Owner;
            _overrides.Add(new AbilitySpec(hero, slot, hero.Definition.OverrideAbilities[(slot, id)])
            {
                OverrideBuffInstanceId = buff.Id, OverrideBuff = buff
            });
            return true;
        }

        internal bool RemoveAbilityOverride(BuffInstance buff, AbilitySlot? slot = null)
        {
            bool removed = false;
            for (int i = _overrides.Count - 1; i >= 0; --i)
            {
                var entry = _overrides[i];
                if (entry.OverrideBuff == buff && (!slot.HasValue || entry.Slot == slot))
                {
                    _overrides.RemoveAt(i);
                    removed = true;
                }
            }
            return removed;
        }

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 4)]
        internal List<BattleAbilityOverrideState> Overrides { get; } = new();

        internal IReadOnlyList<AbilitySpec> GrantedAbilities => _overrides;

        internal void CaptureOverrides()
        {
            Overrides.Clear();
            // 代理仅需当前有效技能，隐藏的覆盖仍由权威模拟按授予顺序保存。
            for (var slot = AbilitySlot.BasicAttack; slot <= AbilitySlot.Skill3; ++slot)
            {
                var spec = GetOverride(slot);
                if (spec == null)
                {
                    continue;
                }
                Overrides.Add(new BattleAbilityOverrideState
                {
                    BuffInstanceId = spec.OverrideBuffInstanceId, Slot = spec.Slot, AbilityId = spec.AbilityId, CooldownEnd = spec.CooldownEnd
                });
            }
        }

        internal void RestoreOverrides()
        {
            var hero = (BattleHero)Owner;
            for (int i = 0; i < Overrides.Count; ++i)
            {
                var state = Overrides[i];
                if (i == _overrides.Count)
                {
                    _overrides.Add(null);
                }
                var spec = _overrides[i];
                if (spec == null || spec.Slot != state.Slot || spec.OverrideBuffInstanceId != state.BuffInstanceId || spec.AbilityId != state.AbilityId)
                {
                    _overrides[i] = new AbilitySpec(hero, state.Slot, hero.Definition.OverrideAbilities[(state.Slot, state.AbilityId)])
                    {
                        OverrideBuffInstanceId = state.BuffInstanceId
                    };
                }
                _overrides[i].CooldownEnd = state.CooldownEnd;
            }
            if (_overrides.Count > Overrides.Count)
            {
                _overrides.RemoveRange(Overrides.Count, _overrides.Count - Overrides.Count);
            }
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown1 { get => _skill1.CooldownEnd; private set => _skill1.CooldownEnd = value; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown2 { get => _skill2.CooldownEnd; private set => _skill2.CooldownEnd = value; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown3 { get => _skill3.CooldownEnd; private set => _skill3.CooldownEnd = value; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal uint LastBlink { get; set; }

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleAreaSystem.MaxPerHero)]
        internal List<BattleAreaState> Areas { get; } = new();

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
            _overrides.Clear();
            _skill1.ActiveToggle = _skill2.ActiveToggle = _skill3.ActiveToggle = null;
            base.OnUnInit();
        }

        public AbilitySpec this[AbilitySlot slot] => GetOverride(slot) ?? BaseAbility(slot);

        internal AbilitySpec BaseAbility(AbilitySlot slot) => slot switch
        {
            AbilitySlot.BasicAttack => _basicAttack,
            AbilitySlot.Skill1 => _skill1,
            AbilitySlot.Skill2 => _skill2,
            AbilitySlot.Skill3 => _skill3,
            _ => throw new ArgumentOutOfRangeException(nameof(slot))
        };
    }
}
