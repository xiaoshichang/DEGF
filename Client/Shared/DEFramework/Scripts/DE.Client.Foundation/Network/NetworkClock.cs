using System;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>以本地单调时间估算 Game 时间，所有时间量均为微秒。仅在 IsSynchronized 时使用估算值。</summary>
    public sealed class NetworkClock
    {
        private const int BootstrapSamples = 3;
        private const int WindowSize = 16;
        private const int BestCount = 5;
        private const int SlewDivisor = 50;
        private readonly (long Rtt, long Offset)[] _samples = new (long, long)[WindowSize];
        private readonly (long Rtt, int Age, long Offset)[] _ranked = new (long, int, long)[WindowSize];
        private readonly long[] _offsets = new long[BestCount];
        private int _count;
        private int _next;
        private long _previousRtt;
        private long _localTime;
        private long _targetOffset;
        private long _slewRemainder;

        public bool IsSynchronized { get; private set; }
        public long EstimatedServerTime => _localTime + ClockOffset;
        public long ClockOffset { get; private set; }
        public long RoundTripTime { get; private set; }
        public long Jitter { get; private set; }

        /// <summary>正常运行时最多以本地经过时间的 2% 调整偏移，保留不足一微秒的校时预算。</summary>
        internal void AdvanceTo(long now)
        {
            long elapsed = now - _localTime;
            _localTime = now;
            long error = _targetOffset - ClockOffset;
            if (error == 0)
            {
                return;
            }
            long budget = (elapsed + _slewRemainder) / SlewDivisor;
            _slewRemainder = (elapsed + _slewRemainder) % SlewDivisor;
            ClockOffset += Math.Clamp(error, -budget, budget);
            if (ClockOffset == _targetOffset)
            {
                _slewRemainder = 0;
            }
        }

        /// <summary>四时间戳均已校验，T3 为最近一次 AdvanceTo 传入的本地接收时刻。</summary>
        internal void AddSample(long sent, long receivedByGame, long sentByGame)
        {
            long rtt = (_localTime - sent) - (sentByGame - receivedByGame);
            // 等价于 ((T1 - T0) + (T2 - T3)) / 2，避免两个大偏移相加溢出。
            long offset = receivedByGame - sent - rtt / 2;
            RoundTripTime = _count == 0 ? rtt : (7 * RoundTripTime + rtt) / 8;
            if (_count > 0)
            {
                Jitter = (3 * Jitter + Math.Abs(rtt - _previousRtt)) / 4;
            }
            _previousRtt = rtt;
            _samples[_next] = (rtt, offset);
            _next = (_next + 1) % WindowSize;
            _count = Math.Min(WindowSize, _count + 1);
            _targetOffset = SelectOffset();
            if (_count <= BootstrapSamples)
            {
                ClockOffset = _targetOffset;
            }
            IsSynchronized = _count >= BootstrapSamples;
        }

        // 从新到旧选择 RTT 最低的五个样本，同延迟时优先保留新样本，再取偏移中位数。
        private long SelectOffset()
        {
            for (int age = 0; age < _count; age++)
            {
                var sample = _samples[(_next + WindowSize - 1 - age) % WindowSize];
                _ranked[age] = (sample.Rtt, age, sample.Offset);
            }
            Array.Sort(_ranked, 0, _count);
            int size = Math.Min(_count, BestCount);
            for (int i = 0; i < size; i++)
            {
                _offsets[i] = _ranked[i].Offset;
            }
            Array.Sort(_offsets, 0, size);
            int mid = size / 2;
            return _offsets[mid] + (_offsets[(size - 1) / 2] - _offsets[mid]) / 2;
        }

        // 新空间可能仍由原 Game 承载。等待首个响应确认时间源，暂时保留窗口和校时进度。
        internal void AwaitSourceConfirmation() => IsSynchronized = false;

        internal void Reset()
        {
            IsSynchronized = false;
            _count = _next = 0;
            _localTime = _targetOffset = _slewRemainder = 0;
            ClockOffset = RoundTripTime = Jitter = 0;
        }
    }
}
