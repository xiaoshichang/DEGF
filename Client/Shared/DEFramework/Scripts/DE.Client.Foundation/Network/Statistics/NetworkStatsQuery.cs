#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Buffers.Binary;
using Assets.Scripts.DE.Share;
using DE.Share.Foundation;

namespace Assets.Scripts.DE.Client.Network
{
    public partial class NetworkModule
    {
        public NetworkStatisticsSnapshot LocalStatistics => _Session?.Statistics.Read() ?? default;
        public NetworkStatisticsSnapshot RemoteStatistics => StatsQuery?.Snapshot ?? default;
        public bool HasFreshRemoteStatistics => StatsQuery is { Sequence: > 0, Stale: false };
        internal NetworkStatsQuery StatsQuery => _Session?.StatsQuery;
        internal void RecordReceivedFrame(int length) => _Session.Statistics.ReceivedFrame(length);
        internal void ReceiveStatistics(byte[] payload) => StatsQuery.Receive(payload);
    }

    // 主线程按连接保存最近的查询，不跨进程比较单调时钟。
    internal sealed class NetworkStatsQuery
    {
        private const int Slots = 16;
        private const int PayloadSize = 228;
        private const uint Version = 1;
        private readonly long[] _sent = new long[Slots];
        private uint _sequence;
        private long _receivedAt, _nextRequest, _openedAt;
        internal NetworkStatisticsSnapshot Snapshot { get; private set; }
        internal uint Sequence { get; private set; }
        internal long RttMs { get; private set; }
        internal long AgeMs => (MonotonicTime.NowMicroseconds - _receivedAt) / 1000;
        internal bool Stale => Sequence == 0 ? MonotonicTime.NowMicroseconds - _openedAt >= 3_000_000
            : AgeMs >= 3000 || RttMs >= 3000;

        internal void Reset()
        {
            Array.Clear(_sent, 0, Slots);
            _openedAt = MonotonicTime.NowMicroseconds;
            Sequence = 0;
            Snapshot = default;
            _nextRequest = 0;
        }

        internal void Poll()
        {
            long now = MonotonicTime.NowMicroseconds;
            if (now < _nextRequest) return;
            _nextRequest = now + 1_000_000;
            uint seq = ++_sequence;
            _sent[seq % Slots] = now;
            var header = MessageDef.Header.CreateClient((uint)MessageDef.MessageID.CS.NetworkStatsReq, 8).Serialize();
            var frame = new byte[header.Length + 8];
            header.CopyTo(frame, 0);
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(header.Length), Version);
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(header.Length + 4), seq);
            NetworkModule.Instance.Send(frame);
        }

        internal void Receive(byte[] payload)
        {
            if (payload.Length != PayloadSize) return;
            var reader = new Reader(payload);
            if (reader.U32() != Version) return;
            uint seq = reader.U32();
            if (seq <= Sequence || seq > _sequence || _sequence - seq >= Slots || _sent[seq % Slots] == 0) return;
            uint ms = reader.U32();
            Snapshot = new NetworkStatisticsSnapshot
            {
                UdpSent = reader.Traffic(ms), UdpReceived = reader.Traffic(ms),
                MessagesSent = reader.Traffic(ms), MessagesReceived = reader.Traffic(ms),
                Kcp = new KcpStatistics
                {
                    OriginalSegments = reader.U64(), FastRetransmits = reader.U64(), TimeoutRetransmits = reader.U64(),
                    PeriodOriginal = reader.U32(), PeriodFast = reader.U32(), PeriodTimeout = reader.U32(),
                    SmoothedRttMs = reader.U32(), RttVariationMs = reader.U32(), RtoMs = reader.U32(),
                    SendWindow = reader.U32(), ReceiveWindow = reader.U32(), RemoteWindow = reader.U32(),
                    CongestionWindow = reader.U32(), CongestionControlEnabled = reader.U32() == 0,
                    Queues = reader.Queues(), SendQueueAgeMs = reader.U32(), Peaks = reader.Queues()
                }
            };
            _receivedAt = MonotonicTime.NowMicroseconds;
            RttMs = (_receivedAt - _sent[seq % Slots]) / 1000;
            Sequence = seq;
        }

        // 固定长度大端结构，字段顺序与 Gate NetworkStatistics::Reply 对应。
        private ref struct Reader
        {
            private ReadOnlySpan<byte> _data;
            internal Reader(byte[] data) => _data = data;
            internal uint U32()
            {
                uint value = BinaryPrimitives.ReadUInt32BigEndian(_data);
                _data = _data.Slice(4);
                return value;
            }
            internal ulong U64() => ((ulong)U32() << 32) | U32();
            internal NetworkTrafficStatistics Traffic(uint ms)
            {
                var value = new NetworkTrafficStatistics { TotalCount = U64(), TotalBytes = U64() };
                value.SetPeriod(U32(), U32(), U32(), ms);
                return value;
            }
            internal KcpQueues Queues() => new KcpQueues
            {
                SendQueue = U32(), SendBuffer = U32(), ReceiveBuffer = U32(), ReceiveQueue = U32()
            };
        }
    }
}
#endif
