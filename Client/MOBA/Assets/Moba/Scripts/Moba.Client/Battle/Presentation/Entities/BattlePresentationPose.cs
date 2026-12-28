using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>每个实体视图独立持有的姿态。坐标转换、插值和转速限制只影响画面。</summary>
    internal sealed class BattlePresentationPose
    {
        private const float TurnSpeedDegreesPerSecond = 1440f;
        private readonly Transform _root;
        internal BattleNavigationSystem Navigation { get; }
        internal Vector3 Position => _root.position;
        internal float Scale => _root.localScale.x;
        internal Vector3 Anchor(float height) => Position + Vector3.up * (height * Scale);

        internal BattlePresentationPose(Transform root, BattleNavigationSystem navigation, Pose spawn)
        {
            _root = root;
            Navigation = navigation;
            _root.SetLocalPositionAndRotation(spawn.position, spawn.rotation);
        }

        internal static Vector3 ToWorld(FixedVector2 p) => new Vector3(p.X.ToFloat(), 0, p.Y.ToFloat());

        internal static Pose ToPose(FixedVector2 position, FixedVector2 direction) =>
            new Pose(ToWorld(position), Quaternion.LookRotation(ToWorld(direction)));

        internal Vector3 SamplePosition(FixedVector2 from, FixedVector2 to, FixedPoint radius, float alpha)
        {
            if (alpha >= 1)
            {
                return ToWorld(to);
            }
            var start = ToWorld(from);
            if (alpha <= 0 || from == to)
            {
                return start;
            }
            // 直线受阻时保持前帧位置，禁止在表现层切过墙角。
            return Navigation.CanMove(from, to, radius) ? Vector3.Lerp(start, ToWorld(to), alpha) : start;
        }

        internal static Quaternion SampleRotation(FixedVector2 from, FixedVector2 to, float alpha)
        {
            var rotation = Quaternion.LookRotation(ToWorld(to));
            return alpha >= 1 || from == to ? rotation : Quaternion.Slerp(Quaternion.LookRotation(ToWorld(from)), rotation, alpha);
        }

        // 回放直接应用采样朝向，倒拖时不依赖上一画面。
        internal void Apply(Pose pose, float scale, float? deltaSeconds)
        {
            if (Scale != scale)
            {
                _root.localScale = Vector3.one * scale;
            }
            var rotation = deltaSeconds.HasValue
                ? Quaternion.RotateTowards(_root.localRotation, pose.rotation, TurnSpeedDegreesPerSecond * deltaSeconds.Value)
                : pose.rotation;
            _root.SetLocalPositionAndRotation(pose.position, rotation);
        }
    }
}
