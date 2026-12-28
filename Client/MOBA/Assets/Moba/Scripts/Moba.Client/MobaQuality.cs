using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using UnityEngine.Scripting;

namespace Moba.Client
{
    /// <summary>MOBA 的初始画质和帧率策略。重设时使用同一份推荐，手动选择独立保存。</summary>
    internal static class MobaQuality
    {
        internal static (GraphicsLevel Level, int Fps) Recommend(DeviceInfo device)
        {
            bool android = device.IsAndroid;
            (GraphicsLevel level, int fps) = device.Tier switch
            {
                DeviceTier.Low => (GraphicsLevel.Low, android ? 30 : 60),
                DeviceTier.Medium => (GraphicsLevel.Medium, android ? 30 : 60),
                DeviceTier.High => (GraphicsLevel.High, 60),
                _ => android ? (GraphicsLevel.High, 60) : (GraphicsLevel.Ultra, 120)
            };
            // 地面原图宽 8192，非极致档至少降低一级纹理分辨率。
            if (device.MaxTextureSize < 4096)
            {
                level = GraphicsLevel.Low;
            }
            else if (device.MaxTextureSize < 8192 && level == GraphicsLevel.Ultra)
            {
                level = GraphicsLevel.High;
            }
            return (level, fps);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Preserve, GMCommand("Show device, recommended and active graphics settings.", "quality.info")]
        private static string Info() => QualityModule.Instance.GetInfo();

        [Preserve, GMCommand("Set Low, Medium, High or Ultra.", "quality.level")]
        private static string Level(GraphicsLevel level) => Apply(level, QualityModule.Instance.Current.Fps);

        [Preserve, GMCommand("Set target FPS (Desktop 0 = VSync).", "quality.fps")]
        private static string Fps(int fps) => Apply(QualityModule.Instance.Current.Level, fps);

        [Preserve, GMCommand("Restore the recommended graphics settings.", "quality.reset")]
        private static string Reset()
        {
            var recommended = QualityModule.Instance.Recommended;
            return Apply(recommended.Level, recommended.Fps);
        }

        private static string Apply(GraphicsLevel level, int fps)
        {
            if (UIModule.Instance.PeekPanel() is not LoginPanel)
            {
                return "Graphics settings can only be changed on the login screen.";
            }
            return QualityModule.Instance.Apply(level, fps) ? Info() : "Unsupported graphics level or target FPS.";
        }
#endif
    }
}
