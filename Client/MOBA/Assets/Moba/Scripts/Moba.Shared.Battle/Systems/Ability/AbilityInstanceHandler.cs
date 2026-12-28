using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>推进前摇、出手和后摇。技能动作结束后，已发射的弹道继续持有本次上下文。</summary>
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
                if (phase.Phase == AbilityPhase.Dashing)
                {
                    return null;
                }
                if (phase.Phase == AbilityPhase.Windup)
                {
                    if (active.Spec.Slot != AbilitySlot.BasicAttack || active.Spec == hero.Abilities[AbilitySlot.BasicAttack])
                    {
                        return AdvanceWindup(hero, active, now);
                    }
                    // 前摇中覆盖失效或切换，终止旧图，保留意图并按当前技能重新起手。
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
            bool attack = request.Slot == AbilitySlot.BasicAttack;
            var operation = attack ? BattleOperation.BasicAttack : BattleOperation.Skill;
            if (spec.Ability.Graph == null || !spec.CanStart(now) || hero.Abilities.Restriction(operation, spec.Ability.Tags).HasValue ||
                _targeting.ValidateTarget(hero, spec, request.Target).Status != BattleTargetStatus.Ready)
            {
                return null;
            }

            if (action.Instance.HasValue)
            {
                action.End();
            }
            if (attack)
            {
                BasicAttackInstanceHandler.FaceTarget(hero, request.Target);
            }
            else
            {
                hero.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(hero, request.CommandSeq);
                if (request.Target.Kind == BattleTargetKind.Direction)
                {
                    hero.Transform.Direction = request.Target.Vector;
                }
            }
            action.Begin(spec, request, now);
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
                !attack && (hero.Abilities.Restriction(BattleOperation.Skill, spec.Ability.Tags).HasValue ||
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
                hero.Battle.Events.Add(new BattleEvent(BattleEventType.SkillCommitted, hero.Id, 0, hero.Id, instance.ActionSequence,
                    spec.Slot, instance.Target.Kind == BattleTargetKind.Point ? instance.Target.Vector : hero.Transform.Position, abilityId: spec.AbilityId));
            }
            if (!attack || BasicAttackInstanceHandler.Commit(hero, instance, now))
            {
                instance.Graph.AbilityWindupEndSeq();
            }
            if (action.Current.Phase != AbilityPhase.Dashing)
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
            // 箭雨的落地余波以施法落点为中心，允许回放直接从后摇恢复。
            var point = instance.Spec.Ability.Graph.HasCircle ? action.Current.Point : default;
            action.ChangePhase(AbilityPhase.Recovery, now, recovery, point);
            instance.Graph.AbilityRecoveryStartSeq();
            if (recovery == 0)
            {
                action.End(interrupted: false);
            }
        }
    }
}
