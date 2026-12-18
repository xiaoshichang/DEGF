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

        internal static Pose Sample(in BattleHeroState from, in BattleHeroState to, float alpha,
            BattleNavigationSystem navigation, out bool moving)
        {
            moving = from.Position != to.Position;
            var start = ToPose(from.Position, from.Direction);
            if (alpha <= 0)
            {
                return start;
            }

            var position = start.position;
            if (from.Position != to.Position)
            {
                var corners = PassedCorners(from, to);
                var end = ToWorld(to.Position);
                if (!corners.IsEmpty)
                {
                    float distance = 0;
                    var point = position;
                    foreach (var corner in corners)
                    {
                        var next = ToWorld(corner);
                        distance += Vector3.Distance(point, next);
                        point = next;
                    }
                    distance += Vector3.Distance(point, end);
                    position = AlongPath(position, corners, end, distance * alpha);
                }
                else if (navigation.CanMove(from.Position, to.Position, from.CollisionRadius))
                {
                    position = Vector3.Lerp(position, end, alpha);
                }
                else
                {
                    // 无法还原拐点且直线受阻时，保持前帧姿态直到下一帧生效。
                    return start;
                }
            }

            var rotation = Quaternion.Slerp(start.rotation, Quaternion.LookRotation(ToWorld(to.Direction)), alpha);
            return new Pose(position, rotation);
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
