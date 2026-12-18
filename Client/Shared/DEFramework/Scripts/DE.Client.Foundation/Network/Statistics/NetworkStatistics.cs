#if UNITY_EDITOR || DEVELOPMENT_BUILD
using kcp2k;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>一条 KCP 连接一份。网络线程采样并发布值副本，主线程只补充自己拆出的完整消息。</summary>
    internal sealed class NetworkStatistics
    {
        private readonly object _lock = new();
        private NetworkStatisticsSnapshot _published;
        private KcpStatistics _kcp;
        private KcpQueues _peaks;
        private long _periodStart, _nextPublish;
        private ulong _original, _fast, _timeout;
        internal NetworkTrafficMeter Up, Down, Sent;
        private NetworkTrafficMeter _received;
        private long _receiveStart;

        internal NetworkStatisticsSnapshot Read()
        {
            NetworkStatisticsSnapshot copy;
            lock (_lock) copy = _published;
            copy.MessagesReceived = _received.Value;
            return copy;
        }

        internal void ReceivedFrame(int bytes) => _received.Record(bytes);

        internal void TickMain(long now)
        {
            if (now - _receiveStart < 1000) return;
            _received.ClosePeriod(now - _receiveStart);
            _receiveStart = now;
        }

        // 在 Receive 排空前也采样，避免正常的逐帧排空掩盖批量到包峰值。
        internal void Observe(Kcp kcp)
        {
            _kcp.Queues = new KcpQueues
            {
                SendQueue = (uint)kcp.snd_queue.Count, SendBuffer = (uint)kcp.snd_buf.Count,
                ReceiveBuffer = (uint)kcp.rcv_buf.Count, ReceiveQueue = (uint)kcp.rcv_queue.Count
            };
            _peaks.Observe(_kcp.Queues);
        }

        internal bool Due(long now) => now >= _nextPublish;

        internal void Publish(Kcp kcp, long now, int sending, int receiving, long sendMs, long receiveMs)
        {
            _nextPublish = now + 100;
            _kcp.SmoothedRttMs = (uint)kcp.rx_srtt;
            _kcp.RttVariationMs = (uint)kcp.rx_rttval;
            _kcp.RtoMs = (uint)kcp.rx_rto;
            _kcp.SendWindow = kcp.snd_wnd;
            _kcp.ReceiveWindow = kcp.rcv_wnd;
            _kcp.RemoteWindow = kcp.rmt_wnd;
            _kcp.CongestionWindow = kcp.cwnd;
            _kcp.CongestionControlEnabled = !kcp.nocwnd;
            _kcp.SendQueueAgeMs = kcp.snd_queue.Count == 0 ? 0 : unchecked(kcp.current - kcp.snd_queue.Peek().ts);
            _kcp.OriginalSegments = kcp.originalSegments;
            _kcp.FastRetransmits = kcp.fastRetransmits;
            _kcp.TimeoutRetransmits = kcp.timeoutRetransmits;
            long ms = now - _periodStart;
            if (ms >= 1000)
            {
                _periodStart = now;
                Up.ClosePeriod(ms);
                Down.ClosePeriod(ms);
                Sent.ClosePeriod(ms);
                _kcp.Peaks = _peaks;
                _peaks = default;
                _kcp.PeriodOriginal = (uint)(_kcp.OriginalSegments - _original);
                _kcp.PeriodFast = (uint)(_kcp.FastRetransmits - _fast);
                _kcp.PeriodTimeout = (uint)(_kcp.TimeoutRetransmits - _timeout);
                _original = _kcp.OriginalSegments;
                _fast = _kcp.FastRetransmits;
                _timeout = _kcp.TimeoutRetransmits;
            }
            var snapshot = new NetworkStatisticsSnapshot
            {
                UdpSent = Up.Value, UdpReceived = Down.Value, MessagesSent = Sent.Value,
                Kcp = _kcp, PendingSendMessages = sending, PendingReceiveChunks = receiving,
                SendDispatchDelayMs = sendMs, ReceiveDispatchDelayMs = receiveMs
            };
            lock (_lock) _published = snapshot;
        }
    }
}
#endif
