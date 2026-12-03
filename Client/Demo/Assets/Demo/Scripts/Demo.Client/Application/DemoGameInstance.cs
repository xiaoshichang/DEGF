

using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.UI;
using Demo.Client.GameSystems.SpaceScene;

namespace Demo.Client.Application
{
    public class DemoGameInstance : GameInstance
    {
        public SpaceSceneGameSystem SpaceSceneSystem { get; private set; }

        public override void Init()
        {
            base.Init();
            SpaceSceneSystem = AddGameSystem(new SpaceSceneGameSystem());
            DELogger.Info("DemoGameInstance initialized");
            UIManager.Instance.PushPanel<LoginPanel>();
        }
    
        public override void Update()
        {
            base.Update();
        }
    
        public override void UnInit()
        {
            base.UnInit();
            SpaceSceneSystem = null;
            DELogger.Info("DemoGameInstance uninitialized");
        }
    }
}
