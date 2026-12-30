using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>推进前摇、出手、引导和后摇。技能动作结束后，已发射的弹道继续持有本次上下文。</summary>
    internal sealed class AbilityInstanceHandler
    {
        private readonly BattleTargetingSystem _targeting;

        internal AbilityInstanceHandler(BattleTargetingSystem targeting) => _targeting = targeting;

        internal AbilityInstance? Advance(BattleHero hero, FixedPoint now)
        {
            var action = hero.Action;
            if (action.Instance is AbilityInstance active)
            {
                var phase = action.Current;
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
                    if (active.Spec == hero.Abilities[active.Spec.Slot])
                    {
                        return AdvanceWindup(hero, active, now);
                    }
                    // 前摇中覆盖变更时中止旧前摇，普攻意图可用当前技能重新起手。
                    action.End();
                }
                else if (now >= phase.PhaseStartTime + phase.PhaseDuration)
                {
                    action.End(interrupted: false);
                }
                else if (hero.Intent.AbilityIntent is BattleAbilityIntent pending)
                {
                    var op = hero.Definition.ConflictRules.Operation(hero.Abilities[pending.Slot].Ability);
                    if (BattleCommandArbiter.CurrentRule(hero)?.Incoming[op] == BattleActionConflict.Reject)
                    {
                        return null;
                    }
                }
            }
            else if (action.Current.ActionSequence != 0)
            {
                return null; // 调试探针拥有的阶段。
            }

            if (hero.Intent.AbilityIntent is not BattleAbilityIntent request)
            {
                return null;
            }
            var spec = hero.Abilities[request.Slot];
            if (request.Slot != AbilitySlot.BasicAttack && request.OverrideBuffInstanceId != spec.OverrideBuffInstanceId)
            {
                hero.Intent.AbilityIntent = null;
                return null;
            }
            bool attack = request.Slot == AbilitySlot.BasicAttack;
            var operation = attack ? BattleOperation.BasicAttack : BattleOperation.Skill;
            if (spec.Ability.Graph == null || !spec.CanStart(now) ||
                hero.Controls.ActionRestriction(operation, spec.Ability.Tags).HasValue)
            {
                return null;
            }
            // 意图保留原始落点，预警与技能图共用起手时按当前位置复核的目标。
            var resolved = _targeting.ValidateTarget(hero, spec, request.Target);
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
                hero.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(hero, request.CommandSeq);
            }
            if (spec.Ability.TargetType == AbilityTargetType.Enemy)
            {
                BasicAttackInstanceHandler.FaceTarget(hero, resolved.Target);
            }
            else if (resolved.Target.Kind == BattleTargetKind.Direction)
            {
                hero.Transform.Direction = resolved.Target.Vector;
            }
            action.Begin(spec, request.CommandSeq, resolved.Target, now);
            var instance = action.Instance.Value;
            if (!instance.Graph.AbilityInitSeq() || !attack && !spec.ApplyCastTiming(AbilityCastTiming.WindupStart, now) ||
                !instance.Graph.AbilityWindupStartSeq())
            {
                action.End();
                return null;
            }
            return AdvanceWindup(hero, instance, now);
        }

        private AbilityInstance? AdvanceWindup(BattleHero hero, in AbilityInstance instance, FixedPoint now)
        {
            var action = hero.Action;
            var phase = action.Current;
            var spec = instance.Spec;
            bool attack = spec.Slot == AbilitySlot.BasicAttack;
            var end = phase.PhaseStartTime + phase.PhaseDuration;
            if (!attack && now < end)
            {
                return null;
            }

            var target = _targeting.ValidateTarget(hero, spec, instance.Target);
            if (attack && target.Status != BattleTargetStatus.Invalid)
            {
                // 攻击期间持续面向目标。短暂出圈不重置前摇，到期仍超距才交回追击。
                BasicAttackInstanceHandler.FaceTarget(hero, instance.Target);
                if (now < end || now < spec.NextAttackTime)
                {
                    return null;
                }
            }
            FixedVector2 endpoint = default;
            if (target.Status != BattleTargetStatus.Ready ||
                !attack && (hero.Controls.Restriction(BattleOperation.Skill, spec.Ability.Tags).HasValue ||
                    spec.Ability.Graph.HasDash && !DashNode.TryEndpoint(hero, instance.Target.Vector, spec.CastRange, out endpoint) ||
                    !spec.ApplyCastTiming(AbilityCastTiming.WindupEnd, now)))
            {
                action.End();
                return null;
            }

            instance.Context.Origin = new BattleEffectContext(hero.Id, now, abilityId: spec.AbilityId, actionSequence: instance.ActionSequence);
            instance.Context.DashEnd = endpoint;
            if (!attack)
            {
                hero.Battle.GetSystem<BattleBuffSystem>().OnAbilityCommit(hero, spec);
                hero.Battle.Events.Add(new BattleEvent(BattleEventType.SkillCommitted, hero.Id, 0, hero.Id, instance.ActionSequence,
                    spec.Slot, instance.Target.Kind == BattleTargetKind.Point ? instance.Target.Vector : hero.Transform.Position, abilityId: spec.AbilityId));
            }
            if (!attack || BasicAttackInstanceHandler.Commit(hero, instance, now))
            {
                instance.Graph.AbilityWindupEndSeq();
            }
            if (spec.Ability.InputTrigger == AbilityInputTrigger.Hold)
            {
                action.ChangePhase(AbilityPhase.Holding, now, spec.Ability.Graph.HoldDuration);
            }
            else if (action.Current.Phase is not (AbilityPhase.Dashing or AbilityPhase.Channeling))
            {
                Recover(hero, instance, now);
            }
            return instance;
        }

        internal static void Recover(BattleHero hero, AbilityInstance instance, FixedPoint now)
        {
            var action = hero.Action;
            if (instance.Spec.Slot == AbilitySlot.BasicAttack)
            {
                hero.Battle.GetSystem<BattleBuffSystem>().OnBasicAttackRecoveryStart(instance.Context);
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
                    hero.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(hero, instance.CommandSeq);
                }
                hero.Battle.GetSystem<BattleBuffSystem>().EndAction(instance.Context);
            }
            instance.Graph.AbilityRecoveryStartSeq();
            if (recovery == 0)
            {
                action.End(interrupted: false);
            }
        }
    }
}
