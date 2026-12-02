using UnityEngine;
using UnityEngine.UI;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>默认的 Loading 显示和进度表现；业务可通过派生类型覆写并解析自己的参数。</summary>
    [RequireComponent(typeof(RectTransform))]
    public class LoadingViewBase : MonoBehaviour, ILoadingView
    {
        [SerializeField] private Slider _ProgressSlider;
        [SerializeField] private Text _ProgressText;

        public float Progress { get; private set; }

        public virtual void Show(object args)
        {
            SetProgress(0.0f);
            gameObject.SetActive(true);
        }

        /// <summary>更新显示进度；达到 100% 后仍等待业务通过 UIManager 关闭。</summary>
        public virtual void SetProgress(float progress)
        {
            Progress = float.IsNaN(progress) ? 0.0f : Mathf.Clamp01(progress);
            if (_ProgressSlider != null)
            {
                _ProgressSlider.SetValueWithoutNotify(Mathf.Lerp(_ProgressSlider.minValue, _ProgressSlider.maxValue, Progress));
            }
            if (_ProgressText != null)
            {
                _ProgressText.text = Mathf.RoundToInt(Progress * 100.0f) + "%";
            }
        }

        public virtual void Hide()
        {
            gameObject.SetActive(false);
        }
    }
}
