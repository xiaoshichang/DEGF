namespace Moba.Battle
{
    /// <summary>双端共用的单次 RPC 业务载荷限制，不含 BattleId、数组长度和传输头。</summary>
    public static class BattleMessageLimits
    {
        // 最短指令的序号、建议执行帧和类型各占 1 字节，允许没有业务参数。
        public const int MinInputBytes = 3;
        public const int MaxInputBytes = 1024;
        // 最短快照头含 1 字节帧号、8 字节时间锚点、1 字节确认号和 1 字节类型。
        public const int MinStateBytes = 11;
        public const int MaxStateBytes = 16 * 1024;

        public static bool IsValidInput(byte[] payload) => payload is { Length: >= MinInputBytes and <= MaxInputBytes };
        public static bool IsValidState(byte[] payload) => payload is { Length: >= MinStateBytes and <= MaxStateBytes };
    }
}
