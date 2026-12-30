using System;
using Collision2D;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleChaseFailure : byte
    {
        None, TargetInvalid, NoPath, CannotReachRange, PathTooLong
    }

    /// <summary>仅权威端维护。规划位置用于节流，本步目标位置在任何单位移动前取得。</summary>
    internal struct BattleChaseState
    {
        internal uint CommandSeq;
        internal BattleEntityId TargetId;
        internal FixedVector2 LastTargetPosition;
        internal FixedVector2 TargetPosition;
        internal FixedPoint LastCastRange;
        internal FixedPoint RepathElapsed;
    }

    internal static class BattleChase
    {
        internal static BattleChaseFailure Update(BattleUnit unit, in BattleAbilityIntent intent, FixedVector2 target,
            BattleNavigationSystem navigation, ulong frameId)
        {
            var movement = unit.Movement;
            var range = unit.Abilities[intent.Slot].CastRange;
            ref var chase = ref movement.Chase;
            var rules = unit.Definition.ConflictRules;
            if (movement.Control == BattleMovementControl.Chase && chase.CommandSeq == intent.CommandSeq
                && chase.TargetId == intent.Target.EntityId && chase.LastCastRange == range
                && !movement.RemainingPath.IsEmpty)
            {
                chase.TargetPosition = target;
                // 从规划时刻换算秒，避免累加 1/30 秒的定点截断误差。
                chase.RepathElapsed = FixedPoint.FromRatio((long)(frameId - movement.State.PathID), BattleInstance.FrameRate);
                if (movement.IsBlocked || movement.Speed == 0 || chase.RepathElapsed < rules.ChaseRepathInterval
                    || FixedVector2.Distance(target, chase.LastTargetPosition) < rules.ChaseRepathDistance)
                {
                    return BattleChaseFailure.None;
                }
            }

            var start = unit.Transform.Position;
            var path = navigation.FindPath(start, target, unit.Definition.PathingRadius);
            if (path.Length == 0)
            {
                return BattleChaseFailure.NoPath;
            }

            // 导航可能将目标投影到可站立区域。只接受能进入真实射程的路径，按首次入圈点裁剪。
            var from = start;
            for (int i = 0; i < path.Length; ++i)
            {
                if (i == BattleMovementCodec.MaxCorners)
                {
                    return BattleChaseFailure.PathTooLong;
                }
                if (TryEnterRange(from, path[i], target, range, out var end) && navigation.CanMove(from, end, unit.Definition.PathingRadius))
                {
                    path[i] = end;
                    Array.Resize(ref path, i + 1);
                    chase = new BattleChaseState
                    {
                        CommandSeq = intent.CommandSeq,
                        TargetId = intent.Target.EntityId,
                        LastTargetPosition = target,
                        TargetPosition = target,
                        LastCastRange = range
                    };
                    movement.SetChasePath(start, path, frameId);
                    return BattleChaseFailure.None;
                }
                from = path[i];
            }
            return BattleChaseFailure.CannotReachRange;
        }

        internal static bool TryEnterRange(FixedVector2 start, FixedVector2 end, FixedVector2 target, FixedPoint range, out FixedVector2 stop)
        {
            if (Geometry2D.Raycast(new Segment2D(start, end), new Circle2D(target, range), out var hit))
            {
                // 交点分量量化后可能略在圆外。从圆心限距，保证下一次精确距离复核仍在射程内。
                stop = FixedVector2.MoveTowards(target, hit.Point, range);
                return true;
            }
            stop = default;
            return false;
        }
    }
}
