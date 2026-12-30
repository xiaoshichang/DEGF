using UnityEngine;

namespace Moba.Client
{
    /// <summary>飞刃旋转按发射后的时间采样，折返与回放跳转保持相同的角度。</summary>
    public sealed class ReturnBladeCueAction : CustomCueAction
    {
        public override void Sample(in GameplayCueParameters source, float elapsed)
        {
            transform.rotation = Quaternion.Euler(12, 0, 0) * Quaternion.Euler(0, elapsed * 820, 0);
        }
    }
}
