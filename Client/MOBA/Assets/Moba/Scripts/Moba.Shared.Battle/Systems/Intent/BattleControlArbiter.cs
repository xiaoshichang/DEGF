using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>每名英雄独立合并状态限制。控制由 Buff 持有，只有仲裁胜出的来源能驱动强制行为。</summary>
    public sealed class BattleControlArbiter : BattleEntityComponent
    {
        private readonly List<BuffInstance> _sources = new();
        private readonly HashSet<BattleStatusKind> _manual = new();
        private readonly List<BattleStatusRule> _limits = new();
        private BattleHero Hero => (BattleHero)Owner;
        private BattleConflictRules Rules => Hero.Definition.ConflictRules;

        internal BuffInstance Active { get; private set; }
        public bool IsImmune => Owner.Battle.GetSystem<BattleBuffSystem>().HasTag(Hero, BattleTags.State_Immunity_Control);
        public bool IsStatusActive(BattleStatusKind kind) => _limits.Contains(Rules[kind]);
        internal bool IsManual(BattleStatusKind kind) => _manual.Contains(kind);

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
            Release(buff.Data.Control.Value);
        }

        // 调试开关只持有一份状态，没有攻击来源或位移轨迹。关闭它不能解除技能施加的同类控制。
        internal void SetStatusActive(BattleStatusKind kind, bool active)
        {
            if (Hero.SimulationMode != BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException("Only authority can change status restrictions.");
            }
            if (active)
            {
                if (!Hero.Life.IsAlive || IsImmune || !_manual.Add(kind))
                {
                    return;
                }
                Activate(Rules[kind]);
                UpdateBehavior();
            }
            else if (_manual.Remove(kind))
            {
                Release(kind);
            }
        }

        private void Activate(BattleStatusRule rule)
        {
            if (_limits.Contains(rule))
            {
                return;
            }
            _limits.Add(rule);
            var hero = Hero;
            var current = hero.Action.Current;
            if (current.ActionSequence != 0 && rule.Interrupts(hero.Abilities[current.Slot].Ability.Type, current.Phase))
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
                var ability = hero.Abilities[pending.Slot].Ability;
                if (rule.Blocks(Rules.Operation(ability), ability.Tags))
                {
                    hero.Intent.AbilityIntent = null;
                    if (hero.Movement.Control == BattleMovementControl.Chase)
                    {
                        hero.Movement.Stop();
                    }
                }
            }
        }

        private void Release(BattleStatusKind kind)
        {
            if (!_manual.Contains(kind) && !_sources.Exists(source => source.Data.Control == kind))
            {
                _limits.Remove(Rules[kind]);
                BattleCommandArbiter.RefreshMovementBlock(Hero);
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
                    !BattleTargetRules.IsVisible(Hero, source.Context.Caster)))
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
                foreach (var kind in _manual)
                {
                    if (Rules[kind].Priority > best.ControlRule.Priority)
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
            var next = Hero.Life.IsAlive ? SelectBehavior() : null;
            if (next != Active)
            {
                ExitBehavior();
                Active = next;
                if (next?.ControlRule.Behavior == ForcedBehavior.ForcedMovement)
                {
                    next.Context.Cast.Push = next;
                }
                BattleCommandArbiter.RefreshMovementBlock(Hero);
            }

            if (Active?.ControlRule.Behavior == ForcedBehavior.Taunt && !Hero.Intent.AbilityIntent.HasValue)
            {
                var target = BattleTarget.FromEntity(Active.Context.Caster.Id);
                Hero.Intent.AbilityIntent = new BattleAbilityIntent(Active.Id, BattleCommand.CastAbility(AbilitySlot.BasicAttack, target), target);
            }
        }

        internal bool Fleeing => Active?.ControlRule.Behavior == ForcedBehavior.Fear && !IsStatusActive(BattleStatusKind.Root);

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
                case ForcedBehavior.Taunt:
                    Hero.Intent.AbilityIntent = null;
                    Hero.Movement.Stop();
                    if (Hero.Action.Instance?.Spec.Slot == AbilitySlot.BasicAttack)
                    {
                        Hero.Action.End();
                    }
                    break;
                case ForcedBehavior.ForcedMovement:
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
