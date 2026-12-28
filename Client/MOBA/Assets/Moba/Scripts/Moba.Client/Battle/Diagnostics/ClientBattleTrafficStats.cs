#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Assets.Scripts.DE.Client.Network;
using DE.Share.Foundation;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按局统计编码后的战斗载荷，不含 Avatar RPC 和传输层开销。</summary>
    internal sealed class ClientBattleTrafficStats
    {
        private long _start = MonotonicTime.NowMicroseconds / 1000;
        internal NetworkTrafficMeter Inputs, Snapshots;
        internal ulong Full { get; private set; }
        internal ulong Delta { get; private set; }

        internal void Received(BattleFrameSnapshotType type, int bytes)
        {
            Snapshots.Record(bytes);
            if (type == BattleFrameSnapshotType.Full)
            {
                ++Full;
            }
            else
            {
                ++Delta;
            }
        }

        internal void Update()
        {
            long now = MonotonicTime.NowMicroseconds / 1000;
            if (now - _start < 1000)
            {
                return;
            }
            Inputs.ClosePeriod(now - _start);
            Snapshots.ClosePeriod(now - _start);
            _start = now;
        }
    }
}
#endif
