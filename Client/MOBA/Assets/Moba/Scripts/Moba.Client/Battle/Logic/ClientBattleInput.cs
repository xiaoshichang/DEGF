using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using FixedTick;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>发送时的指令保持不变。记录最近一次模拟中的实际执行帧，零表示尚未预测。</summary>
    public sealed class ClientBattleInputRecord
    {
        internal ClientBattleInputRecord(BattleInput input, ulong baseTargetFrameID)
        {
            Input = input;
            BaseTargetFrameID = baseTargetFrameID;
        }

        public BattleInput Input { get; }
        internal ClientBasicAttackPrediction.Request? AttackPreview;
        /// <summary>发送当轮按半 RTT 计算的基线，仅用于确认时统计，不参与重放。</summary>
        internal ulong BaseTargetFrameID { get; }
        public ulong PredictedFrameID { get; internal set; }
    }

    /// <summary>本局本人所有主动指令共用一个序号空间。会话结束时随 ClientBattle 清理。</summary>
    public sealed class ClientBattleInput : BattleSystem
    {
        private const int Capacity = 128;
        private readonly Queue<ClientBattleInputRecord> _pending = new Queue<ClientBattleInputRecord>(Capacity);
        private readonly ClientBattle _owner;
        private uint _lastPredictedCommandSeq;
        private (sbyte X, sbyte Y) _submitted;
        private (AbilitySlot Slot, uint Sequence) _held;
        private bool _releasePending;
        private BattleCommand? _finish;
        private (sbyte X, sbyte Y) _beforeFinish;
        private bool _stopBeforeFinish;
        private ulong _lastSampleFrameID;

        internal ClientBattleInput(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>按提交顺序保留本局尚未确认的输入。</summary>
        public IReadOnlyCollection<ClientBattleInputRecord> PendingCommands => _pending;
        public uint LastSentCommandSeq { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string AbilityDiagnostics { get; private set; } = "Last=None";
#endif
        /// <summary>触点只更新世界方向。预测和重放仅消费成功提交的量化指令。</summary>
        public Vector2 StickDirection { get; internal set; }
        internal (float StartRadius, float ReleaseRadius, float TurnDegrees) StickThresholds { get; set; } = (14, 9, 1);

        // 失焦后可能不再收到下一次 Update，释放时立即同步零方向。
        internal void ReleaseStick()
        {
            if (StickDirection == default && _submitted == default && !_finish.HasValue)
            {
                return;
            }
            StickDirection = default;
            _releasePending = _finish.HasValue || !SubmitMovement(default);
        }

        private (sbyte X, sbyte Y) StickSample =>
            ((sbyte)Mathf.RoundToInt(StickDirection.x * 127), (sbyte)Mathf.RoundToInt(StickDirection.y * 127));

        // 收尾失败时冻结松手目标及此前的摇杆采样。新的起步和技能不能越过它，也不能覆盖原来的开始序号。
        internal void FinishHeldAbility(in BattleCommand command)
        {
            if (_finish.HasValue || _held != (command.Slot, command.BeginCommandSeq))
            {
                return;
            }
            _finish = command;
            _beforeFinish = StickSample;
            _stopBeforeFinish = _releasePending;
            _releasePending = false;
            FlushFinish();
        }

        private bool FlushFinish()
        {
            if (_finish is not BattleCommand command)
            {
                return true;
            }
            if (!FlushMovement(_beforeFinish, ref _stopBeforeFinish) || !SendAtInputTime(command, out _))
            {
                return false;
            }
            _finish = null;
            return true;
        }

        internal void ForgetHeldAbility(uint sequence)
        {
            if (_held.Sequence == sequence)
            {
                _held = default;
            }
        }

        internal void CancelHeldAbility()
        {
            if (_held.Sequence == 0)
            {
                return;
            }
            FinishHeldAbility(BattleCommand.CancelAbility(_held.Slot, _held.Sequence));
        }

        // 起步和停止不等换帧，转向只采当前逻辑步前最后一次拖动。未校时时用权威帧节流。
        internal void UpdateMovement()
        {
            if (Dead)
            {
                return;
            }
            if (!FlushFinish())
            {
                return;
            }
            if (_owner.FrameStateSync.IsStopped)
            {
                ReleaseStick();
                return;
            }
            var timeline = _owner.Timeline;
            ulong frame = timeline.IsPredictionReady ? timeline.PredictionFrameID : _owner.FrameStateSync.LastAppliedServerFrameID;
            bool newStep = frame != _lastSampleFrameID;
            _lastSampleFrameID = frame;
            if (!newStep && !_releasePending && _submitted != default && StickDirection != Vector2.zero)
            {
                return;
            }
            FlushMovement(StickSample, ref _releasePending);
        }

        private bool FlushMovement((sbyte X, sbyte Y) direction, ref bool stopPending)
        {
            if (stopPending && !SubmitMovement(default))
            {
                return false;
            }
            stopPending = false;
            return SubmitMovement(direction);
        }

        private bool SubmitMovement((sbyte X, sbyte Y) direction)
        {
            if (direction == _submitted)
            {
                return true;
            }
            // 时间轴刚跨过帧边界时，这一步尚未模拟，转向可以在本步生效。
            var timeline = _owner.Timeline;
            ulong target = 0;
            if (_owner.Prediction.IsActive && timeline.IsPredictionReady)
            {
                target = timeline.PredictionFrameID > _owner.CurrentFrameID ? timeline.PredictionFrameID : timeline.InputTargetFrameID;
            }
            return SendCommand(target, BattleCommand.MoveDirection(direction.X, direction.Y), out _);
        }

        /// <summary>只有本人已开始预测才建议执行帧。未启用时仍由服务器按收到操作的时刻调度。</summary>
        public bool SendCommand(in BattleCommand command, out uint commandSeq)
        {
            commandSeq = 0;
            if (!FlushFinish())
            {
                return false;
            }
            if (command.Type != BattleCommandType.MoveDirection && !FlushMovement(StickSample, ref _releasePending))
            {
                return false;
            }
            return SendAtInputTime(command, out commandSeq);
        }

        private bool SendAtInputTime(in BattleCommand command, out uint commandSeq)
        {
            ulong targetFrameID = _owner.Prediction.IsActive ? _owner.Timeline.InputTargetFrameID : 0;
            return SendCommand(targetFrameID, command, out commandSeq);
        }

        /// <summary>本地提交成功后才占用序号。失败返回零，序号耗尽时抛出溢出异常。</summary>
        private bool SendCommand(ulong targetFrameID, in BattleCommand command, out uint commandSeq)
        {
            commandSeq = 0;
            if (Dead || _pending.Count >= Capacity || GameInstance.Instance is not MobaGameInstance game || !ReferenceEquals(game.CurrentBattle, _owner)
                || game.RoomPlayer is not { } player || !_owner.Players.TryGetLocalEntityId(out _))
            {
                return false;
            }

            uint next = checked(LastSentCommandSeq + 1);
            if (!BattleCommandCodec.TryEncode(next, targetFrameID, command, out var message, out var input)
                || !player.SendBattleInput(_owner.BattleId, message))
            {
                return false;
            }

            ulong baseline = targetFrameID == 0 ? 0 : _owner.Timeline.BaseInputTargetFrameID;
            if (baseline != 0 && targetFrameID == _owner.Timeline.PredictionFrameID)
            {
                // 在推进前提交到当前步，半 RTT 基线也取当前步，避免低估所需上行缓冲。
                --baseline;
            }
            _pending.Enqueue(new ClientBattleInputRecord(input, baseline));
            if (command.Type == BattleCommandType.MoveDirection)
            {
                _submitted = (command.Movement.DirectionX, command.Movement.DirectionY);
            }
            else if (command.Type == BattleCommandType.BeginAbility)
            {
                _held = (command.Slot, next);
            }
            else if (command.BeginCommandSeq != 0 && _held == (command.Slot, command.BeginCommandSeq))
            {
                _held = default;
            }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (command.Type != BattleCommandType.MoveDirection)
            {
                var target = command.Target;
                AbilityDiagnostics = $"Last={command.Type} Seq={next} Slot={command.Slot} Begin={command.BeginCommandSeq} " +
                    $"Target={target.Kind} Entity={target.EntityId.Value},{target.SecondEntityId.Value} Vector={target.Vector}";
            }
            _owner.Traffic.Inputs.Record(message.Length);
#endif
            LastSentCommandSeq = next;
            commandSeq = next;
            return true;
        }

        // 只回退本地消费进度。保留每条未确认输入的执行帧，避免重放时提前执行曾因排队而顺延的操作。
        internal void RestorePrediction(uint acknowledged) => _lastPredictedCommandSeq = acknowledged;

        /// <summary>正向和重模拟共用同一份 FIFO。每条指令在同一权威基准下只执行一次，确认后才出队。</summary>
        public override void FixedTick(in FixedFrameContext context)
        {
            if (!_owner.Prediction.IsActive)
            {
                return;
            }
            var attack = _owner.Prediction.Attack;
            int count = 0;
            foreach (var record in _pending)
            {
                var input = record.Input;
                if (input.CommandSeq <= _lastPredictedCommandSeq)
                {
                    continue;
                }
                // 从基准的下一帧开始逐步执行。逾期和零目标帧在首个可用步到期，不能越过尚未到期的队首。
                ulong dueFrameID = record.PredictedFrameID != 0 ? record.PredictedFrameID : input.TargetFrameID;
                if (dueFrameID > context.FrameID || count == BattleInput.MaxCommandsPerFrame)
                {
                    break;
                }
                attack.ProcessInput(input, ref record.AttackPreview);
                record.PredictedFrameID = context.FrameID;
                _lastPredictedCommandSeq = input.CommandSeq;
                ++count;
            }
            attack.FinishInput();
        }

        internal bool Dead { get; private set; }

        // 无新指令确认的快照也可能报告死亡。保留发包序号，丢弃旧生命期的预测输入和手势。
        internal void ApplyLife(BattleFrameState frame)
        {
            if (!_owner.Players.TryGetLocalEntityId(out var id))
            {
                return;
            }
            var hero = (BattleHero)_owner.Battle.GetSystem<BattleEntitySystem>().GetEntity(id);
            bool dead = frame.Heroes[hero.Seat.SeatId - 1].LifeState == BattleLifeState.Dead;
            if (dead == Dead)
            {
                return;
            }
            Dead = dead;
            if (!dead)
            {
                return;
            }
            ClearPending();
            _owner.Controls?.Cancel();
        }

        internal void Acknowledge(uint commandSeq, sbyte margin, BattleFrameState frame)
        {
            while (_pending.Count > 0 && _pending.Peek().Input.CommandSeq <= commandSeq)
            {
                // 累计确认可能跨过多条输入，只有最后一条与反馈对应。
                var record = _pending.Dequeue();
                if (record.Input.CommandSeq == commandSeq)
                {
                    _owner.NetworkStats.RecordInput(record, margin);
                }
            }

            // 累计确认也包含被拒绝的操作。没有更新的在途输入时，以同帧权威意图为准，下一次采样可补发。
            if (_pending.Count == 0 && _owner.Players.TryGetLocalEntityId(out var id))
            {
                var hero = (BattleHero)_owner.Battle.GetSystem<BattleEntitySystem>().GetEntity(id);
                var move = frame.Heroes[hero.Seat.SeatId - 1].MoveIntent;
                _submitted = (move.DirectionX, move.DirectionY);
            }
        }

        /// <summary>随本局系统一起清空未确认输入和预测消费进度。</summary>
        internal void ClearPending()
        {
            _pending.Clear();
            StickDirection = default;
            _submitted = default;
            _held = default;
            _finish = null;
            _releasePending = _stopBeforeFinish = false;
            _beforeFinish = default;
            _lastSampleFrameID = 0;
        }

        protected override void OnUnInit()
        {
            Dead = false;
            ClearPending();
            _lastPredictedCommandSeq = 0;
            LastSentCommandSeq = 0;
            base.OnUnInit();
        }
    }
}
