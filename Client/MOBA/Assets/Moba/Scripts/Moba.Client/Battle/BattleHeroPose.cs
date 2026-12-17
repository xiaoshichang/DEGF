using System;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>将两个只读权威状态转换为当前播放时刻的 Unity 姿态。</summary>
    internal static class BattleHeroPose
    {
        private static Vector3 ToWorld(FixedVector2 p) => new Vector3(p.X.ToFloat(), 0, p.Y.ToFloat());

        internal static Pose ToPose(FixedVector2 position, FixedVector2 direction) =>
            new Pose(ToWorld(position), Quaternion.LookRotation(ToWorld(direction)));

        internal static Pose Sample(in BattleHeroState from, in BattleHeroState to, float alpha,
            BattleNavigationSystem navigation, out bool moving)
        {
            moving = from.IsMoving;
            var start = ToPose(from.Position, from.Direction);
            if (alpha <= 0)
            {
                return start;
            }

            var position = start.position;
            if (from.Position != to.Position)
            {
                float distance = DistanceThroughCorners(from, to.Position, to.RemainingPath);
                var end = ToWorld(to.Position);
                if (distance > 0)
                {
                    int passed = from.RemainingPath.Length - to.RemainingPath.Length;
                    position = AlongPath(position, from.RemainingPath.Slice(0, passed), end, distance * alpha);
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

            moving = from.Position != to.Position;
            var rotation = Quaternion.Slerp(start.rotation, Quaternion.LookRotation(ToWorld(to.Direction)), alpha);
            return new Pose(position, rotation);
        }

        // 协议只给剩余路径。后缀、帧末位置和本帧路程都吻合时才沿旧路径经过拐点。
        private static float DistanceThroughCorners(in BattleHeroState from, FixedVector2 end, ReadOnlySpan<FixedVector2> remaining)
        {
            var path = from.RemainingPath;
            int passed = path.Length - remaining.Length;
            if (passed <= 0 || (remaining.IsEmpty && passed == 1) || !remaining.SequenceEqual(path.Slice(passed)))
            {
                return 0;
            }

            const float tolerance = 0.001f; // 位置量化及浮点换算的容差，单位为米。
            const float step = (float)BattleMovementSystem.Speed / BattleInstance.FrameRate;
            var point = ToWorld(from.Position);
            float distance = 0;
            for (int i = 0; i < passed; i++)
            {
                var corner = ToWorld(path[i]);
                distance += Vector3.Distance(point, corner);
                point = corner;
            }
            if (distance > step + tolerance)
            {
                return 0;
            }
            if (remaining.IsEmpty)
            {
                return end == path[passed - 1] ? distance : 0;
            }

            var expected = Vector3.MoveTowards(point, ToWorld(remaining[0]), Mathf.Max(0, step - distance));
            var target = ToWorld(end);
            return Vector3.Distance(expected, target) <= tolerance ? distance + Vector3.Distance(point, target) : 0;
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
