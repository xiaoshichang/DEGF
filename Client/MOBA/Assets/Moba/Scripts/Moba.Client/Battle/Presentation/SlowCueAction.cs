using UnityEngine;

namespace Moba.Client
{
    /// <summary>减速纹路随 Buff 时间下沉，拖痕跟随持有者的实际位移。</summary>
    public sealed class SlowCueAction : CustomCueAction
    {
        [SerializeField] private Transform _frost;
        [SerializeField] private Transform _trail;
        private Vector3 _tail;
        private float _lastTime;

        public override void Begin(in GameplayCueParameters parameters, GameplayCueEvent phase, float elapsed)
        {
            _tail = transform.position;
            _lastTime = elapsed;
            _trail.gameObject.SetActive(false);
        }

        public override void Sample(in GameplayCueParameters parameters, float elapsed)
        {
            float pulse = .5f + .5f * Mathf.Cos(elapsed * Mathf.PI * 3);
            _frost.localScale = new Vector3(1, .6f + .4f * pulse, 1);

            // 用播放时间做短距离跟随。转身不会甩动拖痕，停步后拖痕自然收回。
            float dt = elapsed - _lastTime;
            if (dt == 0)
            {
                return;
            }
            _lastTime = elapsed;
            var position = transform.position;
            var drag = dt > 0 ? Vector3.ClampMagnitude((position - _tail) * Mathf.Exp(-dt / .18f), 1) : Vector3.zero;
            _tail = position - drag;
            float length = drag.magnitude;
            bool visible = length > .03f;
            _trail.gameObject.SetActive(visible);
            if (!visible)
            {
                return;
            }
            _trail.rotation = Quaternion.LookRotation(drag);
            _trail.localScale = new Vector3(Mathf.Min(1, length * 4), 1, length);
        }
    }
}
