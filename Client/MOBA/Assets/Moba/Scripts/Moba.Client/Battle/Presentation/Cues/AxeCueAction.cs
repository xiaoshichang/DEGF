using UnityEngine;

namespace Moba.Client
{
    /// <summary>斧光、流血与吸血只按播放时钟采样。所有子物体都属于当前 Cue 实例。</summary>
    public sealed class AxeCueAction : CustomCueAction
    {
        public enum Motion { Sweep, Bleed, Rush, Chop, Drain }
        public Motion Effect;

        public override void Sample(in GameplayCueParameters source, float elapsed)
        {
            float t = Mathf.Clamp01(elapsed);
            if (Effect == Motion.Sweep)
            {
                // 斧刃和余光沿同一条弧线扫过，尾段稍晚收起。
                for (int i = 0; i < transform.childCount; ++i)
                {
                    var arc = transform.GetChild(i);
                    float u = Mathf.Clamp01((t - .045f * i) * 1.22f);
                    arc.localRotation = Quaternion.Euler(0, -46 + 92 * u, 0);
                    arc.localPosition = Vector3.up * (.95f - .4f * u);
                    float width = Mathf.SmoothStep(0, 1, u * 6) * Mathf.SmoothStep(0, 1, (1 - u) / .22f);
                    arc.localScale = new Vector3(width, 1, 1 - .014f * i);
                }
                return;
            }
            if (Effect == Motion.Chop)
            {
                var stroke = transform.GetChild(0);
                float fall = Mathf.Clamp01(t * 3.4f);
                stroke.localPosition = Vector3.up * (3.1f - 1.9f * fall * fall);
                stroke.localScale = new Vector3(1, 1.45f, 1) * (1 - Mathf.SmoothStep(0, 1, (t - .28f) * 2));
                var cracks = transform.GetChild(1);
                float u = Mathf.Clamp01((t - .22f) / .78f);
                cracks.localScale = Vector3.one * (Mathf.Min(1, 5 * u) * (1 - u * u));
                return;
            }
            for (int i = 0; i < transform.childCount; ++i)
            {
                var drop = transform.GetChild(i);
                float f = Mathf.Repeat(i * .618f, 1);
                float angle = 2.4f * i;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                if (Effect == Motion.Drain)
                {
                    float u = Mathf.Clamp01(1.4f * t - .32f * f);
                    drop.position = Vector3.Lerp(source.Point, transform.position, u) +
                        Vector3.up * (.86f + (1 + f) * u * (1 - u)) + radial * (.28f * (1 - u));
                    float size = .105f * Mathf.Sin(Mathf.PI * u);
                    drop.localScale = new Vector3(size, size * 1.25f, size);
                }
                else if (Effect == Motion.Rush)
                {
                    float u = Mathf.Repeat(elapsed * 1.7f + f, 1);
                    drop.localPosition = radial * (.08f + .22f * u) + Vector3.up * (.78f + .4f * u);
                    drop.localScale = new Vector3(.05f, .17f, .05f) * Mathf.Sin(Mathf.PI * u);
                }
                else
                {
                    float u = Mathf.Clamp01((Mathf.Repeat(elapsed, 1) - f * .16f) * 2);
                    drop.localPosition = radial * (.27f + (.3f + .35f * f) * u) + Vector3.up * (1 + .3f * u - 1.25f * u * u);
                    drop.localScale = new Vector3(.065f, .12f, .065f) * Mathf.Sin(Mathf.PI * u);
                }
            }
        }
    }
}
