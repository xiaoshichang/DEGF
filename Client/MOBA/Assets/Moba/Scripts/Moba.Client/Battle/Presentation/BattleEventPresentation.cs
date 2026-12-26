using System.Collections.Generic;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>仅持有当前仍可见的反馈。时间来自权威播放位置，暂停、倍速和回放共用一套时钟。</summary>
    internal sealed class BattleEventPresentation
    {
        internal const double Lifetime = 0.85;
        internal readonly struct Feedback
        {
            internal readonly BattleEventId Id;
            internal readonly int Slot;
            internal readonly BattleEvent Event;

            internal Feedback(BattleEventId id, int slot, BattleEvent item)
            {
                Id = id;
                Slot = slot;
                Event = item;
            }

            internal double Age(double seconds) => seconds - Id.FrameID / (double)BattleInstance.FrameRate;
        }

        private readonly ulong[] _releaseFrames = new ulong[BattleSeat.Capacity];
        private readonly List<Feedback> _active = new();
        private IReadOnlyList<HeroInitData> _heroes;
        internal IReadOnlyList<Feedback> Active => _active;
        internal double Seconds { get; private set; }

        /// <summary>本局英雄按席位排列，用于将事件目标映射到名牌。</summary>
        internal void Init(IReadOnlyList<HeroInitData> heroes) => _heroes = heroes;

        internal void Play(BattleFrameState frame)
        {
            var events = frame.Events;
            for (ushort i = 0; i < events.Length; i++)
            {
                var item = events[i];
                bool release = item.Type is BattleEventType.BasicAttackReleased or BattleEventType.SkillCommitted;
                var subject = release ? item.Source : item.Target;
                int slot = 0;
                while (_heroes[slot].EntityId != subject) ++slot;
                if (release)
                {
                    // 出手只点亮攻击者的阵营圈，命中反馈仍跟随受击者。
                    _releaseFrames[slot] = frame.FrameID;
                    continue;
                }
                _active.Add(new Feedback(new BattleEventId(frame.BattleId, frame.FrameID, i), slot, item));
            }
        }

        internal void Update(ulong frame, double alpha)
        {
            Seconds = (frame + alpha) / BattleInstance.FrameRate;
            int expired = 0;
            while (expired < _active.Count && _active[expired].Age(Seconds) >= Lifetime) ++expired;
            if (expired > 0) _active.RemoveRange(0, expired);
        }

        internal float ReleasePulse(int slot)
        {
            if (_releaseFrames[slot] == 0) return 0;
            double age = Seconds - _releaseFrames[slot] / (double)BattleInstance.FrameRate;
            return (float)System.Math.Max(0, 1 - age / 0.12);
        }

        internal void Clear()
        {
            _active.Clear();
            System.Array.Clear(_releaseFrames, 0, _releaseFrames.Length);
        }

        /// <summary>清理本局可见反馈及席位引用。</summary>
        internal void UnInit()
        {
            Clear();
            _heroes = null;
            Seconds = 0;
        }
    }
}
