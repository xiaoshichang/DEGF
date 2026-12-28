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
            if (from.LifeState == BattleLifeState.Dead && alpha < 1)
            {
                return ToPose(from.Position, from.Direction);
            }
            var rotation = Quaternion.LookRotation(ToWorld(to.Direction));
            // 前摇结束前保持指向目标，防止插值提前转向出手后恢复的摇杆方向。
            if (alpha < 1 && from.Action.Phase == AbilityPhase.Windup && from.CurrentAnimation.Type == BattleAnimationType.Attack
                && to.CurrentAnimation.Type != BattleAnimationType.Attack)
            {
                rotation = Quaternion.LookRotation(ToWorld(from.Direction));
            }
            else if (!predicted && from.Direction != to.Direction)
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
            // 只对相邻权威或预测位置插值。直线受阻时保持前帧位置，禁止在表现层切过墙角。
            return navigation.CanMove(from.Position, to.Position, from.PathingRadius) ? Vector3.Lerp(start, end, alpha) : start;
        }
    }
}
