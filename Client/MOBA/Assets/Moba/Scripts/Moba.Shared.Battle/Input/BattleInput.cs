using System;

namespace Moba.Battle
{
    /// <summary>单条玩家指令。身份由当前对局和会话确定，载荷只包含该指令的业务参数。</summary>
    public readonly struct BattleInput
    {
        // 权威和预测按相同的每人每帧预算消费指令。
        public const int MaxCommandsPerFrame = 8;
        public const int MaxFutureFrames = 4;

        internal BattleInput(uint commandSeq, ulong targetFrameID, byte commandType, ReadOnlyMemory<byte> payload)
        {
            CommandSeq = commandSeq;
            TargetFrameID = targetFrameID;
            CommandType = commandType;
            Payload = payload;
        }

        public uint CommandSeq { get; }

        /// <summary>客户端建议执行帧。零表示按收包时刻调度，实际执行帧由服务器决定。</summary>
        public ulong TargetFrameID { get; }

        public byte CommandType { get; }
        public ReadOnlyMemory<byte> Payload { get; }
    }
}
