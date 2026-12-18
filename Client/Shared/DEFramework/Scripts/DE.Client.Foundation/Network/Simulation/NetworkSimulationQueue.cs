#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Buffers;
using System.Collections.Generic;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>只在 KCP 工作线程使用。每个方向独立保序，模拟发生在可靠传输以下。</summary>
    internal sealed class NetworkSimulationQueue
    {
        private const int MaxPackets = 4096;
        private const int MaxBytes = 4 * 1024 * 1024;
        private readonly Queue<(byte[] Buffer, int Length, long Due)> _packets = new();
        private readonly Action<ArraySegment<byte>> _deliver;
        private Random _random;
        private long _lastDue;
        private long _holdUntil;
        private long _blackoutUntil;
        private NetworkDirectionStats _stats;

        internal NetworkSimulationQueue(Action<ArraySegment<byte>> deliver)
        {
            _deliver = deliver;
        }

        internal void SetSeed(int seed) => _random = new Random(seed);

        // 同方向的新事件替换旧事件。断流期间到期的暂存包同样丢弃。
        internal void StartEvent(bool hold, long until)
        {
            _holdUntil = hold ? until : 0;
            _blackoutUntil = hold ? 0 : until;
        }

        internal void Submit(ArraySegment<byte> packet, long now, in NetworkDirectionSettings settings)
        {
            ++_stats.Packets;
            if (now < _blackoutUntil)
            {
                ++_stats.BlackedOut;
                return;
            }
            if (settings.LossRate > 0 && _random.NextDouble() < settings.LossRate)
            {
                ++_stats.Dropped;
                return;
            }

            // 只增加随机等待。后包追上前包时一起交付，不人为制造乱序。
            long due = now + settings.DelayMs + (settings.JitterMs > 0 ? _random.Next(settings.JitterMs + 1) : 0);
            if (_packets.Count == 0 && due == now && now >= _holdUntil)
            {
                _deliver(packet);
                return;
            }
            if (_packets.Count >= MaxPackets || _stats.QueuedBytes + packet.Count > MaxBytes)
            {
                ++_stats.Overflow;
                return;
            }

            // Socket 接收区和 KCP 输出区下一次调用就可能复用，只有延迟交付时才租用数组。
            var copy = ArrayPool<byte>.Shared.Rent(packet.Count);
            Buffer.BlockCopy(packet.Array, packet.Offset, copy, 0, packet.Count);
            _lastDue = _packets.Count == 0 ? due : Math.Max(due, _lastDue);
            _packets.Enqueue((copy, packet.Count, _lastDue));
            _stats.QueuedBytes += packet.Count;
        }

        internal void Advance(long now)
        {
            if (now < _holdUntil)
            {
                return;
            }
            while (_packets.Count > 0 && _packets.Peek().Due <= now)
            {
                bool drop = _packets.Peek().Due < _blackoutUntil;
                if (drop)
                {
                    ++_stats.BlackedOut;
                }
                ReleaseFirst(!drop);
            }
        }

        // 调试开关关闭时按序交付，连接销毁时只回收。交付失败仍归还当前数组。
        internal void Drain(bool deliver)
        {
            _holdUntil = _blackoutUntil = 0;
            while (_packets.Count > 0)
            {
                ReleaseFirst(deliver);
            }
        }

        private void ReleaseFirst(bool deliver)
        {
            var packet = _packets.Dequeue();
            _stats.QueuedBytes -= packet.Length;
            try
            {
                if (deliver)
                {
                    _deliver(new ArraySegment<byte>(packet.Buffer, 0, packet.Length));
                }
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(packet.Buffer);
            }
        }

        internal void ResetStats() => _stats = default;

        internal NetworkDirectionStats ReadStats(long now)
        {
            _stats.Queued = _packets.Count;
            _stats.HoldMs = Math.Max(0, _holdUntil - now);
            _stats.BlackoutMs = Math.Max(0, _blackoutUntil - now);
            return _stats;
        }
    }
}
#endif
