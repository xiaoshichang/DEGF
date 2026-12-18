#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>累计值按连接计。频率与大小使用最近一个已结束的实测周期。</summary>
    public struct NetworkTrafficStatistics
    {
        public ulong TotalCount, TotalBytes;
        public float PerSecond, BytesPerSecond, AverageBytes;
        public uint MaxBytes;
        public bool Ready;

        internal void SetPeriod(uint count, uint bytes, uint maximum, long ms)
        {
            Ready = ms > 0;
            PerSecond = Ready ? count * 1000f / ms : 0;
            BytesPerSecond = Ready ? bytes * 1000f / ms : 0;
            AverageBytes = count > 0 ? (float)bytes / count : 0;
            MaxBytes = maximum;
        }
    }

    public struct KcpQueues
    {
        public uint SendQueue, SendBuffer, ReceiveBuffer, ReceiveQueue;
        public uint WaitSend => SendQueue + SendBuffer;

        internal void Observe(in KcpQueues value)
        {
            SendQueue = Math.Max(SendQueue, value.SendQueue);
            SendBuffer = Math.Max(SendBuffer, value.SendBuffer);
            ReceiveBuffer = Math.Max(ReceiveBuffer, value.ReceiveBuffer);
            ReceiveQueue = Math.Max(ReceiveQueue, value.ReceiveQueue);
        }
    }

    public struct KcpStatistics
    {
        public uint SmoothedRttMs, RttVariationMs, RtoMs;
        public uint SendWindow, ReceiveWindow, RemoteWindow, CongestionWindow;
        public bool CongestionControlEnabled;
        public uint EffectiveSendWindow => Math.Min(Math.Min(SendWindow, RemoteWindow),
            CongestionControlEnabled ? CongestionWindow : uint.MaxValue);
        public KcpQueues Queues, Peaks;
        public uint SendQueueAgeMs;
        public ulong OriginalSegments, FastRetransmits, TimeoutRetransmits;
        public uint PeriodOriginal, PeriodFast, PeriodTimeout;

        public float RetransmitPercent
        {
            get
            {
                double repeats = (double)PeriodFast + PeriodTimeout;
                return repeats + PeriodOriginal > 0 ? (float)(100 * repeats / (repeats + PeriodOriginal)) : float.NaN;
            }
        }
    }

    public struct NetworkStatisticsSnapshot
    {
        public NetworkTrafficStatistics UdpSent, UdpReceived, MessagesSent, MessagesReceived;
        public KcpStatistics Kcp;
        // 仅客户端有跨线程队列。接收侧统计待派发的 KCP 消息块，完整 CS 帧在主线程解包后另计。
        public int PendingSendMessages, PendingReceiveChunks;
        public long SendDispatchDelayMs, ReceiveDispatchDelayMs;
    }

    /// <summary>收发路径只累计长度，不持有数据。由所属线程按实测周期结算。</summary>
    public struct NetworkTrafficMeter
    {
        private uint _count, _bytes, _maximum;
        private NetworkTrafficStatistics _value;
        public NetworkTrafficStatistics Value => _value;

        public void Record(int length)
        {
            ++_value.TotalCount;
            _value.TotalBytes += (uint)length;
            ++_count;
            _bytes += (uint)length;
            _maximum = Math.Max(_maximum, (uint)length);
        }

        public void ClosePeriod(long ms)
        {
            _value.SetPeriod(_count, _bytes, _maximum, ms);
            _count = _bytes = _maximum = 0;
        }
    }
}
#endif
