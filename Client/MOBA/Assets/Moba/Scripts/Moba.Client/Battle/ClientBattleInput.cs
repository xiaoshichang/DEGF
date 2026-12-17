using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>本局本人所有主动指令共用一个序号空间。会话结束时随 ClientBattle 清理。</summary>
    public sealed class ClientBattleInput
    {
        private const int Capacity = 128;
        private readonly Queue<BattleInput> _pending = new Queue<BattleInput>(Capacity);
        private readonly ClientBattle _owner;

        internal ClientBattleInput(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>按提交顺序保留本局尚未确认的输入。</summary>
        public IReadOnlyCollection<BattleInput> PendingCommands => _pending;
        public uint LastSentCommandSeq { get; private set; }

        /// <summary>操作产生时立即发送。本人预测接入前使用零目标帧，避免只增加服务器等待时间。</summary>
        public bool SendCommand(byte commandType, ReadOnlySpan<byte> payload, out uint commandSeq)
        {
            return SendCommand(0, commandType, payload, out commandSeq);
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

            _pending.Enqueue(input);
            LastSentCommandSeq = next;
            commandSeq = next;
            return true;
        }

        internal void Acknowledge(uint commandSeq)
        {
            while (_pending.Count > 0 && _pending.Peek().CommandSeq <= commandSeq)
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
