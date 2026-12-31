using UnityEngine;

namespace Moba.Client
{
    public enum CueHost { Ability, Dash, Buff, Projectile, Attack, Area }

    /// <summary>触发时的值快照。席位下标从 0 开始，Target 为 -1 表示无目标。实例 ID 按宿主类型区分。</summary>
    public readonly struct GameplayCueParameters
    {
        public readonly CueHost Host;
        public readonly int Caster, Owner, Target;
        public readonly int AbilityId, DefinitionId;
        public readonly uint InstanceId, ActionSequence;
        public readonly Pose Pose;
        public readonly Vector3 Point;
        public readonly float Radius, InnerRadius, Duration, ActivationDelay;
        public readonly Vector3 LaunchPosition;
        public readonly int Stacks;

        internal GameplayCueParameters(CueHost host, int caster, int owner, Pose pose, Vector3 point, float radius,
            int abilityId, uint sequence, int target = -1, int definitionId = 0, uint instanceId = 0, int stacks = 0,
            Vector3 launchPosition = default, float duration = 0, float activationDelay = 0, float innerRadius = 0)
        {
            Host = host;
            Caster = caster;
            Owner = owner;
            Pose = pose;
            Point = point;
            Radius = radius;
            InnerRadius = innerRadius;
            LaunchPosition = launchPosition;
            Duration = duration;
            ActivationDelay = activationDelay;
            AbilityId = abilityId;
            ActionSequence = sequence;
            Target = target;
            DefinitionId = definitionId;
            InstanceId = instanceId;
            Stacks = stacks;
        }
    }

    /// <summary>挂在自定义动作 Prefab 的根节点。每个活跃动作独占实例，仅能修改本地表现。</summary>
    public abstract class CustomCueAction : MonoBehaviour
    {
        /// <summary>该动作第一次可见，重建持续状态时 elapsed 可能大于零。</summary>
        public virtual void Begin(in GameplayCueParameters parameters, GameplayCueEvent phase, float elapsed) { }
        /// <summary>按绝对秒数采样，暂停时可能重复收到相同时刻。不要在这里派发一次性事件。</summary>
        public abstract void Sample(in GameplayCueParameters parameters, float elapsed);
        /// <summary>宿主消失、跳转或退出时释放本次播放占用的资源。</summary>
        public virtual void End() { }
    }
}
