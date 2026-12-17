using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>发送时的指令保持不变。实际预测执行帧只在本地记录，零表示尚未预测。</summary>
    public sealed class ClientBattleInputRecord
    {
        internal ClientBattleInputRecord(BattleInput input) => Input = input;

        public BattleInput Input { get; }
        public ulong PredictedFrameID { get; internal set; }
    }

    /// <summary>本局本人所有主动指令共用一个序号空间。会话结束时随 ClientBattle 清理。</summary>
    public sealed class ClientBattleInput
    {
        private const int Capacity = 128;
        private readonly Queue<ClientBattleInputRecord> _pending = new Queue<ClientBattleInputRecord>(Capacity);
        private readonly ClientBattle _owner;

        internal ClientBattleInput(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>按提交顺序保留本局尚未确认的输入。</summary>
        public IReadOnlyCollection<ClientBattleInputRecord> PendingCommands => _pending;
        public uint LastSentCommandSeq { get; private set; }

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

            _pending.Enqueue(new ClientBattleInputRecord(input));
            LastSentCommandSeq = next;
            commandSeq = next;
            return true;
        }

        /// <summary>只执行本轮预测中到期的指令。执行不出队，后续帧跳过已执行项，直到权威确认。</summary>
        internal void PredictInputs(FixedFrameContext context, BattleEntityId id, Action<FixedFrameContext, BattleEntityId, BattleInput> handler)
        {
            int count = 0;
            foreach (var record in _pending)
            {
                var input = record.Input;
                if (record.PredictedFrameID != 0 || input.TargetFrameID == 0)
                {
                    continue;
                }
                // 校时变化可能使后续建议帧更早，仍不能越过尚未到期的队首。
                if (input.TargetFrameID > context.FrameID || count == BattleInput.MaxCommandsPerFrame)
                {
                    break;
                }
                handler(context, id, input);
                record.PredictedFrameID = context.FrameID;
                ++count;
            }
        }

        internal void Acknowledge(uint commandSeq)
        {
            while (_pending.Count > 0 && _pending.Peek().Input.CommandSeq <= commandSeq)
            {
                _pending.Dequeue();
            }
        }

        internal void UnInit()
        {
            _pending.Clear();
            LastSentCommandSeq = 0;
        }
    }
}
