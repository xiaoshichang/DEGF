using Moba.Battle;

namespace Moba.Client
{
    /// <summary>每个历史槽位保存一份可恢复状态和接收者自己的进度。提交时交换缓冲区，下一次解码复用被覆盖的旧槽。</summary>
    internal sealed class BattleAuthoritativeFrame
    {
        internal BattleFrameState State { get; private set; } = new BattleFrameState();
        internal AuthoritativeFrameInfo Info { get; private set; }

        internal void Commit(ref BattleFrameState decoded, long serverTimeUs, uint acknowledged)
        {
            (State, decoded) = (decoded, State);
            Info = new AuthoritativeFrameInfo(State, serverTimeUs, acknowledged);
        }
    }
}
