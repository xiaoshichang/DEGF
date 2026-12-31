using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>授予一个单位的能力槽。普攻直接读取当前属性，攻速变化后无需刷新定义或重建槽位。</summary>
    public sealed class AbilitySpec
    {
        private readonly BattleUnit _owner;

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
        // 逐层恢复只需同步回满时刻。第二次消耗在已有恢复队列末尾追加一层。
        internal FixedPoint FullRechargeAt { get; set; }

        public int ChargesAt(FixedPoint now)
        {
            if (now >= FullRechargeAt) return Ability.MaxCharges;
            int missing = 1 + (int)((FullRechargeAt.Raw - now.Raw - 1) / Ability.RechargeSeconds.Raw);
            return Ability.MaxCharges - missing;
        }

        public FixedPoint NextRechargeAt(FixedPoint now) => now >= FullRechargeAt ? default :
            FullRechargeAt - (Ability.MaxCharges - ChargesAt(now) - 1) * Ability.RechargeSeconds;

        internal BuffInstance ActiveToggle { get; set; }
        public bool IsToggleActive
        {
            get
            {
                if (Ability.Graph?.ToggleBuffId is not > 0)
                {
                    return false;
                }
                foreach (var buff in _owner.Buffs.States)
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
                foreach (var buff in _owner.Buffs.States)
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
            : ActiveToggle != null || now >= CooldownEnd && _owner.Resources.CurrentMana >= Ability.ManaCost &&
                (Ability.MaxCharges == 0 || ChargesAt(now) > 0);

        // 独立技能不占主动作。绑定 Buff 即时生效，同帧的下一条指令能看到本次切换。
        internal bool TryToggle(uint command, BattleTarget target)
        {
            if (ActiveToggle != null)
            {
                return _owner.Battle.GetSystem<BattleBuffSystem>().Remove(ActiveToggle.Id, BuffRemoveReason.Cancelled);
            }
            var cast = new AbilityInstance(_owner.Action.NextSequence(), this, command, target, _owner);
            cast.Context.Origin = new BattleEffectContext(_owner.Id, _owner.Battle.Time,
                abilityId: AbilityId, actionSequence: cast.ActionSequence,
                ownerId: _owner is BattleSummon summon ? summon.OwnerId : _owner.Id);
            cast.Graph.Tick();
            if (ActiveToggle != null)
            {
                _owner.Battle.GetSystem<BattleBuffSystem>().OnAbilityCommit(_owner, this);
            }
            return ActiveToggle != null;
        }

        // 每个时机只由动作流程调用一次。同一时机先扣蓝，失败时不登记冷却。
        internal bool ApplyCastTiming(AbilityCastTiming timing, FixedPoint now)
        {
            bool spendCharge = Ability.MaxCharges > 0 && timing == AbilityCastTiming.WindupEnd;
            if (spendCharge && ChargesAt(now) == 0) return false;
            if (Ability.ManaCostTiming == timing && Ability.ManaCost > 0 && !_owner.Resources.TrySpendMana(Ability.ManaCost))
            {
                return false;
            }
            if (spendCharge) FullRechargeAt = FixedMath.Max(now, FullRechargeAt) + Ability.RechargeSeconds;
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

        internal AbilitySpec(BattleUnit owner, AbilitySlot slot, Ability ability)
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

    public sealed partial class BattleUnitAbilityComponent : BattleEntityComponent
    {
        private readonly AbilitySpec[] _slots = new AbilitySpec[(int)AbilitySlot.Skill3 + 1];
        private readonly List<AbilitySpec> _overrides = new();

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
            if (BaseAbility(slot) == null)
            {
                return false;
            }
            foreach (var entry in _overrides)
            {
                if (entry.Slot == slot && entry.OverrideBuff == buff)
                {
                    return false;
                }
            }
            var unit = (BattleUnit)Owner;
            _overrides.Add(new AbilitySpec(unit, slot, unit.Definition.OverrideAbilities[(slot, id)])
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
            var unit = (BattleUnit)Owner;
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
                    _overrides[i] = new AbilitySpec(unit, state.Slot, unit.Definition.OverrideAbilities[(state.Slot, state.AbilityId)])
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
        internal FixedPoint Recharge1
        {
            get => BaseAbility(AbilitySlot.Skill1)?.FullRechargeAt ?? default;
            private set => RestoreRecharge(AbilitySlot.Skill1, value);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Recharge2
        {
            get => BaseAbility(AbilitySlot.Skill2)?.FullRechargeAt ?? default;
            private set => RestoreRecharge(AbilitySlot.Skill2, value);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Recharge3
        {
            get => BaseAbility(AbilitySlot.Skill3)?.FullRechargeAt ?? default;
            private set => RestoreRecharge(AbilitySlot.Skill3, value);
        }

        private void RestoreRecharge(AbilitySlot slot, FixedPoint end)
        {
            if (BaseAbility(slot) is AbilitySpec spec) spec.FullRechargeAt = end;
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown1
        {
            get => BaseAbility(AbilitySlot.Skill1)?.CooldownEnd ?? default;
            private set => RestoreCooldown(AbilitySlot.Skill1, value);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown2
        {
            get => BaseAbility(AbilitySlot.Skill2)?.CooldownEnd ?? default;
            private set => RestoreCooldown(AbilitySlot.Skill2, value);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal FixedPoint Cooldown3
        {
            get => BaseAbility(AbilitySlot.Skill3)?.CooldownEnd ?? default;
            private set => RestoreCooldown(AbilitySlot.Skill3, value);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal uint LastBlink { get; set; }

        internal BattleUnitAbilityComponent(BattleUnit owner)
        {
            for (int i = 0; i < _slots.Length; ++i)
            {
                var slot = (AbilitySlot)i;
                if (owner.Definition[slot] is Ability ability)
                {
                    _slots[i] = new AbilitySpec(owner, slot, ability);
                }
            }
        }

        private void RestoreCooldown(AbilitySlot slot, FixedPoint end)
        {
            if (BaseAbility(slot) is AbilitySpec spec)
            {
                spec.CooldownEnd = end;
            }
        }

        // 槽位覆盖只切换施法入口，技能被动始终归基础槽位所有。
        internal void InitializePassives()
        {
            var unit = (BattleUnit)Owner;
            foreach (var spec in _slots)
            {
                if (spec?.Ability.PassiveBuff != null)
                    unit.Battle.GetSystem<BattleBuffSystem>().Apply(unit, new BuffGraph(unit, spec), unit.Battle.Time);
            }
        }

        /// <summary>整局卸载时 Buff 不再逐个移除，由技能组件释放全部覆盖。</summary>
        protected override void OnUnInit()
        {
            _overrides.Clear();
            foreach (var spec in _slots)
            {
                if (spec != null)
                {
                    spec.ActiveToggle = null;
                }
            }
            base.OnUnInit();
        }

        public AbilitySpec this[AbilitySlot slot] => GetOverride(slot) ?? BaseAbility(slot);

        internal AbilitySpec BaseAbility(AbilitySlot slot) => _slots[(int)slot];
    }
}
