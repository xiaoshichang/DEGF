using Assets.Scripts.DE.Client.Framework;
using UnityEngine;

[assembly: UnityEngine.Scripting.AlwaysLinkAssembly]

namespace Moba.Client
{
    public static class MobaBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void RegisterGameplay()
        {
            ApplicationRoot.RegisterGameplay(typeof(MobaGameInstance).Assembly, () => new MobaGameInstance());
            QualityModule.RegisterRecommendation(MobaQuality.Recommend);
        }
    }
}
