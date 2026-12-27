using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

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
            private readonly Vector2 _start;
            private readonly Vector2 _travel;

            internal Feedback(BattleEventId id, int slot, BattleEvent item, Vector2 start)
            {
                Id = id;
                Slot = slot;
                Event = item;
                _start = start;
                _travel = new Vector2(Random.Range(4f, 9f),
                    start.y < 0 ? -Random.Range(30f, 36f) : Random.Range(20f, 26f));
            }

            internal float Progress(double seconds) =>
                (float)((seconds - Id.FrameID / (double)BattleInstance.FrameRate) / Lifetime);

            internal Vector2 Position(float t)
            {
                float outward = 1 - (1 - t) * (1 - t);
                float vertical = _travel.y < 0 ? t * (.6f + .4f * t) : outward;
                return _start + new Vector2(_travel.x * outward, _travel.y * vertical);
            }
        }

        private readonly ulong[] _releaseFrames = new ulong[BattleSeat.Capacity];
        private readonly List<Feedback> _active = new();
        private IReadOnlyList<HeroInitData> _heroes;
        internal IReadOnlyList<Feedback> Active => _active;
        internal double Seconds { get; private set; }

        /// <summary>本局英雄按席位排列，用于将事件目标映射到角色。</summary>
        internal void Init(IReadOnlyList<HeroInitData> heroes) => _heroes = heroes;

        internal void Play(BattleFrameState frame)
        {
            var events = frame.Events;
            for (ushort i = 0; i < events.Length; i++)
            {
                var item = events[i];
                // 扣蓝由蓝条体现，技能命中由实际结算结果反馈，均不占用飘字位置。
                if (item.Type is BattleEventType.ManaSpent or BattleEventType.SkillHit
                    or BattleEventType.Death or BattleEventType.Respawn) continue;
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
                bool downward = item.Type is BattleEventType.HealthLost or BattleEventType.ShieldAbsorbed;
                var start = ChooseStart(slot, downward, frame.FrameID / (double)BattleInstance.FrameRate);
                _active.Add(new Feedback(new BattleEventId(frame.BattleId, frame.FrameID, i), slot, item, start));
            }
        }

        // 横向始终贴近胸口。沿 Y 轴从近到远分段随机取点，优先保留一个数字的间距。
        private Vector2 ChooseStart(int slot, bool downward, double seconds)
        {
            const float spacing = 20f;
            float x = Random.Range(2f, 7f);
            float bestY = 0;
            float bestGap = -1;
            for (int attempt = 0; attempt < 6; ++attempt)
            {
                float height = Random.Range(6f, 10f) + 4f * attempt;
                float y = downward ? -height : height;
                float gap = spacing;
                for (int i = _active.Count - 1; i >= 0; --i)
                {
                    var other = _active[i];
                    float t = other.Progress(seconds);
                    if (t >= 1) break;
                    if (other.Slot != slot) continue;
                    gap = Mathf.Min(gap, Mathf.Abs(y - other.Position(t).y));
                }
                if (gap <= bestGap) continue;
                bestY = y;
                bestGap = gap;
                if (gap >= spacing) break;
            }
            return new Vector2(x, bestY);
        }

        internal void Update(ulong frame, double alpha)
        {
            Seconds = (frame + alpha) / BattleInstance.FrameRate;
            int expired = 0;
            while (expired < _active.Count && _active[expired].Progress(Seconds) >= 1) ++expired;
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
