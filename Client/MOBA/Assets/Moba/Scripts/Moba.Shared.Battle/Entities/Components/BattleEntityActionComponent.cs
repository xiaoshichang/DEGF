#if UNITY_EDITOR || DEVELOPMENT_BUILD
#define DE_DEBUG
#endif

using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>主动作的可见阶段。序号只在当前单位内递增，零表示空闲。时间均为开局后的逻辑秒。</summary>
    public struct BattleActionState
    {
        [BattleProperty] public uint ActionSequence;
        [BattleProperty] public int AbilityId;
        [BattleProperty] public uint CommandSeq;
        [BattleProperty] public uint TargetId;
        [BattleProperty] public AbilitySlot Slot;
        [BattleProperty] public AbilityPhase Phase;
        [BattleProperty] public FixedPoint PhaseStartTime;
        [BattleProperty] public FixedPoint PhaseDuration;
        // 圆形预警与落地效果的中心，或滑步中经导航裁剪后的落点。
        [BattleProperty] public FixedVector2 Point;

        internal bool IsValid => ActionSequence == 0
            ? AbilityId == 0 && CommandSeq == 0 && TargetId == 0 && Slot == default && Phase == default && PhaseStartTime == 0 && PhaseDuration == 0
            : PhaseStartTime >= 0 && PhaseDuration >= 0 && (Slot == AbilitySlot.BasicAttack
                ? CommandSeq != 0 && TargetId != 0 : CommandSeq != 0 || TargetId == 0);
    }

    /// <summary>只保存已开始的动作。锁定、追击、按住操作均不自动创建动作。</summary>
    public sealed partial class BattleEntityActionComponent : BattleEntityComponent
    {
        internal uint LastSequence { get; private set; }

        // 实例只存在于权威端，阶段与时间以 Current 为唯一来源。调试探针只写可见阶段。
        public AbilityInstance? Instance { get; private set; }

        internal uint NextSequence() => checked(++LastSequence);

        internal void Begin(AbilitySpec spec, uint commandSeq, in BattleTarget target, FixedPoint now)
        {
            bool charge = spec.Ability.InputTrigger == AbilityInputTrigger.Charge && target.Kind == BattleTargetKind.None;
            Begin(spec.Slot, charge ? AbilityPhase.Charging : AbilityPhase.Windup, now,
                charge ? spec.Ability.MaxChargeDuration : spec.CastPointSeconds, commandSeq, target.EntityId.Value,
                target.Kind == BattleTargetKind.Point ? target.Vector : default);
            Instance = new AbilityInstance(Current.ActionSequence, spec, commandSeq, target, (BattleUnit)Owner);
        }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleActionState Current { get; private set; }

        internal void RestoreSummon(BattleActionState state) => Current = state;

        internal void Begin(AbilitySlot slot, AbilityPhase phase, FixedPoint start, FixedPoint duration,
            uint commandSeq = 0, uint targetId = 0, FixedVector2 point = default)
        {
            if (Current.ActionSequence != 0)
            {
                throw new InvalidOperationException("The unit already has an action.");
            }
            Set(NextSequence(), slot, phase, start, duration, commandSeq, targetId, point);
        }

        internal void ChangePhase(AbilityPhase phase, FixedPoint start, FixedPoint duration, FixedVector2 point = default)
        {
            if (Current.ActionSequence == 0)
            {
                throw new InvalidOperationException("No active unit action.");
            }
            Set(Current.ActionSequence, Current.Slot, phase, start, duration, Current.CommandSeq, Current.TargetId, point);
        }

        private void Set(uint sequence, AbilitySlot slot, AbilityPhase phase, FixedPoint start, FixedPoint duration,
            uint commandSeq, uint targetId, FixedVector2 point)
        {
            if (Owner.SimulationMode != BattleEntitySimulationMode.Authority || start < 0 || duration < 0)
            {
                throw new InvalidOperationException("Invalid action state.");
            }
            var unit = (BattleUnit)Owner;
            Current = new BattleActionState
            {
                AbilityId = Instance?.Spec.AbilityId ?? unit.Abilities[slot].AbilityId,
                ActionSequence = sequence, CommandSeq = commandSeq, TargetId = targetId, Point = point,
                Slot = slot, Phase = phase, PhaseStartTime = start, PhaseDuration = duration
            };
            // Clear 只清除进入阶段前已有的手动方向，之后的新起步交给动作矩阵仲裁。
            BattleCommandArbiter.RefreshMovementBlock(unit);
            if (BattleCommandArbiter.CurrentRule(unit)?.ExistingMovement == BattleExistingMovement.Clear)
            {
                unit.Intent.SetMove(default);
                unit.Movement.Stop();
            }
        }

        // 预测只恢复已确认滑步的剩余运动和后摇，不执行落地节点。
        internal void PredictLanding(FixedPoint now)
        {
            var unit = (BattleUnit)Owner;
            var phase = Current;
            phase.Phase = AbilityPhase.Recovery;
            phase.PhaseStartTime = now;
            phase.PhaseDuration = unit.Abilities[phase.Slot].RecoverySeconds;
            phase.Point = default;
            Current = phase.PhaseDuration > 0 ? phase : default;
            BattleCommandArbiter.RefreshMovementBlock(unit);
        }

        internal void End(bool interrupted = true)
        {
            var graph = Instance?.Graph;
            Instance = null;
            if (graph != null && interrupted)
            {
                var caster = graph.Context.Caster;
                if (graph.Context.Spec.Ability.InputTrigger is AbilityInputTrigger.Hold or AbilityInputTrigger.Charge)
                {
                    Owner.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(caster, Current.CommandSeq);
                }
                if (Current.Phase == AbilityPhase.Channeling)
                {
                    graph.Context.Spec.Ability.Graph.Channel.OnInterrupt?.Execute(graph.Context);
                }
                if (Current.Phase is AbilityPhase.Holding or AbilityPhase.Dashing)
                {
                    Owner.Battle.GetSystem<BattleBuffSystem>().EndAction(graph.Context);
                }
            }
            if (interrupted)
            {
                graph?.AbilityAbortSeq();
            }
            else
            {
                graph?.AbilityRecoveryEndSeq();
            }
            Current = default;
            if (Owner is BattleUnit unit)
            {
                BattleCommandArbiter.RefreshMovementBlock(unit);
            }
        }

        protected override void OnUnInit()
        {
            Instance = null;
            Current = default;
        }

#if DE_DEBUG
        internal void Probe(int step)
        {
            if (!Owner.GetComponent<BattleEntityLifeComponent>().IsAlive)
            {
                return;
            }
            var time = Owner.Battle.Time;
            switch (step)
            {
                case 0:
                case 2:
                    End();
                    Begin(AbilitySlot.Skill1, AbilityPhase.Windup, time, FixedPoint.FromRatio(1, 4));
                    break;
                case 1 when Current.ActionSequence != 0:
                    ChangePhase(AbilityPhase.Recovery, time, FixedPoint.FromRatio(1, 2));
                    break;
                case 4:
                    End();
                    break;
            }
        }
#endif
    }
}
