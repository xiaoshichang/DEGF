

using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.UI;
using Demo.Client.GameplaySystems;

namespace Demo.Client.Application
{
    public class DemoGameInstance : GameInstance
    {
        public DemoSpaceGameplaySystem SpaceGameplaySystem { get; private set; }

        public override void Init()
        {
            base.Init();
            SpaceGameplaySystem = AddGameplaySystem(new DemoSpaceGameplaySystem());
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
            SpaceGameplaySystem = null;
            DELogger.Info("DemoGameInstance uninitialized");
        }
    }
}
