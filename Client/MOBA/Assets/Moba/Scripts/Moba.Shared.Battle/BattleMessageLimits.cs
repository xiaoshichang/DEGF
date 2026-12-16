namespace Moba.Battle
{
    /// <summary>双端共用的单次 RPC 业务载荷限制，不含 BattleId、数组长度和传输头。</summary>
    public static class BattleMessageLimits
    {
        public const int MaxInputBytes = 1024;
        public const int MaxStateBytes = 16 * 1024;

        public static bool IsValidInput(byte[] payload) => payload is { Length: > 0 and <= MaxInputBytes };
        public static bool IsValidState(byte[] payload) => payload is { Length: > 0 and <= MaxStateBytes };
    }
}
