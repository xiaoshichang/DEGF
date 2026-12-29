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
            for (int i = 0; i < transform.childCount; ++i)
            {
                var part = transform.GetChild(i);
                float angle = 2.4f * i;
                float f = Mathf.Repeat(i * .618f, 1);
                if (Effect == Motion.Smoke)
                {
                    // 边界固定，内部烟团缓慢漂移。
                    if (i == 0)
                    {
                        continue;
                    }
                    float wave = Mathf.Sin(elapsed * 1.6f + angle);
                    float size = .25f + .09f * f + .035f * wave;
                    part.localScale = new Vector3(size, .36f + f * .38f, size);
                    part.localPosition = Radial(angle + elapsed * .24f, .71f * Mathf.Sqrt(f), .16f + wave * .09f);
                }
                else if (Effect == Motion.Bubbles)
                {
                    float u = Mathf.Repeat(elapsed * .84f + f, 1);
                    part.localPosition = Radial(angle + elapsed * 1.8f, .47f, .28f + u * 1.44f);
                    part.localScale = Vector3.one * ((.05f + .018f * source.Stacks) * Mathf.Sin(Mathf.PI * u));
                }
                else
                {
                    float reach = .35f + .65f * f;
                    float height = .08f + 4 * (1 - f) * t * (1 - t);
                    part.localPosition = Radial(angle, reach * (2 - t) * t, height);
                    float size = (.2f - .08f * f) * (1 - t);
                    part.localScale = new Vector3(size, size * 1.3f, size);
                    part.localRotation = Quaternion.Euler(0, angle * Mathf.Rad2Deg, -35);
                }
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
            float size = (.78f + .18f * (1 - t)) * (.35f + .65f * pop) * fade;
            skull.position = transform.position + center + transform.up * (.12f + .56f * t) - transform.forward;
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
                fang.position = transform.position + center + fang.up * (.22f + travel * (longFang ? 1.32f : 1.68f));
                fang.localScale = new Vector3(longFang ? .21f : .14f, longFang ? 1.65f : .85f, .4f) * pulse;
            }
        }

        private static Vector3 Radial(float angle, float radius, float height) =>
            new(Mathf.Cos(angle) * radius, height, -Mathf.Sin(angle) * radius);
    }
}
