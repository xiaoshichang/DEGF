using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>主动作的可见阶段。序号只在当前英雄内递增，零表示空闲。时间均为开局后的逻辑秒。</summary>
    public struct BattleActionState
    {
        [BattleProperty] public uint ActionSequence;
        [BattleProperty] public AbilitySlot Slot;
        [BattleProperty] public AbilityPhase Phase;
        [BattleProperty] public FixedPoint PhaseStartTime;
        [BattleProperty] public FixedPoint PhaseDuration;

        internal bool IsValid => ActionSequence == 0
            ? Slot == default && Phase == default && PhaseStartTime == 0 && PhaseDuration == 0
            : PhaseStartTime >= 0 && PhaseDuration >= 0;
    }

    /// <summary>只保存已开始的动作。锁定、追击、按住操作均不自动创建动作。</summary>
    public sealed partial class BattleEntityActionComponent : BattleEntityComponent
    {
        private uint _lastSequence;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleActionState Current { get; private set; }

        internal void Begin(AbilitySlot slot, AbilityPhase phase, FixedPoint start, FixedPoint duration)
        {
            if (Current.ActionSequence != 0) throw new InvalidOperationException("The hero already has an action.");
            Set(checked(++_lastSequence), slot, phase, start, duration);
        }

        internal void ChangePhase(AbilityPhase phase, FixedPoint start, FixedPoint duration)
        {
            if (Current.ActionSequence == 0) throw new InvalidOperationException("No active hero action.");
            Set(Current.ActionSequence, Current.Slot, phase, start, duration);
        }

        private void Set(uint sequence, AbilitySlot slot, AbilityPhase phase, FixedPoint start, FixedPoint duration)
        {
            if (Owner.SimulationMode != BattleEntitySimulationMode.Authority || start < 0 || duration < 0)
                throw new InvalidOperationException("Invalid action state.");
            Current = new BattleActionState
            {
                ActionSequence = sequence, Slot = slot, Phase = phase, PhaseStartTime = start, PhaseDuration = duration
            };
        }

        internal void End() => Current = default;

#if UNITY_EDITOR || DEVELOPMENT_BUILD || (DE_SERVER && DEBUG)
        internal void Probe(int step)
        {
            if (!Owner.GetComponent<BattleEntityLifeComponent>().IsAlive) return;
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
