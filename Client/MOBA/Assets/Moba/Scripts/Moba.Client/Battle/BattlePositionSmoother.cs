using UnityEngine;

namespace Moba.Client
{
    /// <summary>只平滑位置偏移。算法参数及速度状态都留在这里，调用方只负责提交误差和推进渲染时间。</summary>
    internal sealed class BattlePositionSmoother
    {
        private const float SmoothTime = 0.08f;
        private const float MaxSpeed = 2.5f;
        private const float Epsilon = 0.005f;
        private Vector3 _velocity;

        internal Vector3 Offset { get; private set; }

        internal void AddOffset(Vector3 delta)
        {
            // 连续修正保留已有速度。反向偏移抵消时连同速度一起清零，防止下一帧再次滑动。
            SetOffset(Offset + delta);
        }

        internal void Advance(float deltaTime)
        {
            if (Offset.sqrMagnitude > 0 && deltaTime > 0)
            {
                SetOffset(Vector3.SmoothDamp(Offset, Vector3.zero, ref _velocity, SmoothTime, MaxSpeed, deltaTime));
            }
        }

        internal void ClipOffset(Vector3 value)
        {
            if (value.x != Offset.x)
            {
                _velocity.x = 0;
            }
            if (value.z != Offset.z)
            {
                _velocity.z = 0;
            }
            SetOffset(value);
        }

        private void SetOffset(Vector3 value)
        {
            if (value.sqrMagnitude <= Epsilon * Epsilon)
            {
                Reset();
                return;
            }
            Offset = value;
        }

        internal void Reset()
        {
            Offset = Vector3.zero;
            _velocity = Vector3.zero;
        }
    }
}
