#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace Assets.Scripts.DE.Client.Network
{
    public struct NetworkDirectionSettings
    {
        public int DelayMs;
        public int JitterMs;
        public float LossRate;
    }

    public struct NetworkSimulationSettings
    {
        public bool Enabled;
        public int RandomSeed;
        public NetworkDirectionSettings Outgoing;
        public NetworkDirectionSettings Incoming;
    }

    // 返回值是工作线程发布的副本。丢包、断流和容量溢出分别计数，单位为 UDP 数据报。
    public struct NetworkDirectionStats
    {
        public long Packets;
        public long Dropped;
        public long BlackedOut;
        public long Overflow;
        public int Queued;
        public int QueuedBytes;
        public long HoldMs;
        public long BlackoutMs;
    }

    public struct NetworkSimulationStatus
    {
        public NetworkSimulationSettings Settings;
        public NetworkDirectionStats Outgoing;
        public NetworkDirectionStats Incoming;
    }
}
#endif
