using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>完成整帧输入仲裁后，先为所有单位决定移动来源，再由移动系统统一积分。</summary>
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
                if (entities[i] is not BattleUnit unit || !unit.IsSimulated)
                {
                    continue;
                }

                var movement = unit.Movement;
                if (!unit.Life.IsAlive)
                {
                    movement.IsBlocked = false;
                    movement.Stop();
                    continue;
                }
                var move = unit.Intent.MoveIntent;
                // 即使玩家仍在移动，也要复核已有锁定。失效时只清除能力意图，不重新选敌。
                bool authority = unit.SimulationMode == BattleEntitySimulationMode.Authority;
                var chase = authority ? ValidateIntent(unit) : null;
                // 预测只推进从权威帧恢复的滑步后摇，没有技能实例，也不运行回调。
                var action = unit.Action.Current;
                bool predictingDashRecovery = !authority && action.Phase == AbilityPhase.Recovery &&
                    unit.Abilities[action.Slot].Ability.Graph?.HasDash == true;
                if (predictingDashRecovery && Battle.Time >= action.PhaseStartTime + action.PhaseDuration)
                {
                    unit.Action.End(interrupted: false);
                }
                else if (authority || predictingDashRecovery)
                {
                    // 暂停期间保留摇杆，只有本步确实接管移动时才提前结束后摇。
                    var rule = BattleCommandArbiter.CurrentRule(unit);
                    if (rule?.ExistingMovement == BattleExistingMovement.Suspend)
                    {
                        chase = null;
                    }
                    if ((!move.IsZero || chase.HasValue) && !movement.IsBlocked && (unit.Action.Instance.HasValue || predictingDashRecovery) &&
                        action.Phase == AbilityPhase.Recovery && rule?.Incoming[BattleOperation.Move] == BattleActionConflict.Interrupt)
                    {
                        unit.Action.End();
                    }
                }
                if (ApplyForcedMovement(unit, context.FrameID))
                {
                    continue;
                }
                if (!move.IsZero)
                {
                    movement.SetManualDirection(move);
                }
                else if (chase is BattleAbilityIntent intent)
                {
                    var target = (BattleUnit)_entities.GetEntity(intent.Target.EntityId);
                    var failure = BattleChase.Update(unit, intent.CommandSeq, target.Id, target.Transform.Position,
                        unit.Abilities[intent.Slot].CastRange, _navigation, context.FrameID);
                    if (failure != BattleChaseFailure.None)
                    {
                        movement.LastChaseFailure = failure;
                        unit.Intent.AbilityIntent = null;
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

        private static ForcedBehavior GroundBehavior(BattleUnit unit)
        {
            var behavior = unit.Controls.Active?.ControlRule.Behavior ?? ForcedBehavior.None;
            if (behavior is not (ForcedBehavior.Charm or ForcedBehavior.Fear) ||
                unit.Definition.MovementMode != BattleUnitMovementMode.Ground ||
                unit.Controls.IsStatusActive(BattleTags.State_Control_Root))
            {
                return ForcedBehavior.None;
            }
            return behavior;
        }

        private bool ApplyForcedMovement(BattleUnit unit, ulong frameId)
        {
            var movement = unit.Movement;
            switch (GroundBehavior(unit))
            {
                case ForcedBehavior.Charm:
                {
                    var charm = unit.Controls.Active;
                    var caster = charm.Context.Caster;
                    var goal = caster.Transform.Position;
                    // 只借用追击路径，不创建普攻意图。到达或暂不可达时停步，保留控制。
                    movement.ForcedMove = (movement.Speed * FixedPoint.FromRatio(3, 5), null);
                    if (BattleTargetRules.IsWithinRange(unit.Transform.Position, goal, 1) ||
                        BattleChase.Update(unit, charm.Id, caster.Id, goal, 1, _navigation, frameId) != BattleChaseFailure.None)
                    {
                        movement.Stop();
                    }
                    return true;
                }
                case ForcedBehavior.Fear:
                {
                    var input = unit.Controls.Active.Context.Input;
                    var origin = input[input.Index("Origin")].Vector;
                    if (!FixedVector2.TryNormalize(unit.Transform.Position - origin, out var away))
                    {
                        away = unit.Transform.Direction;
                    }
                    movement.ForcedMove = (movement.Speed, away);
                    return true;
                }
                default:
                    return false;
            }
        }

        // 结算可能在移动后切换控制。动画按帧末状态判断，不能沿用本步的移动指令。
        internal static bool IsRunning(BattleUnit unit)
        {
            var movement = unit.Movement;
            if (movement.State.CanAdvance) return true;
            if (movement.Speed <= 0) return false;
            return GroundBehavior(unit) switch
            {
                ForcedBehavior.Charm => !movement.RemainingPath.IsEmpty,
                ForcedBehavior.Fear => true,
                _ => false
            };
        }

        private BattleAbilityIntent? ValidateIntent(BattleUnit unit)
        {
            if (unit.Intent.AbilityIntent is not BattleAbilityIntent intent)
            {
                return null;
            }
            if (BattleTargetRules.IsAlive(unit))
            {
                if (intent.Target.Kind is not (BattleTargetKind.Entity or BattleTargetKind.EntityPair))
                {
                    return null;
                }
                var result = _targeting.ValidateTarget(unit, unit.Abilities[intent.Slot], intent.Target);
                if (result.Status == BattleTargetStatus.RequiresChase)
                {
                    var ability = unit.Abilities[intent.Slot].Ability;
                    var operation = unit.Definition.ConflictRules.Operation(ability);
                    return unit.Controls.ActionRestriction(operation, ability.Tags) == BlockedIntentPolicy.Suspend ? null : intent;
                }
                if (result.Status == BattleTargetStatus.Ready)
                {
                    return null;
                }
            }

            unit.Intent.AbilityIntent = null;
            unit.Movement.LastChaseFailure = BattleChaseFailure.TargetInvalid;
            return null;
        }
    }
}
