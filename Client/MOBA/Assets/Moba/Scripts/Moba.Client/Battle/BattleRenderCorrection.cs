using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>本人位置的表现修正。正常位移来自原有的路径插值，偏移只来自同一时刻的预测差值。</summary>
    internal sealed class BattleRenderCorrection
    {
        private const float MaxOffset = 0.7f;
        private readonly BattlePositionSmoother _smoother = new BattlePositionSmoother();
        private Vector3? _lastDisplayed;

        internal bool Enabled { get; private set; } = true;

        internal void SetEnabled(bool enabled)
        {
            if (Enabled == enabled)
            {
                return;
            }
            Enabled = enabled;
            Reset();
        }

        // 本轮经过的时间只用于衰减旧偏移，随后才加入新误差。
        internal void Advance(float deltaTime) => _smoother.Advance(deltaTime);

        internal void AddCorrection(Vector3 before, Vector3 after, FixedPoint radius, BattleNavigationSystem navigation)
        {
            Vector3 delta = before - after;
            if (delta.sqrMagnitude == 0)
            {
                return;
            }
            // 校正点和最终显示位置可能相隔几个正向步，先检查校正时刻的累计偏移。
            _smoother.AddOffset(delta);
            var offset = _smoother.Offset;
            if (delta.sqrMagnitude > MaxOffset * MaxOffset || offset.sqrMagnitude > MaxOffset * MaxOffset
                || (offset.sqrMagnitude > 0 && !navigation.CanMove(ToGround(after), ToGround(after + offset), radius)))
            {
                Reset();
            }
        }

        internal Vector3 Apply(Vector3 position, in BattleHeroState hero, BattleNavigationSystem navigation)
        {
            Vector3 offset = _smoother.Offset;
            if (hero.Movement.IsBlocked || offset.sqrMagnitude > MaxOffset * MaxOffset)
            {
                Reset();
            }
            else if (offset.sqrMagnitude > 0)
            {
                // 英雄可能已绕过墙角。每次显示都检查偏移线段和上一显示位置到候选点的线段。
                Vector3 candidate = position + offset;
                var end = ToGround(candidate);
                if (navigation.CanMove(ToGround(position), end, hero.CollisionRadius)
                    && (!_lastDisplayed.HasValue || navigation.CanMove(ToGround(_lastDisplayed.Value), end, hero.CollisionRadius)))
                {
                    position = candidate;
                }
                else
                {
                    Reset();
                }
            }
            _lastDisplayed = position;
            return position;
        }

        private static FixedVector2 ToGround(Vector3 point) => new FixedVector2((FixedPoint)point.x, (FixedPoint)point.z);

        internal void Reset()
        {
            _smoother.Reset();
            _lastDisplayed = null;
        }
    }
}
