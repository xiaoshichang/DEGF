using System;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>将两个相邻的权威或预测状态转换为当前播放时刻的 Unity 姿态。</summary>
    internal static class BattleHeroPose
    {
        internal static Vector3 ToWorld(FixedVector2 p) => new Vector3(p.X.ToFloat(), 0, p.Y.ToFloat());

        internal static Pose ToPose(FixedVector2 position, FixedVector2 direction) =>
            new Pose(ToWorld(position), Quaternion.LookRotation(ToWorld(direction)));

        // 本人模型直接追随当前预测朝向，避免急转时叠加两次旋转插值。代理仍按播放时刻取朝向。
        internal static Pose Sample(in BattleHeroState from, in BattleHeroState to, float alpha,
            BattleNavigationSystem navigation, bool predicted)
        {
            var rotation = Quaternion.LookRotation(ToWorld(to.Direction));
            if (!predicted && from.Direction != to.Direction)
            {
                rotation = Quaternion.Slerp(Quaternion.LookRotation(ToWorld(from.Direction)), rotation, alpha);
            }
            return new Pose(SamplePosition(from, to, alpha, navigation), rotation);
        }

        internal static Vector3 SamplePosition(in BattleHeroState from, in BattleHeroState to, float alpha, BattleNavigationSystem navigation)
        {
            if (alpha >= 1)
            {
                return ToWorld(to.Position);
            }
            var start = ToWorld(from.Position);
            if (alpha <= 0 || from.Position == to.Position)
            {
                return start;
            }

            var end = ToWorld(to.Position);
            var corners = PassedCorners(from, to);
            if (corners.IsEmpty)
            {
                // 直线受阻时保持前帧位置，禁止在表现层切过墙角。
                return navigation.CanMove(from.Position, to.Position, from.CollisionRadius) ? Vector3.Lerp(start, end, alpha) : start;
            }
            float distance = 0;
            var point = start;
            foreach (var corner in corners)
            {
                var next = ToWorld(corner);
                distance += Vector3.Distance(point, next);
                point = next;
            }
            distance += Vector3.Distance(point, end);
            return AlongPath(start, corners, end, distance * alpha);
        }

        // 同一路径按游标差取经过的拐点。换路当帧也可能跨过短段，此时从新路径起点开始。
        private static ReadOnlySpan<FixedVector2> PassedCorners(in BattleHeroState from, in BattleHeroState to)
        {
            var path = to.Movement;
            if (path.Mode != BattleMovementMode.Path)
            {
                return default;
            }
            int first = 0;
            if (from.Movement.PathID == path.PathID)
            {
                first = from.Movement.NextCorner;
            }
            else if (path.PathStart != from.Position)
            {
                return default;
            }
            return path.NextCorner > first ? path.Path.Slice(first, path.NextCorner - first) : default;
        }

        private static Vector3 AlongPath(Vector3 point, ReadOnlySpan<FixedVector2> corners, Vector3 end, float distance)
        {
            foreach (var p in corners)
            {
                var corner = ToWorld(p);
                float length = Vector3.Distance(point, corner);
                if (distance <= length)
                {
                    return Vector3.MoveTowards(point, corner, distance);
                }
                distance -= length;
                point = corner;
            }
            return Vector3.MoveTowards(point, end, distance);
        }
    }
}
