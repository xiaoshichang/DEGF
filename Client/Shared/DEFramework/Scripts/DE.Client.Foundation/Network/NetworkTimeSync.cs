using System;
using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using DE.Share.Foundation;

namespace Assets.Scripts.DE.Client.Network
{
    /// <summary>按需注册的会话级校时系统。通过本人 RPC 采集实际承载 Avatar 的 Game 时间。</summary>
    public sealed class NetworkTimeSync : GameplaySystem
    {
        private const long BootstrapInterval = 200_000;
        private const long UnstableInterval = 500_000;
        private const long NormalInterval = 2_000_000;
        private const long JitterThreshold = 20_000;
        private const long RequestTimeout = 2_000_000;
        private const long SampleExpiry = 10_000_000;

        private Guid _source;
        private int _sequence;
        private long _sentAt;
        private long _nextSend;
        private long _lastSample;
        private bool _waiting;

        public NetworkClock Clock { get; } = new NetworkClock();

        /// <summary>随 GameInstance 监听路由变化，等待本人完整入场后开始采样。</summary>
        public override void Initialize()
        {
            base.Initialize();
            GameInstance.CurrentSpaceChanged += OnSpaceChanged;
        }

        public override void Update()
        {
            base.Update();
            var player = GameInstance.PlayerAvatar;
            if (player?.IsSpaceEntryComplete != true || !AuthModule.Instance.IsAuthenticated)
            {
                if (_waiting || _source != Guid.Empty)
                {
                    Reset();
                }
                return;
            }

            long now = MonotonicTime.NowMicroseconds;
            if (_source != Guid.Empty && now - _lastSample >= SampleExpiry)
            {
                Reset();
            }
            Clock.AdvanceTo(now);
            // 同时至多一条请求。超时后换序号重采，卡顿恢复时不补发历史请求。
            if (_waiting ? now - _sentAt < RequestTimeout : now < _nextSend)
            {
                return;
            }
            _sequence = unchecked(_sequence + 1);
            _sentAt = now;
            _waiting = player.CallServer("RequestTimeSync", _sequence, (ulong)now);
            _nextSend = now + UnstableInterval;
        }

        internal void Receive(int sequence, ulong sent, Guid source, ulong receivedByGame, ulong sentByGame, long now)
        {
            if (!_waiting || sequence != _sequence || sent != (ulong)_sentAt)
            {
                return;
            }
            _waiting = false;
            long elapsed = now - _sentAt;
            if (elapsed < 0 || elapsed >= RequestTimeout || source == Guid.Empty || sentByGame < receivedByGame
                || sentByGame > long.MaxValue || sentByGame - receivedByGame > (ulong)elapsed)
            {
                return;
            }
            if (_source != source || now - _lastSample >= SampleExpiry)
            {
                Clock.Reset();
                _source = source;
            }
            _lastSample = now;
            Clock.AdvanceTo(now);
            Clock.AddSample(_sentAt, (long)receivedByGame, (long)sentByGame);
            long interval = !Clock.IsSynchronized ? BootstrapInterval : Clock.Jitter >= JitterThreshold ? UnstableInterval : NormalInterval;
            _nextSend = _sentAt + interval;
        }

        private void OnSpaceChanged(ClientSpaceEntity space)
        {
            if (space == null)
            {
                Reset();
                return;
            }
            _waiting = false;
            _nextSend = 0;
            Clock.AwaitSourceConfirmation();
        }

        private void Reset()
        {
            _waiting = false;
            _source = Guid.Empty;
            _nextSend = 0;
            Clock.Reset();
        }

        /// <summary>解绑空间通知并废弃在途响应。序号跨重置保留，避免与旧请求复用。</summary>
        public override void UnInitialize()
        {
            GameInstance.CurrentSpaceChanged -= OnSpaceChanged;
            Reset();
            base.UnInitialize();
        }
    }
}
