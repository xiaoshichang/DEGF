using System;

namespace Moba.Battle
{
    /// <summary>每局一个播放游标。以完整帧为单位交付，旧帧和同帧重绘都不会重复派发。</summary>
    public sealed class BattleEventCursor
    {
        public ulong LastConsumedFrameID { get; private set; }

        public void Reset(ulong baseline) => LastConsumedFrameID = baseline;

        /// <summary>缺口之后的第一帧只是新的状态基准。连续的全量帧无需重置。</summary>
        public bool Align(ulong oldest)
        {
            if (oldest <= LastConsumedFrameID || oldest - LastConsumedFrameID == 1)
            {
                return false;
            }
            Reset(oldest);
            return true;
        }

        public void Advance(ulong target, Action<ulong> consume)
        {
            while (LastConsumedFrameID < target)
            {
                consume(LastConsumedFrameID + 1);
                LastConsumedFrameID++;
            }
        }
    }
}
