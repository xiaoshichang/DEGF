using System;
using System.Diagnostics;
using Assets.Scripts.DE.Client.Framework;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>单局客户端驱动，按本地时间推进共享模拟，并在每个渲染帧更新表现。</summary>
    public sealed class ClientBattle
    {
        private const int MaxTicksPerUpdate = 4;
        private readonly FixedTickClock _clock = new FixedTickClock(BattleInstance.TickRate, Stopwatch.Frequency);
        private readonly BattlePlayerBindings _players = new BattlePlayerBindings();
        private Guid _localAvatarId;
        private Action<FixedTickContext> _onFixedTick;
        private long _lastTimestamp;

        internal ClientBattle()
        {
        }

        public Guid BattleId { get; private set; }
        public BattleInstance Battle { get; } = new BattleInstance();
        public BattlePresentation Presentation { get; } = new BattlePresentation();
        public int TickRate => _clock.TickRate;
        public ulong CurrentTick => Battle.CurrentTick;
        public long PendingTicks => _clock.PendingTicks;
        public double InterpolationAlpha => _clock.InterpolationAlpha;

        /// <summary>初始化共享模拟和表现绑定，准备完成后开始累计本局时间。</summary>
        internal void Init(Guid battleId, Guid localAvatarId, Action<FixedTickContext> onFixedTick)
        {
            BattleId = battleId;
            _localAvatarId = localAvatarId;
            Battle.Init();
            Presentation.Init();
            _onFixedTick = onFixedTick;
            _lastTimestamp = Stopwatch.GetTimestamp();
        }

        /// <summary>应用已确认属于本局的权威映射，客户端不分配实体编号。</summary>
        public void BindPlayer(Guid avatarId, BattleEntityId entityId)
        {
            if (!Battle.IsInitialized)
            {
                throw new InvalidOperationException("Only an active battle can bind players.");
            }
            _players.Bind(avatarId, entityId);
        }

        public bool TryGetLocalEntityId(out BattleEntityId entityId) => _players.TryGetEntityId(_localAvatarId, out entityId);

        public bool TryGetEntityId(Guid avatarId, out BattleEntityId entityId) => _players.TryGetEntityId(avatarId, out entityId);

        public bool TryGetAvatarId(BattleEntityId entityId, out Guid avatarId) => _players.TryGetAvatarId(entityId, out avatarId);

        public bool UnbindPlayer(Guid avatarId) => _players.Unbind(avatarId);

        /// <summary>只有本局已绑定的本人可以提交输入，指令执行者由服务端确定。</summary>
        public bool SendInput(byte[] payload)
        {
            return BattleMessageLimits.IsValidInput(payload) && TryGetLocalEntityId(out _)
                && GameInstance.Instance is MobaGameInstance game && ReferenceEquals(game.CurrentBattle, this)
                && game.RoomPlayer is { } player && player.SendBattleInput(BattleId, payload);
        }

        /// <summary>在收包阶段同步交付当前对局的状态载荷，订阅者应缓存后在逻辑帧阶段处理。</summary>
        public event Action<ReadOnlyMemory<byte>> StateReceived;

        internal void ReceiveState(byte[] payload)
        {
            StateReceived?.Invoke(payload);
        }

        /// <summary>先按固定步长推进模拟并采样，再对最近两步插值一次，零逻辑步时仍更新表现。</summary>
        internal void Update()
        {
            long now = Stopwatch.GetTimestamp();
            _clock.Advance(now - _lastTimestamp);
            _lastTimestamp = now;

            for (int i = 0; i < MaxTicksPerUpdate && _clock.TryConsumeTick(out var context); ++i)
            {
                Battle.FixedTick(context);
                _onFixedTick?.Invoke(context);
                // 结束战斗后不再补帧或采样姿态。
                if (!Battle.IsInitialized)
                {
                    return;
                }
                Presentation.CaptureTick();
            }
            Presentation.Interpolate((float)InterpolationAlpha);
        }

        /// <summary>解除本局回调、视图和主控关系后释放碰撞世界，场景对象仍由创建方销毁。</summary>
        internal void UnInit()
        {
            _onFixedTick = null;
            StateReceived = null;
            _clock.Reset();
            Presentation.UnInit();
            _players.Clear();
            _localAvatarId = Guid.Empty;
            BattleId = Guid.Empty;
            Battle.UnInit();
        }
    }
}
