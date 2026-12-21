using Assets.Scripts.DE.Client.Framework;
using UnityEngine;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Demo.Client.Application
{
    public static class DemoBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterGameplay()
        {
            ApplicationRoot.RegisterGameplay(
                typeof(DemoGameInstance).Assembly,
                () => new DemoGameInstance());
            QualityModule.RegisterRecommendation(device => device.Tier switch
            {
                DeviceTier.Low => (GraphicsLevel.Low, device.IsAndroid ? 30 : 60),
                DeviceTier.Medium => (GraphicsLevel.Medium, device.IsAndroid ? 30 : 60),
                DeviceTier.High => (GraphicsLevel.High, 60),
                _ => device.IsAndroid ? (GraphicsLevel.High, 60) : (GraphicsLevel.Ultra, 120)
            });
        }
    }
}
