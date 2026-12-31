using Assets.Scripts.DE.Client.Framework;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>毒瓶、飞溅和雾团都按表现时钟采样。区域与附着效果可以直接定位到录像中的任意时刻。</summary>
    public sealed class VenomCueAction : CustomCueAction
    {
        public enum Motion { Flask, Splash, Bubbles, Smoke, Burst, Spread }
        public Motion Effect;
        private Vector3 _start;

        public override void Begin(in GameplayCueParameters source, GameplayCueEvent phase, float elapsed)
        {
            _start = source.Pose.position + Vector3.up * 1.35f;
        }

        public override void Sample(in GameplayCueParameters source, float elapsed)
        {
            // 飞行和爆裂的 Cue 用 Speed 把各自动作的时间归一化。
            float t = Mathf.Clamp01(elapsed);
            if (Effect == Motion.Flask)
            {
                transform.position = Vector3.Lerp(_start, source.Point, t) + Vector3.up * (5 * t * (1 - t));
                transform.rotation = Quaternion.Euler(0, 35, -400 * t);
                return;
            }
            if (Effect == Motion.Burst)
            {
                SampleBurst(t);
                return;
            }
            if (Effect == Motion.Spread)
            {
                Vector3 end = transform.position + Vector3.up;
                for (int i = 0; i < transform.childCount; ++i)
                {
                    float u = Mathf.Clamp01(t * 1.3f - i * .055f);
                    var drop = transform.GetChild(i);
                    drop.position = Vector3.Lerp(source.Point + Vector3.up, end, u) + Vector3.up * (2 * u * (1 - u));
                    drop.localScale = Vector3.one * ((.17f - .022f * i) * Mathf.Max(0, Mathf.Sin(u * Mathf.PI)));
                }
                return;
            }
            if (Effect == Motion.Smoke)
            {
                SampleSmoke(elapsed, source.Duration);
                return;
            }
            for (int i = 0; i < transform.childCount; ++i)
            {
                var part = transform.GetChild(i);
                float angle = 2.4f * i;
                float f = Mathf.Repeat(i * .618f, 1);
                if (Effect == Motion.Bubbles)
                {
                    float u = Mathf.Repeat(elapsed * .84f + f, 1);
                    part.localPosition = Radial(angle + elapsed * 1.8f, .47f, .28f + u * 1.44f);
                    part.localScale = Vector3.one * ((.05f + .018f * source.Stacks) * Mathf.Sin(Mathf.PI * u));
                }
                else
                {
                    float reach = .32f + .66f * Mathf.Repeat(i * .279f, 1);
                    float height = .08f + 4 * (1 - f) * t * (1 - t);
                    part.localPosition = Radial(angle, reach * (2 - t) * t, height);
                    float size = (.13f - .075f * f) * (1 - t);
                    part.localScale = new Vector3(size, size * 2.5f, size);
                    part.localRotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg, -35);
                }
            }
        }

        private void SampleSmoke(float elapsed, float duration)
        {
            // 第一个子物体是固定边界。烟团从地面升起，消散后才重置高度。
            int count = transform.childCount - 1;
            float fade = Mathf.SmoothStep(0, 1, Mathf.Min(elapsed / .24f, (duration - elapsed) / .38f));
            for (int i = 1; i <= count; ++i)
            {
                var part = transform.GetChild(i);
                float distance = Mathf.Sqrt((i - .5f) / count);
                float variation = Mathf.Repeat(i * .373f, 1);
                float age = Mathf.Repeat(i * .271f + elapsed * (.39f + .17f * variation), 1);
                float billow = fade * Mathf.SmoothStep(0, 1, Mathf.Min(age * 5, (1 - age) * 4));
                float size = (.2f + .07f * variation) * (.92f + .22f * age) * billow;
                float drift = 2.4f * i + .13f * elapsed + .1f * Mathf.Sin(elapsed + i);
                part.localScale = new Vector3(size, (.32f + .41f * variation) * billow, size);
                part.localRotation = Quaternion.Euler(0, i * 71 + elapsed * 9, 0);
                part.localPosition = Radial(drift, distance * .72f, .04f + .47f * age * age);
            }
        }

        private void SampleBurst(float t)
        {
            // 骷髅略靠近镜头，避开英雄模型。先放大再回落，末段向上收拢。
            transform.rotation = CameraModule.Instance.OutputCamera.transform.rotation;
            var center = Vector3.up * 1.1f;
            var skull = transform.GetChild(0);
            float pop = Mathf.Clamp01(t / .18f);
            float fade = Mathf.SmoothStep(1, 0, (t - .63f) / .37f);
            float size = (.51f + .12f * (1 - t)) * (.35f + .65f * pop) * fade;
            skull.position = transform.position + center + transform.up * (.28f + .58f * t) - transform.forward;
            skull.localScale = new Vector3(size, size * (1.15f - .15f * pop), size);

            // 外层长刺先迸发，短刺错开角度随后飞散，给传播毒滴留出空隙。
            for (int i = 1; i < transform.childCount; ++i)
            {
                var fang = transform.GetChild(i);
                bool longFang = i <= 9;
                float angle = longFang ? (i - 1) * 40 : (i - 10) * 30 + 15;
                float u = Mathf.Clamp01(longFang ? t / .68f : (t - .12f) / .78f);
                float travel = u * (2 - u);
                float pulse = Mathf.Clamp01(u * 5) * (1 - travel);
                fang.localRotation = Quaternion.Euler(0, 0, angle);
                fang.position = transform.position + center + fang.up * (.16f + travel * (longFang ? 1.04f : 1.28f));
                fang.localScale = new Vector3(longFang ? .16f : .11f, longFang ? 1.16f : .64f, .4f) * pulse;
            }
        }

        private static Vector3 Radial(float angle, float radius, float height) =>
            new(Mathf.Cos(angle) * radius, height, -Mathf.Sin(angle) * radius);
    }
}
