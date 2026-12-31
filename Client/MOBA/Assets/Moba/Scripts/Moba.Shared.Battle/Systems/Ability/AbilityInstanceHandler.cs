using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>推进前摇、出手、引导和后摇。技能动作结束后，已发射的弹道继续持有本次上下文。</summary>
    internal sealed class AbilityInstanceHandler
    {
        private readonly BattleTargetingSystem _targeting;

        internal AbilityInstanceHandler(BattleTargetingSystem targeting) => _targeting = targeting;

        internal AbilityInstance? Advance(BattleUnit unit, FixedPoint now)
        {
            var action = unit.Action;
            if (action.Instance is AbilityInstance active)
            {
                var phase = action.Current;
                if (phase.Phase == AbilityPhase.Charging)
                {
                    return AdvanceCharge(unit, active, phase, now);
                }
                if (phase.Phase == AbilityPhase.Channeling)
                {
                    active.Spec.Ability.Graph.Channel.Advance(active.Context, now);
                    return null;
                }
                if (phase.Phase is AbilityPhase.Dashing or AbilityPhase.Holding)
                {
                    return null;
                }
                if (phase.Phase == AbilityPhase.Windup)
                {
                    if (active.Spec == unit.Abilities[active.Spec.Slot])
                    {
                        return AdvanceWindup(unit, active, now);
                    }
                    // 前摇中覆盖变更时中止旧前摇，普攻意图可用当前技能重新起手。
                    action.End();
                }
                else if (now >= phase.PhaseStartTime + phase.PhaseDuration)
                {
                    action.End(interrupted: false);
                }
                else if (unit.Intent.AbilityIntent is BattleAbilityIntent pending)
                {
                    var op = unit.Definition.ConflictRules.Operation(unit.Abilities[pending.Slot].Ability);
                    if (BattleCommandArbiter.CurrentRule(unit)?.Incoming[op] == BattleActionConflict.Reject)
                    {
                        return null;
                    }
                }
            }
            else if (action.Current.ActionSequence != 0)
            {
                return null; // 调试探针拥有的阶段。
            }

            if (unit.Intent.AbilityIntent is not BattleAbilityIntent request)
            {
                return null;
            }
            var spec = unit.Abilities[request.Slot];
            if (request.Slot != AbilitySlot.BasicAttack && request.OverrideBuffInstanceId != spec.OverrideBuffInstanceId)
            {
                unit.Intent.AbilityIntent = null;
                return null;
            }
            bool attack = request.Slot == AbilitySlot.BasicAttack;
            var operation = attack ? BattleOperation.BasicAttack : BattleOperation.Skill;
            if (spec.Ability.Graph == null || !spec.CanStart(now) ||
                unit.Controls.ActionRestriction(operation, spec.Ability.Tags).HasValue)
            {
                return null;
            }
            if (spec.Ability.InputTrigger == AbilityInputTrigger.Charge && request.Type == BattleCommandType.BeginAbility)
            {
                if (action.Instance.HasValue) action.End();
                action.Begin(spec, request.CommandSeq, BattleTarget.None, now);
                return null;
            }
            // 意图保留原始落点，预警与技能图共用起手时按当前位置复核的目标。
            var resolved = _targeting.ValidateTarget(unit, spec, request.Target);
            if (resolved.Status != BattleTargetStatus.Ready)
            {
                return null;
            }

            if (action.Instance.HasValue)
            {
                action.End();
            }
            if (!attack && spec.Ability.InputTrigger != AbilityInputTrigger.Hold)
            {
                unit.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(unit, request.CommandSeq);
            }
            if (spec.Ability.TargetType == AbilityTargetType.Enemy)
            {
                BasicAttackInstanceHandler.FaceTarget(unit, resolved.Target);
            }
            else if (resolved.Target.Kind == BattleTargetKind.Direction)
            {
                unit.Transform.Direction = resolved.Target.Vector;
            }
            action.Begin(spec, request.CommandSeq, resolved.Target, now);
            return StartWindup(unit, action.Instance.Value, now);
        }

        private AbilityInstance? AdvanceCharge(BattleUnit unit, AbilityInstance active, BattleActionState phase, FixedPoint now)
        {
            var spec = active.Spec;
            var elapsed = now - phase.PhaseStartTime;
            // 给满蓄自动松手留出网络传输时间。超时只取消，不使用猜测的落点。
            if (unit.Intent.AbilityIntent is not BattleAbilityIntent request || request.BeginCommandSeq != active.CommandSeq)
            {
                unit.Action.End();
                return null;
            }
            if (active.Spec != unit.Abilities[spec.Slot] || elapsed > phase.PhaseDuration + 1)
            {
                unit.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(unit, request.CommandSeq);
                unit.Action.End();
                return null;
            }
            if (request.Type == BattleCommandType.BeginAbility) return null;
            unit.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(unit, request.CommandSeq);
            if (request.Type != BattleCommandType.ReleaseAbility || !spec.CanStart(now))
            {
                unit.Action.End();
                return null;
            }
            active.Context.ChargeSeconds = FixedMath.Min(elapsed, phase.PhaseDuration);
            active.Context.Target = request.Target;
            unit.Action.ChangePhase(AbilityPhase.Windup, now, 0, request.Target.Vector);
            return StartWindup(unit, active, now);
        }

        private AbilityInstance? StartWindup(BattleUnit unit, AbilityInstance instance, FixedPoint now)
        {
            var action = unit.Action;
            var spec = instance.Spec;
            bool attack = spec.Slot == AbilitySlot.BasicAttack;
            if (!instance.Graph.AbilityInitSeq() || !attack && !spec.ApplyCastTiming(AbilityCastTiming.WindupStart, now) ||
                !instance.Graph.AbilityWindupStartSeq())
            {
                action.End();
                return null;
            }
            return AdvanceWindup(unit, instance, now);
        }

        private AbilityInstance? AdvanceWindup(BattleUnit unit, in AbilityInstance instance, FixedPoint now)
        {
            var action = unit.Action;
            var phase = action.Current;
            var spec = instance.Spec;
            bool attack = spec.Slot == AbilitySlot.BasicAttack;
            var end = phase.PhaseStartTime + phase.PhaseDuration;
            if (!attack && now < end)
            {
                return null;
            }

            var target = _targeting.ValidateTarget(unit, spec, instance.Target);
            if (attack && target.Status != BattleTargetStatus.Invalid)
            {
                // 攻击期间持续面向目标。短暂出圈不重置前摇，到期仍超距才交回追击。
                BasicAttackInstanceHandler.FaceTarget(unit, instance.Target);
                if (now < end || now < spec.NextAttackTime)
                {
                    return null;
                }
            }
            FixedVector2 endpoint = default;
            if (target.Status != BattleTargetStatus.Ready ||
                !attack && (unit.Controls.Restriction(BattleOperation.Skill, spec.Ability.Tags).HasValue ||
                    spec.Ability.Graph.HasDash && !DashNode.TryEndpoint(unit, instance.Target.Vector, spec.CastRange, out endpoint) ||
                    !spec.ApplyCastTiming(AbilityCastTiming.WindupEnd, now)))
            {
                action.End();
                return null;
            }

            instance.Context.Origin = new BattleEffectContext(unit.Id, now, abilityId: spec.AbilityId,
                actionSequence: instance.ActionSequence, ownerId: unit is BattleSummon summon ? summon.OwnerId : unit.Id);
            instance.Context.DashEnd = endpoint;
            if (!attack)
            {
                unit.Battle.GetSystem<BattleBuffSystem>().OnAbilityCommit(unit, spec);
                unit.Battle.Events.Add(new BattleEvent(BattleEventType.SkillCommitted, unit.Id, 0, unit.Id, instance.ActionSequence,
                    spec.Slot, instance.Target.Kind == BattleTargetKind.Point ? instance.Target.Vector : unit.Transform.Position, abilityId: spec.AbilityId));
            }
            if (!attack || BasicAttackInstanceHandler.Commit(unit, instance, now))
            {
                instance.Graph.AbilityWindupEndSeq();
            }
            if (spec.Ability.InputTrigger == AbilityInputTrigger.Hold)
            {
                action.ChangePhase(AbilityPhase.Holding, now, spec.Ability.Graph.HoldDuration);
            }
            else if (action.Current.Phase is not (AbilityPhase.Dashing or AbilityPhase.Channeling))
            {
                Recover(unit, instance, now);
            }
            return instance;
        }

        internal static void Recover(BattleUnit unit, AbilityInstance instance, FixedPoint now)
        {
            var action = unit.Action;
            if (instance.Spec.Slot == AbilitySlot.BasicAttack)
            {
                unit.Battle.GetSystem<BattleBuffSystem>().OnBasicAttackRecoveryStart(instance.Context);
            }
            var recovery = instance.Spec.RecoverySeconds;
            // 圆形范围技能保留落点，允许回放直接从后摇恢复。
            var point = instance.Spec.Ability.TargetType == AbilityTargetType.Point && instance.Spec.Ability.Graph.HasCircle ? action.Current.Point : default;
            var previous = action.Current.Phase;
            action.ChangePhase(AbilityPhase.Recovery, now, recovery, point);
            if (previous is AbilityPhase.Holding or AbilityPhase.Dashing)
            {
                if (previous == AbilityPhase.Holding)
                {
                    unit.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(unit, instance.CommandSeq);
                }
                unit.Battle.GetSystem<BattleBuffSystem>().EndAction(instance.Context);
            }
            instance.Graph.AbilityRecoveryStartSeq();
            if (recovery == 0)
            {
                action.End(interrupted: false);
            }
        }
    }
}
