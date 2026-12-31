using UnityEngine;

namespace Moba.Client
{
    // 只按表现时钟采样。炮弹从创建时的位置出发，不跟随之后的英雄移动。
    public sealed class SiegeCueAction : CustomCueAction
    {
        public enum Motion { Trap, Shell, Impact, Spikes }
        public Motion Effect;
        public Transform Rim, Core, Moving;

        public override void Sample(in GameplayCueParameters source, float elapsed)
        {
            if (Effect == Motion.Trap)
            {
                float armed = source.ActivationDelay > 0 ? Mathf.Clamp01(elapsed / source.ActivationDelay) : 1;
                Rim.localScale = Vector3.one * source.Radius;
                Core.localScale = Vector3.one * (.5f + .5f * armed);
                Moving.localRotation = Quaternion.Euler(0, 90 * armed + 16 * elapsed, 0);
                Moving.localScale = Vector3.one * (.72f + .15f * Mathf.Sin(5 * elapsed));
                return;
            }
            if (Effect == Motion.Shell)
            {
                float t = Mathf.Clamp01(elapsed / source.Duration);
                Rim.localScale = Vector3.one * source.Radius;
                Core.localScale = Vector3.one * source.InnerRadius;
                Core.localRotation = Quaternion.Euler(0, t * 90, 0);
                Vector3 start = source.LaunchPosition + Vector3.up * 1.4f;
                Vector3 end = source.Point + Vector3.up * .12f;
                Moving.position = Vector3.Lerp(start, end, t) + Vector3.up * (16 * t * (1 - t));
                Vector3 velocity = end - start + Vector3.up * (16 * (1 - 2 * t));
                Moving.rotation = velocity.sqrMagnitude < .0001f ? Quaternion.identity :
                    Quaternion.FromToRotation(Vector3.forward, velocity.normalized);
                return;
            }

            // 瞬时动作由 Cue 的播放速度将秒数映射到 0～1。
            float u = Mathf.Clamp01(elapsed);
            bool spikes = Effect == Motion.Spikes;
            float radius = spikes ? .85f : source.Radius;
            float pulse = Mathf.Sin(Mathf.PI * Mathf.Sqrt(u));
            Rim.localScale = Vector3.one * (radius * Mathf.Sqrt(u));
            Rim.gameObject.SetActive(u < .8f);
            Core.localScale = Vector3.one * ((spikes ? .6f : 1.6f) * pulse);
            float spread = radius * (.2f + .8f * u);
            Moving.localScale = new Vector3(spread, (spikes ? 1.3f : 2.3f) * pulse, spread);
            Moving.localRotation = Quaternion.Euler(0, u * (spikes ? 12 : 55), 0);
        }
    }
}
