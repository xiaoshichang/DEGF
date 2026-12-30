namespace Moba.Battle
{
    /// <summary>双端共用的单次 RPC 业务载荷限制，不含 BattleId、数组长度和传输头。</summary>
    public static class BattleMessageLimits
    {
        // 最短指令的序号、建议执行帧和类型各占 1 字节，允许没有业务参数。
        public const int MinInputBytes = 3;
        public const int MaxInputBytes = 1024;
        // 最短快照头含帧号、时间锚点、确认号、到达余量和类型。
        public const int MinStateBytes = 1 + 8 + 1 + 1 + 1;
        public const int MaxEventsPerFrame = 128;
        // SkillHit 还携带技能槽、实际接触位置、弹道配置与实例 ID 和销毁标记。
        public const int MaxEventBytes = 1 + MaxEventsPerFrame * (1 + 4 + 4 + 4 + 4 + 1 + 8 + 4 + 4 + 1);
        public const int MaxStateBytes = 60 * 1024;
        public const int MaxStateHeaderBytes = 10 + 8 + 5 + 1 + 1;
        public const int MaxStatePayloadBytes = MaxStateBytes - MaxStateHeaderBytes;

        public static bool IsValidInput(byte[] payload) => payload is { Length: >= MinInputBytes and <= MaxInputBytes };
        public static bool IsValidState(byte[] payload) => payload is { Length: >= MinStateBytes and <= MaxStateBytes };
    }
}
