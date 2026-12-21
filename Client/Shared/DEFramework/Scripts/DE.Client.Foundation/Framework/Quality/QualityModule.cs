using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Assets.Scripts.DE.Client.Framework
{
    public enum GraphicsLevel { Low, Medium, High, Ultra }

    /// <summary>应用级画质和帧率。业务提供推荐组合，Unity 工程提供各档位的实际渲染配置。</summary>
    public sealed class QualityModule
    {
        private static Func<DeviceInfo, (GraphicsLevel Level, int Fps)> _RecommendQuality;

        public static QualityModule Instance { get; internal set; }

        public DeviceInfo Device { get; }
        private string QualityTarget => Device.IsAndroid ? "Android" : "Windows";
        public (GraphicsLevel Level, int Fps) Recommended { get; }
        public (GraphicsLevel Level, int Fps) Current { get; private set; }
        public IReadOnlyList<int> FrameRates { get; }
        public event Action Changed;

        private readonly int[] _rates;
        private readonly string _key;

        /// <summary>由需要画质分级的工程在 Bootstrap 中提供首选档位和帧率。</summary>
        public static void RegisterRecommendation(Func<DeviceInfo, (GraphicsLevel Level, int Fps)> recommend)
            => _RecommendQuality = recommend;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetRegistration() => _RecommendQuality = null;

        internal static QualityModule Create()
        {
            var device = new DeviceInfo();
            if (_RecommendQuality == null)
            {
                DELogger.Info(nameof(QualityModule), $"Startup source=ProjectDefault\n{device}\n{RenderSettingsInfo()}");
                return null;
            }
            return new QualityModule(device);
        }

        private QualityModule(DeviceInfo device)
        {
            Device = device;
            _rates = Device.IsAndroid ? new[] { 30, 60 } : new[] { 30, 60, 120, 0 };
            FrameRates = Array.AsReadOnly(_rates);
            _key = "DEGF.Quality." + Device.Platform;
            Recommended = _RecommendQuality(Device);
            var level = (GraphicsLevel)PlayerPrefs.GetInt(_key + ".Level", -1);
            int fps = PlayerPrefs.GetInt(_key + ".Fps", -1);
            bool saved = Supported(level, fps);
            if (saved)
            {
                SetGraphics(level, fps);
            }
            else
            {
                Reset();
            }
            DELogger.Info(nameof(QualityModule), $"Startup source={(saved ? "PlayerPrefs" : "Recommended")}\n{GetInfo()}");
        }

        public string GetInfo()
        {
            static string Format((GraphicsLevel Level, int Fps) value) =>
                value.Fps == 0 ? $"{value.Level} VSync" : $"{value.Level} {value.Fps} FPS";

            return $"{Device}\nQuality target={QualityTarget}, recommended={Format(Recommended)}, current={Format(Current)}\n{RenderSettingsInfo()}";
        }

        private static string RenderSettingsInfo()
        {
            var pipeline = GraphicsSettings.currentRenderPipeline;
            string info = $"Unity quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}, " +
                $"targetFrameRate={Application.targetFrameRate}, vSyncCount={QualitySettings.vSyncCount}, " +
                $"mipmapLimit={QualitySettings.globalTextureMipmapLimit}, pipeline={pipeline?.name ?? "Built-in"}";
            if (pipeline is UniversalRenderPipelineAsset urp)
            {
                info += $"\nURP renderScale={urp.renderScale}, MSAA={urp.msaaSampleCount}x, HDR={urp.supportsHDR}, " +
                    $"mainLightShadows={urp.supportsMainLightShadows}, shadowDistance={urp.shadowDistance}, " +
                    $"additionalLights={urp.additionalLightsRenderingMode}";
            }
            return info;
        }

        private bool Supported(GraphicsLevel level, int fps) =>
            level >= GraphicsLevel.Low && level <= GraphicsLevel.Ultra && Array.IndexOf(_rates, fps) >= 0;

        public void Reset() => Apply(Recommended.Level, Recommended.Fps);

        /// <summary>一次提交两项设置。桌面帧率 0 表示跟随显示器刷新率。</summary>
        public bool Apply(GraphicsLevel level, int fps)
        {
            if (!Supported(level, fps))
            {
                return false;
            }
            if (Current != (level, fps))
            {
                SetGraphics(level, fps);
                PlayerPrefs.SetInt(_key + ".Level", (int)level);
                PlayerPrefs.SetInt(_key + ".Fps", fps);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
            return true;
        }

        private void SetGraphics(GraphicsLevel level, int fps)
        {
            // 构建时 Unity 可以裁掉其他平台的档位，不能持久化编辑器中的数组下标。
            string name = QualityTarget + level;
            var names = QualitySettings.names;
            int index = Array.IndexOf(names, name);
            if (index < 0)
            {
                throw new InvalidOperationException(
                    $"Missing Unity quality level {name} on {Device.Platform}. Loaded levels: {string.Join(", ", names)}.\n" +
                    $"{Device}\nRecommended={Recommended}, requested=({level}, {fps})");
            }
            if (QualitySettings.GetQualityLevel() != index)
            {
                QualitySettings.SetQualityLevel(index, true);
            }

            // 切换预设会重置 vSync，必须在切换后应用独立的帧率选择。
            QualitySettings.vSyncCount = fps == 0 ? 1 : 0;
            Application.targetFrameRate = fps == 0 ? -1 : fps;
            Current = (level, fps);
        }
    }
}
