using FixedTick;

namespace Moba.Battle
{
    /// <summary>完成整帧输入仲裁后，先为所有英雄决定移动来源，再由移动系统统一积分。</summary>
    public sealed class BattleMovementControlSystem : BattleSystem
    {
        private BattleEntitySystem _entities;
        private BattleTargetingSystem _targeting;
        private BattleNavigationSystem _navigation;

        protected override void OnInit()
        {
            _entities = Battle.GetSystem<BattleEntitySystem>();
            _targeting = Battle.GetSystem<BattleTargetingSystem>();
            _navigation = Battle.GetSystem<BattleNavigationSystem>();
        }

        protected override void OnUnInit()
        {
            _navigation = null;
            _targeting = null;
            _entities = null;
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is not BattleHero hero || !hero.IsSimulated)
                {
                    continue;
                }

                var movement = hero.Movement;
                if (!hero.Life.IsAlive)
                {
                    movement.IsBlocked = false;
                    movement.Stop();
                    continue;
                }
                var move = hero.Intent.MoveIntent;
                // 即使玩家仍在移动，也要复核已有锁定。失效时只清除能力意图，不重新选敌。
                bool authority = hero.SimulationMode == BattleEntitySimulationMode.Authority;
                var chase = authority ? ValidateIntent(hero) : null;
                // 预测只推进从权威帧恢复的滑步后摇，没有技能实例，也不运行回调。
                var action = hero.Action.Current;
                bool predictingDashRecovery = !authority && action.Phase == AbilityPhase.Recovery &&
                    hero.Abilities[action.Slot].Ability.Graph?.HasDash == true;
                if (predictingDashRecovery && Battle.Time >= action.PhaseStartTime + action.PhaseDuration)
                {
                    hero.Action.End(interrupted: false);
                }
                else if (authority || predictingDashRecovery)
                {
                    // 暂停期间保留摇杆，只有本步确实接管移动时才提前结束后摇。
                    var rule = BattleCommandArbiter.CurrentRule(hero);
                    if (rule?.ExistingMovement == BattleExistingMovement.Suspend)
                    {
                        chase = null;
                    }
                    if ((!move.IsZero || chase.HasValue) && !movement.IsBlocked && (hero.Action.Instance.HasValue || predictingDashRecovery) &&
                        action.Phase == AbilityPhase.Recovery && rule?.Incoming[BattleOperation.Move] == BattleActionConflict.Interrupt)
                    {
                        hero.Action.End();
                    }
                }
                if (!move.IsZero)
                {
                    movement.SetManualDirection(move);
                }
                else if (chase is BattleAbilityIntent intent)
                {
                    var target = (BattleHero)_entities.GetEntity(intent.Target.EntityId);
                    var failure = BattleChase.Update(hero, intent, target.Transform.Position, _navigation, context.FrameID);
                    if (failure != BattleChaseFailure.None)
                    {
                        movement.LastChaseFailure = failure;
                        hero.Intent.AbilityIntent = null;
                        movement.Stop();
                    }
                }
                else if (authority && movement.Control != BattleMovementControl.None)
                {
                    // 预测端松手已结束方向移动，不能因本地没有能力意图而停止权威追击。
                    movement.Stop();
                }
            }
        }

        private BattleAbilityIntent? ValidateIntent(BattleHero hero)
        {
            if (hero.Intent.AbilityIntent is not BattleAbilityIntent intent)
            {
                return null;
            }
            if (BattleTargetRules.IsAlive(hero))
            {
                if (intent.Target.Kind is not (BattleTargetKind.Entity or BattleTargetKind.EntityPair))
                {
                    return null;
                }
                var result = _targeting.ValidateTarget(hero, hero.Abilities[intent.Slot], intent.Target);
                if (result.Status == BattleTargetStatus.RequiresChase)
                {
                    var ability = hero.Abilities[intent.Slot].Ability;
                    var operation = hero.Definition.ConflictRules.Operation(ability);
                    return hero.Controls.ActionRestriction(operation, ability.Tags) == BlockedIntentPolicy.Suspend ? null : intent;
                }
                if (result.Status == BattleTargetStatus.Ready)
                {
                    return null;
                }
            }

            hero.Intent.AbilityIntent = null;
            hero.Movement.LastChaseFailure = BattleChaseFailure.TargetInvalid;
            return null;
        }
    }
}
