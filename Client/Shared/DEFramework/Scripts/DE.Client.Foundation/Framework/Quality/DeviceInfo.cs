using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Assets.Scripts.DE.Client.Framework
{
    public enum DeviceTier { Low, Medium, High, Ultra }

    /// <summary>启动时采集一次。分级用于推荐默认值，不限制玩家后续选择。</summary>
    public sealed class DeviceInfo
    {
        public RuntimePlatform Platform { get; } = Application.platform;
        public string OperatingSystem { get; } = SystemInfo.operatingSystem;
        public bool IsAndroid => Platform == RuntimePlatform.Android;
        public string Model { get; } = SystemInfo.deviceModel;
        public string Processor { get; } = SystemInfo.processorType;
        public int Cores { get; } = SystemInfo.processorCount;
        public int MemoryMB { get; } = SystemInfo.systemMemorySize;
        public string Gpu { get; } = SystemInfo.graphicsDeviceName;
        public string Vendor { get; } = SystemInfo.graphicsDeviceVendor;
        public GraphicsDeviceType GraphicsApi { get; } = SystemInfo.graphicsDeviceType;
        public int GraphicsMemoryMB { get; } = SystemInfo.graphicsMemorySize;
        public int MaxTextureSize { get; } = SystemInfo.maxTextureSize;
        public int Width { get; } = Screen.width;
        public int Height { get; } = Screen.height;
        public DeviceTier Tier { get; }
        public string MatchSource { get; }

        internal DeviceInfo()
        {
            (Tier, MatchSource) = Classify();
        }

        public override string ToString() =>
            $"Platform={Platform}, OS={OperatingSystem}, model={Model}, screen={Width}x{Height}\n" +
            $"CPU={Processor}, cores={Cores}, RAM={MemoryMB} MB\n" +
            $"GPU={Vendor} {Gpu}, API={GraphicsApi}, GPU memory={GraphicsMemoryMB} MB, max texture={MaxTextureSize}\n" +
            $"Device tier={Tier}, matched by={MatchSource}";

        private (DeviceTier, string) Classify()
        {
            // 机型特例优先。GPU 使用完整型号，避免将 610 匹配到 6100。
            if (IsAndroid && Model.Equals("Pixel 6a", StringComparison.OrdinalIgnoreCase))
            {
                return (DeviceTier.Medium, "Model");
            }

            var gpu = Gpu.ToUpperInvariant().Replace("(TM)", "").Replace("(R)", "").Replace(" ", "").Replace("-", "");
            if (IsAndroid)
            {
                if (MemoryMB > 0 && MemoryMB < 3500)
                {
                    return (DeviceTier.Low, "RAM");
                }
                int cores = gpu.IndexOf("MC", StringComparison.Ordinal);
                if (cores > 0)
                {
                    gpu = gpu.Substring(0, cores);
                }
                var tier = gpu switch
                {
                    "ADRENO505" or "ADRENO506" or "ADRENO509" or "ADRENO512" or "ADRENO610"
                        or "ADRENO612" or "MALIG51" or "MALIG52" or "MALIG57" => DeviceTier.Low,
                    "ADRENO618" or "ADRENO619" or "ADRENO620" or "ADRENO640" or "ADRENO642L"
                        or "ADRENO710" or "MALIG68" or "MALIG76" or "MALIG77" => DeviceTier.Medium,
                    "ADRENO650" or "ADRENO660" or "ADRENO720" or "ADRENO725" or "ADRENO730"
                        or "MALIG78" or "MALIG610" or "MALIG710" => DeviceTier.High,
                    "ADRENO740" or "ADRENO750" or "ADRENO830" or "MALIG715"
                        or "IMMORTALISG715" or "IMMORTALISG720" => DeviceTier.Ultra,
                    _ => (DeviceTier?)null
                };
                return tier.HasValue ? (tier.Value, "GPU") : (DeviceTier.Medium, "Platform");
            }

            // 桌面显卡按系列匹配，允许厂商前缀及 Laptop、Ti 等后缀。
            if (gpu.Contains("RTX40") || gpu.Contains("RTX50") || gpu.Contains("RX78") || gpu.Contains("RX79"))
                return (DeviceTier.Ultra, "GPU");
            if (gpu.Contains("RTX") || gpu.Contains("GTX16") || gpu.Contains("RX6") || gpu.Contains("RX7"))
                return (DeviceTier.High, "GPU");
            if (gpu.Contains("INTELHD") || gpu.Contains("INTELUHD"))
                return (DeviceTier.Low, "GPU");
            return (DeviceTier.Medium, "Platform");
        }
    }
}
