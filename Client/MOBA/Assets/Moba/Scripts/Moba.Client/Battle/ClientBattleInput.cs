using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using FixedTick;
using Moba.Battle;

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
        /// <summary>发送当轮按半 RTT 计算的基线，仅用于确认时统计，不参与重放。</summary>
        internal ulong BaseTargetFrameID { get; }
        public ulong PredictedFrameID { get; internal set; }
    }

    /// <summary>本局本人所有主动指令共用一个序号空间。会话结束时随 ClientBattle 清理。</summary>
    public sealed class ClientBattleInput
    {
        private const int Capacity = 128;
        private readonly Queue<ClientBattleInputRecord> _pending = new Queue<ClientBattleInputRecord>(Capacity);
        private readonly ClientBattle _owner;
        private uint _lastPredictedCommandSeq;

        internal ClientBattleInput(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>按提交顺序保留本局尚未确认的输入。</summary>
        public IReadOnlyCollection<ClientBattleInputRecord> PendingCommands => _pending;
        public uint LastSentCommandSeq { get; private set; }
        /// <summary>当前摇杆在逻辑 XY 平面上的单位方向。回中为零，不参与指令提交或重放。</summary>
        public UnityEngine.Vector2 StickDirection { get; internal set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal string LastMoveClick { get; set; } = "--";
#endif

        /// <summary>只有本人已开始预测才建议执行帧。未启用时仍由服务器按收到操作的时刻调度。</summary>
        public bool SendCommand(byte commandType, ReadOnlySpan<byte> payload, out uint commandSeq)
        {
            ulong targetFrameID = _owner.Prediction.IsActive ? _owner.Timeline.InputTargetFrameID : 0;
            return SendCommand(targetFrameID, commandType, payload, out commandSeq);
        }

        /// <summary>本地提交成功后才占用序号。失败返回零，序号耗尽时抛出溢出异常。</summary>
        internal bool SendCommand(ulong targetFrameID, byte commandType, ReadOnlySpan<byte> payload, out uint commandSeq)
        {
            commandSeq = 0;
            if (_pending.Count == Capacity || GameInstance.Instance is not MobaGameInstance game || !ReferenceEquals(game.CurrentBattle, _owner)
                || game.RoomPlayer is not { } player || !_owner.Players.TryGetLocalEntityId(out _))
            {
                return false;
            }

            uint next = checked(LastSentCommandSeq + 1);
            if (!BattleInputCodec.TryEncode(next, targetFrameID, commandType, payload, out var message, out var input)
                || !player.SendBattleInput(_owner.BattleId, message))
            {
                return false;
            }

            ulong baseline = targetFrameID == 0 ? 0 : _owner.Timeline.BaseInputTargetFrameID;
            _pending.Enqueue(new ClientBattleInputRecord(input, baseline));
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _owner.Traffic.Inputs.Record(message.Length);
#endif
            LastSentCommandSeq = next;
            commandSeq = next;
            return true;
        }

        // 只回退本地消费进度。保留每条未确认输入的执行帧，避免重放时提前执行曾因排队而顺延的操作。
        internal void RestorePrediction(uint acknowledged) => _lastPredictedCommandSeq = acknowledged;

        /// <summary>正向和重模拟共用同一份 FIFO。每条指令在同一权威基准下只执行一次，确认后才出队。</summary>
        internal void PredictInputs(FixedFrameContext context, BattleEntityId id, Action<FixedFrameContext, BattleEntityId, BattleInput> handler)
        {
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
                handler(context, id, input);
                record.PredictedFrameID = context.FrameID;
                _lastPredictedCommandSeq = input.CommandSeq;
                ++count;
            }
        }

        internal void Acknowledge(uint commandSeq, sbyte margin)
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
        }

        internal void UnInit()
        {
            _pending.Clear();
            StickDirection = default;
            _lastPredictedCommandSeq = 0;
            LastSentCommandSeq = 0;
        }
    }
}
