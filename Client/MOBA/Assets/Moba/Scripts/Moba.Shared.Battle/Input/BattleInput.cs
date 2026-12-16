using System;

namespace Moba.Battle
{
    /// <summary>单条玩家指令。身份由当前对局和会话确定，载荷只包含该指令的业务参数。</summary>
    public readonly struct BattleInput
    {
        internal BattleInput(uint commandSeq, byte commandType, ReadOnlyMemory<byte> payload)
        {
            CommandSeq = commandSeq;
            CommandType = commandType;
            Payload = payload;
        }

        public uint CommandSeq { get; }
        public byte CommandType { get; }
        public ReadOnlyMemory<byte> Payload { get; }
    }
}
