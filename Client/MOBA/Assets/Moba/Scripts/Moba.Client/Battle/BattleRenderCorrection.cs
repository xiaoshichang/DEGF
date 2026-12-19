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
            if (delta.sqrMagnitude > MaxOffset * MaxOffset || _smoother.Offset.sqrMagnitude > MaxOffset * MaxOffset)
            {
                Reset();
                return;
            }
            ConstrainOffset(after, radius, navigation);
        }

        internal Vector3 Apply(Vector3 position, in BattleHeroState hero, BattleNavigationSystem navigation)
        {
            if (hero.Movement.IsBlocked || _smoother.Offset.sqrMagnitude > MaxOffset * MaxOffset)
            {
                Reset();
            }
            else if (_smoother.Offset.sqrMagnitude > 0)
            {
                // 英雄可能已绕过墙角。裁剪后的候选点也不能从上一次显示位置切过障碍。
                ConstrainOffset(position, hero.CollisionRadius, navigation);
                Vector3 candidate = position + _smoother.Offset;
                if (!_lastDisplayed.HasValue || navigation.CanMove(ToGround(_lastDisplayed.Value), ToGround(candidate), hero.CollisionRadius))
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

        // 用和逻辑移动相同的墙面裁剪规则，只修改显示误差，保留沿墙方向的平滑速度。
        private void ConstrainOffset(Vector3 origin, FixedPoint radius, BattleNavigationSystem navigation)
        {
            Vector3 offset = _smoother.Offset;
            var start = ToGround(origin);
            var end = ToGround(origin + offset);
            var clipped = navigation.MoveAndSlide(start, end - start, radius);
            if (clipped != end)
            {
                if (clipped.X != end.X)
                {
                    offset.x = clipped.X.ToFloat() - origin.x;
                }
                if (clipped.Y != end.Y)
                {
                    offset.z = clipped.Y.ToFloat() - origin.z;
                }
                _smoother.ClipOffset(offset);
            }
        }

        private static FixedVector2 ToGround(Vector3 point) => new FixedVector2((FixedPoint)point.x, (FixedPoint)point.z);

        internal void Reset()
        {
            _smoother.Reset();
            _lastDisplayed = null;
        }
    }
}
