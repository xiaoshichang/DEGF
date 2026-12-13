using System;

namespace Assets.Scripts.DE.Client.Framework
{
    public enum BlendType
    {
        Cut,
        Linear,
        EaseInOut,
        EaseIn,
        EaseOut,
    }

    /// <summary>镜头切换参数；Cut 直接切换，其他类型必须提供有限的正数时长，单位为秒。</summary>
    public readonly struct BlendParam
    {
        public BlendType BlendType { get; }
        public float Duration { get; }
        public static BlendParam Cut => default;

        public BlendParam(BlendType blendType, float duration = 0)
        {
            switch (blendType)
            {
                case BlendType.Cut:
                    if (duration != 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(duration), "Cut does not use a duration.");
                    }
                    break;
                case BlendType.Linear:
                case BlendType.EaseInOut:
                case BlendType.EaseIn:
                case BlendType.EaseOut:
                    if (float.IsNaN(duration) || float.IsInfinity(duration) || duration <= 0)
                    {
                        throw new ArgumentOutOfRangeException(nameof(duration), "Blended transitions require a finite positive duration.");
                    }
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(blendType));
            }
            BlendType = blendType;
            Duration = duration;
        }
    }
}
