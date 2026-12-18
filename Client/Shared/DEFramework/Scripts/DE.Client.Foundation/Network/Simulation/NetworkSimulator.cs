#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Threading;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>每条连接一份。主线程只提交命令和读取统计，所有模拟状态由网络线程维护。</summary>
    internal sealed class NetworkSimulator
    {
        private readonly Stopwatch _clock;
        private readonly AutoResetEvent _wake;
        private readonly ConcurrentQueue<Action<NetworkSimulator>> _commands = new();
        private readonly NetworkSimulationQueue _up;
        private readonly NetworkSimulationQueue _down;
        private readonly object _statusLock = new();
        private NetworkSimulationStatus _status;
        private long _nextPublish;
        internal NetworkSimulationSettings Settings;

        internal NetworkSimulator(Stopwatch clock, AutoResetEvent wake, Action<ArraySegment<byte>> send, Action<ArraySegment<byte>> receive)
        {
            _clock = clock;
            _wake = wake;
            _up = new NetworkSimulationQueue(send);
            _down = new NetworkSimulationQueue(receive);
            SetSeed(1);
            Publish(0);
        }

        internal NetworkSimulationStatus Status
        {
            get
            {
                lock (_statusLock)
                {
                    return _status;
                }
            }
        }

        internal void Post(Action<NetworkSimulator> command)
        {
            _commands.Enqueue(command);
            _wake.Set();
        }

        internal void BeginUpdate()
        {
            while (_commands.TryDequeue(out var command))
            {
                command(this);
                Publish(_clock.ElapsedMilliseconds);
            }
        }

        internal void Send(ArraySegment<byte> packet) => _up.Submit(packet, _clock.ElapsedMilliseconds, Settings.Outgoing);
        internal void Receive(ArraySegment<byte> packet) => _down.Submit(packet, _clock.ElapsedMilliseconds, Settings.Incoming);

        internal void DeliverIncoming() => _down.Advance(_clock.ElapsedMilliseconds);

        internal void DeliverOutgoing()
        {
            long now = _clock.ElapsedMilliseconds;
            _up.Advance(now);
            if (now >= _nextPublish)
            {
                Publish(now);
            }
        }

        private void Publish(long now)
        {
            var status = new NetworkSimulationStatus
            {
                Settings = Settings,
                Outgoing = _up.ReadStats(now),
                Incoming = _down.ReadStats(now)
            };
            lock (_statusLock)
            {
                _status = status;
            }
            _nextPublish = now + 50;
        }

        internal void SetSeed(int seed)
        {
            Settings.RandomSeed = seed;
            _up.SetSeed(seed);
            _down.SetSeed(seed ^ 0x5a5a5a5a);
        }

        internal void SetEnabled(bool enabled)
        {
            Settings.Enabled = enabled;
            if (!enabled)
            {
                _up.Drain(true);
                _down.Drain(true);
            }
        }

        internal void Reset()
        {
            SetEnabled(false);
            Settings = default;
            SetSeed(1);
            _up.ResetStats();
            _down.ResetStats();
        }

        internal void StartEvent(bool hold, string direction, int durationMs)
        {
            Settings.Enabled = true;
            long until = _clock.ElapsedMilliseconds + durationMs;
            if (direction != "down")
            {
                _up.StartEvent(hold, until);
            }
            if (direction != "up")
            {
                _down.StartEvent(hold, until);
            }
        }

        // 工作线程退出后不得再向 Socket 或 KCP 交付旧连接的数据。
        internal void Clear()
        {
            _up.Drain(false);
            _down.Drain(false);
        }
    }
}
#endif
