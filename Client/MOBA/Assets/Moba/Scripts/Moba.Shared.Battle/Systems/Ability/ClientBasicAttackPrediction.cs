using System;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅供主控预测和离线契约使用。不会创建 AbilityInstance 或提交出手。</summary>
    public sealed class ClientBasicAttackPrediction
    {
        // 未确认输入保留首次判断。重放不得重选目标、重置起手时刻或把未起手的预约升级为预演。
        public readonly struct Request
        {
            public readonly uint CommandSeq;
            public readonly BattleTarget Target;
            public readonly FixedPoint StartTime, Windup;

            internal Request(uint commandSeq, BattleTarget target, FixedPoint start, FixedPoint windup)
            {
                CommandSeq = commandSeq;
                Target = target;
                StartTime = start;
                Windup = windup;
            }
        }

        private static readonly FixedPoint WaitAfterWindup = FixedPoint.FromRatio(1, 2);
        private readonly BattleHero _hero;
        private readonly BattleTargetingSystem _targeting;
        private ulong _confirmedFrame;
        private FixedPoint _attackClock;
        private uint _sampledCommand;
        private double _progress;

        public Request Current { get; private set; }
        public uint ConfirmedActionSequence { get; private set; }
        public uint CancelledActionSequence { get; private set; }
        public bool IsPaused => _hero.Movement.PreviewPaused;

        public ClientBasicAttackPrediction(BattleHero hero)
        {
            if (hero.SimulationMode != BattleEntitySimulationMode.Prediction)
                throw new InvalidOperationException("Attack preview requires a predicted hero.");
            _hero = hero;
            _targeting = hero.Battle.GetSystem<BattleTargetingSystem>();
        }

        public void Clear()
        {
            CancelledActionSequence = 0;
            _sampledCommand = 0;
            StopWindup();
        }

        private void StopWindup()
        {
            Current = default;
            ConfirmedActionSequence = 0;
            _hero.Movement.PreviewPaused = false;
        }

        // 批量收包也逐份观察，避免只看最后一帧而漏掉已结束的前摇。累计确认本身不代表起手。
        public void Observe(BattleFrameState frame, uint acknowledged)
        {
            ref readonly var state = ref frame.Heroes[_hero.Seat.SeatId - 1];
            if (state.LifeState != BattleLifeState.Alive)
            {
                Clear();
                return;
            }
            var action = state.Action;
            // 若权威仍保留这个动作，先撤回本地打断。未确认的起步会在还原后重新仲裁。
            if (action.ActionSequence == CancelledActionSequence) CancelledActionSequence = 0;
            if (Current.CommandSeq == 0 || acknowledged < Current.CommandSeq) return;
            if (ConfirmedActionSequence != 0)
            {
                // 动作消失且攻击时钟没有提交，说明前摇被打断。已出手则等待播放轴接管。
                if (action.ActionSequence != ConfirmedActionSequence && state.NextAttackTime == _attackClock)
                    CancelWindup(ConfirmedActionSequence);
                return;
            }
            if (action.CommandSeq != Current.CommandSeq || action.TargetId != Current.Target.EntityId.Value ||
                action.Slot != AbilitySlot.BasicAttack || action.Phase != AbilityPhase.Windup)
            {
                // 拒绝、等待、转追击、改选或首次已越过出手点，直接交还权威播放。
                Clear();
                return;
            }
            ConfirmedActionSequence = action.ActionSequence;
            _confirmedFrame = frame.FrameID;
            _attackClock = state.NextAttackTime;
            _hero.Movement.PreviewPaused = false;
        }

        private void CancelWindup(uint sequence)
        {
            CancelledActionSequence = sequence;
            StopWindup();
        }

        // 还原基准后，未确认的停步由输入队列在原顺序重新建立。已确认的动画衔接保留到播放轴追上。
        public void Restore()
        {
            if (ConfirmedActionSequence == 0) StopWindup();
        }

        public void ProcessInput(in BattleInput input, ref Request? first)
        {
            if (BattleCommandCodec.Decode(input, out var command) != BattleCommandResult.Accepted) return;
            if (command.Type == BattleCommandType.MoveDirection)
            {
                bool starting = _hero.Intent.MoveIntent.IsZero && !command.Movement.IsZero;
                var previous = _hero.Action.Current;
                var result = _hero.Battle.GetSystem<BattleIntentSystem>().ProcessCommand(_hero.Id, input.CommandSeq, command);
                if (!starting || result != BattleCommandResult.Accepted) return;
                if (previous.ActionSequence != 0 && _hero.Action.Current.ActionSequence == 0)
                    CancelWindup(previous.ActionSequence);
                else if (Interrupts(BattleOperation.Move))
                    Clear();
                return;
            }
            if (command.Type != BattleCommandType.CastAbility) return;
            if (command.Slot != AbilitySlot.BasicAttack)
            {
                var op = _hero.Definition.ConflictRules.Operation(_hero.Abilities[command.Slot].Ability);
                if (Interrupts(op)) Clear();
                return;
            }
            var spec = _hero.Abilities[AbilitySlot.BasicAttack];
            if (!first.HasValue)
            {
                first = default(Request);
                var target = _targeting.ResolveTarget(_hero, spec, command.Target);
                if (target.Status != BattleTargetStatus.Ready ||
                    (ConfirmedActionSequence == 0 && target.Target.EntityId == Current.Target.EntityId) ||
                    !CanStart(spec, target.Target)) return;
                first = new Request(input.CommandSeq, target.Target, _hero.Battle.Time, spec.CastPointSeconds);
            }
            else
            {
                var request = first.Value;
                if (request.CommandSeq == 0) return;
                if (!CanStart(spec, request.Target) ||
                    _targeting.ValidateTarget(_hero, spec, request.Target).Status != BattleTargetStatus.Ready)
                {
                    first = default(Request);
                    return;
                }
            }
            Current = first.Value;
            ConfirmedActionSequence = 0;
        }

        private bool CanStart(AbilitySpec spec, BattleTarget target)
        {
            if (!_hero.Life.IsAlive || _hero.Movement.Control == BattleMovementControl.Chase ||
                _hero.Action.Current.ActionSequence != 0 || !spec.CanStart(_hero.Battle.Time)) return false;
            return BattleCommandArbiter.Evaluate(_hero, BattleOperation.BasicAttack, target, spec.Ability.Tags,
                out var conflict, out _) == BattleCommandResult.Accepted && conflict == BattleIntentConflict.Replace;
        }

        private bool Interrupts(BattleOperation operation) => Current.CommandSeq != 0 &&
            _hero.Definition.ConflictRules.BasicAttack.TryGetAction(AbilityPhase.Windup, out var rule) &&
            rule.Incoming[operation] == BattleActionConflict.Interrupt;

        // 在整个输入队列之后、移动积分之前执行。保留摇杆和权威移动限制。
        public void FinishInput()
        {
            if (Current.CommandSeq == 0 || ConfirmedActionSequence != 0) return;
            if (_hero.Battle.Time >= Current.StartTime + Current.Windup + WaitAfterWindup ||
                _targeting.ValidateTarget(_hero, _hero.Abilities[AbilitySlot.BasicAttack], Current.Target).Status == BattleTargetStatus.Invalid)
            {
                Clear();
                return;
            }
            _hero.Movement.PreviewPaused = _hero.Definition.ConflictRules.BasicAttack.TryGetAction(
                AbilityPhase.Windup, out var rule) && rule.ExistingMovement == BattleExistingMovement.Suspend;
            BasicAttackInstanceHandler.FaceTarget(_hero, Current.Target);
        }

        // 返回前摇内的进度，1 只表示到达出手姿势。确认后让播放轴追上，不能把已显示的攻击倒回起点。
        public double? Sample(in BattleHeroState displayed, ulong renderFrame, double renderSeconds, double predictedSeconds)
        {
            if (Current.CommandSeq == 0 || displayed.LifeState != BattleLifeState.Alive) return null;
            double progress;
            if (ConfirmedActionSequence != 0 && renderFrame >= _confirmedFrame)
            {
                var action = displayed.Action;
                if (action.ActionSequence != ConfirmedActionSequence || action.Phase != AbilityPhase.Windup)
                {
                    Clear();
                    return null;
                }
                progress = BattleAttackSampling.ClipProgress(action.PhaseStartTime, action.PhaseDuration, 0, renderSeconds, 1);
            }
            else
                progress = BattleAttackSampling.ClipProgress(Current.StartTime, Current.Windup, 0, predictedSeconds, 1);

            if (_sampledCommand != Current.CommandSeq)
            {
                _sampledCommand = Current.CommandSeq;
                _progress = 0;
            }
            _progress = Math.Max(_progress, progress);
            return _progress;
        }
    }
}
