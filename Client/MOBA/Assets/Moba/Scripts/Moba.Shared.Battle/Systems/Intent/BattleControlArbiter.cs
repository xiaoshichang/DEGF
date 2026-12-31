using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>每个单位独立合并状态限制。控制由 Buff 持有，只有仲裁胜出的来源能驱动强制行为。</summary>
    public sealed class BattleControlArbiter : BattleEntityComponent
    {
        private readonly List<BuffInstance> _sources = new();
        private readonly HashSet<BattleTag> _manual = new();
        private readonly List<BattleStatusRule> _limits = new();
        private BattleUnit Unit => (BattleUnit)Owner;
        private BattleConflictRules Rules => Unit.Definition.ConflictRules;

        internal BuffInstance Active { get; private set; }
        internal bool HasForcedBehavior => _limits.Exists(rule => rule.Behavior != ForcedBehavior.None);
        public bool IsImmune => Unit.Buffs.HasTag(BattleTags.State_Immunity_Control);
        internal bool Rejects(BattleTag tag) => IsImmune ||
            Rules[tag].Dispellable && Unit.Buffs.HasTag(BattleTags.State_Immunity_DispellableControl);

        internal void DispelManual()
        {
            if (_manual.Count == 0) return;
            foreach (var tag in new List<BattleTag>(_manual))
            {
                if (Rules[tag].Dispellable) SetStatusActive(tag, false);
            }
        }

        public bool IsStatusActive(BattleTag tag)
        {
            if (!tag.Matches(BattleTags.State_Control)) return false;
            if (Owner.SimulationMode == BattleEntitySimulationMode.Proxy) return Unit.Buffs.HasTag(tag);
            return tag == BattleTags.State_Control ? _limits.Count != 0 : _limits.Contains(Rules[tag]);
        }

        internal bool IsManual(BattleTag tag) => _manual.Contains(tag);

        internal void Add(BuffInstance buff)
        {
            // 同一时刻只有一条强制位移轨迹。新轨迹接管后再移除旧来源，避免短暂恢复低优先级行为。
            var previous = buff.ControlRule.Behavior == ForcedBehavior.ForcedMovement
                ? _sources.Find(source => source.ControlRule.Behavior == ForcedBehavior.ForcedMovement) : null;
            _sources.Add(buff);
            Activate(buff.ControlRule);
            if (previous != null && previous.Start < buff.Start)
            {
                // 移除回调会重新仲裁。同帧竞争时保留先登记的轨迹，另一次冲锋未获推行权即落地。
                Owner.Battle.GetSystem<BattleBuffSystem>().Remove(previous.Id, BuffRemoveReason.Replaced);
                return;
            }
            UpdateBehavior();
        }

        internal void Remove(BuffInstance buff)
        {
            _sources.Remove(buff);
            Release(buff.Data.ControlTag.Value);
        }

        // 调试开关只持有一份状态，没有攻击来源或位移轨迹。关闭它不能解除技能施加的同类控制。
        internal void SetStatusActive(BattleTag tag, bool active)
        {
            if (Unit.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException("Only authority can change status restrictions.");
            }
            if (active)
            {
                if (!Unit.Life.IsAlive || Rejects(tag) || !_manual.Add(tag))
                {
                    return;
                }
                Activate(Rules[tag]);
                UpdateBehavior();
            }
            else if (_manual.Remove(tag))
            {
                Release(tag);
            }
        }

        private void Activate(BattleStatusRule rule)
        {
            if (_limits.Contains(rule))
            {
                return;
            }
            _limits.Add(rule);
            var unit = Unit;
            var current = unit.Action.Current;
            if (current.ActionSequence != 0 && rule.Interrupts(unit.Abilities[current.Slot].Ability.Type, current.Phase))
            {
                unit.Action.End();
            }
            else if (rule.BlockMove)
            {
                BattleCommandArbiter.RefreshMovementBlock(unit);
            }

            if (rule.Policy != BlockedIntentPolicy.Clear)
            {
                return;
            }
            if (rule.BlockMove)
            {
                unit.Intent.SetMove(default);
                unit.Movement.Stop();
            }
            if (unit.Intent.AbilityIntent is BattleAbilityIntent pending)
            {
                var ability = unit.Abilities[pending.Slot].Ability;
                if (rule.Blocks(Rules.Operation(ability), ability.Tags))
                {
                    unit.Intent.AbilityIntent = null;
                    if (unit.Movement.Control == BattleMovementControl.Chase)
                    {
                        unit.Movement.Stop();
                    }
                }
            }
        }

        private void Release(BattleTag tag)
        {
            if (!_manual.Contains(tag) && !_sources.Exists(source => source.Data.ControlTag == tag))
            {
                _limits.Remove(Rules[tag]);
                BattleCommandArbiter.RefreshMovementBlock(Unit);
            }
            UpdateBehavior();
        }

        // 玩家输入检查所有规则。强制普攻和追击只略过当前嘲讽自身的限制，仍受缴械、定身等约束。
        internal BlockedIntentPolicy? ActionRestriction(BattleOperation operation, BattleTagContainer tags = default)
        {
            var rule = Active?.ControlRule;
            return MergeRestrictions(operation, tags, rule?.Behavior == ForcedBehavior.Taunt ? rule : null);
        }

        internal BlockedIntentPolicy? Restriction(BattleOperation operation, BattleTagContainer tags) =>
            MergeRestrictions(operation, tags, null);

        private BlockedIntentPolicy? MergeRestrictions(BattleOperation operation, BattleTagContainer tags, BattleStatusRule ignore)
        {
            BlockedIntentPolicy? result = null;
            foreach (var rule in _limits)
            {
                if (rule != ignore && rule.Blocks(operation, tags) && (!result.HasValue || rule.Policy > result.Value))
                {
                    result = rule.Policy;
                }
            }
            return result;
        }

        private BuffInstance SelectBehavior()
        {
            BuffInstance best = null;
            foreach (var source in _sources)
            {
                var rule = source.ControlRule;
                if (rule.Behavior == ForcedBehavior.None ||
                    rule.RequiresSource && (!BattleTargetRules.IsSelectable(source.Context.Caster) ||
                    !BattleTargetRules.IsVisible(Unit, source.Context.Caster)))
                {
                    continue;
                }
                // 同优先级取较晚生效者。列表按实例 ID 递增，同帧保留较小 ID。
                if (best == null || rule.Priority > best.ControlRule.Priority ||
                    rule.Priority == best.ControlRule.Priority && source.Start > best.Start)
                {
                    best = source;
                }
            }
            if (best != null)
            {
                foreach (var tag in _manual)
                {
                    if (Rules[tag].Priority > best.ControlRule.Priority)
                    {
                        return null;
                    }
                }
            }
            return best;
        }

        // 增删来源时立即切换，在能力推进前复核来源与强制意图。被压制的 Buff 仍由效果系统计时。
        internal void UpdateBehavior()
        {
            if (_sources.Count == 0 && Active == null)
            {
                return;
            }
            var next = Unit.Life.IsAlive ? SelectBehavior() : null;
            if (next != Active)
            {
                ExitBehavior();
                Active = next;
                if (next?.Data.ControlTag == BattleTags.State_Control_Knockback)
                {
                    next.Context.Cast.Push = next;
                }
                BattleCommandArbiter.RefreshMovementBlock(Unit);
            }

            if (Active?.ControlRule.Behavior == ForcedBehavior.Taunt && Unit.Abilities[AbilitySlot.BasicAttack] != null
                && !Unit.Intent.AbilityIntent.HasValue)
            {
                var target = BattleTarget.FromEntity(Active.Context.Caster.Id);
                Unit.Intent.AbilityIntent = new BattleAbilityIntent(Active.Id, BattleCommand.CastAbility(AbilitySlot.BasicAttack, target), target);
            }
        }

        internal bool Charmed => Unit.Definition.MovementMode == BattleUnitMovementMode.Ground &&
            Active?.ControlRule.Behavior == ForcedBehavior.Charm && !IsStatusActive(BattleTags.State_Control_Root);

        internal bool Fleeing => Unit.Definition.MovementMode == BattleUnitMovementMode.Ground &&
            Active?.ControlRule.Behavior == ForcedBehavior.Fear && !IsStatusActive(BattleTags.State_Control_Root);

        internal bool TryFear(out FixedNumerics.FixedVector2 origin)
        {
            if (Fleeing)
            {
                var input = Active.Context.Input;
                origin = input[input.Index("Origin")].Vector;
                return true;
            }
            origin = default;
            return false;
        }

        private void ExitBehavior()
        {
            switch (Active?.ControlRule.Behavior)
            {
                case ForcedBehavior.Charm:
                    Unit.Movement.Stop();
                    break;
                case ForcedBehavior.Taunt:
                    Unit.Intent.AbilityIntent = null;
                    Unit.Movement.Stop();
                    if (Unit.Action.Instance?.Spec.Slot == AbilitySlot.BasicAttack)
                    {
                        Unit.Action.End();
                    }
                    break;
                case ForcedBehavior.ForcedMovement when Active.Data.ControlTag == BattleTags.State_Control_Knockback:
                    Active.Context.Cast.Push = null;
                    break;
            }
        }

        internal void Clear()
        {
            _limits.Clear();
            _manual.Clear();
            _sources.Clear();
            Active = null;
        }

        protected override void OnUnInit() => Clear();
    }
}
