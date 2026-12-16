using System;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>本局本人所有主动指令共用一个序号空间。会话结束时随 ClientBattle 清理。</summary>
    public sealed class ClientBattleInput
    {
        private readonly ClientBattle _owner;

        internal ClientBattleInput(ClientBattle owner)
        {
            _owner = owner;
        }

        public uint LastSentCommandSeq { get; private set; }

        /// <summary>本地提交成功后才占用序号。失败返回零，序号耗尽时抛出溢出异常。</summary>
        public bool SendCommand(byte commandType, ReadOnlySpan<byte> payload, out uint commandSeq)
        {
            commandSeq = 0;
            if (GameInstance.Instance is not MobaGameInstance game || !ReferenceEquals(game.CurrentBattle, _owner)
                || game.RoomPlayer is not { } player || !_owner.Players.TryGetLocalEntityId(out _))
            {
                return false;
            }

            uint next = checked(LastSentCommandSeq + 1);
            if (!BattleInputCodec.TryEncode(next, commandType, payload, out var message)
                || !player.SendBattleInput(_owner.BattleId, message))
            {
                return false;
            }

            LastSentCommandSeq = next;
            commandSeq = next;
            return true;
        }

        internal void UnInit() => LastSentCommandSeq = 0;
    }
}
