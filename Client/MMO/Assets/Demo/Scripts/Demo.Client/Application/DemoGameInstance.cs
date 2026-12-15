

using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.UI;
using Demo.Client.GameplaySystems.SpaceScene;
using Demo.Client.GameplaySystems.Camera;
using Demo.Client.GameplaySystems.Input;

namespace Demo.Client.Application
{
    public class DemoGameInstance : GameInstance
    {
        public SpaceSceneSystem SpaceSceneSystem { get; private set; }
        public CameraSystem CameraSystem { get; private set; }
        public InputSystem InputSystem { get; private set; }
        public EntityUpdateSystem EntityUpdateSystem { get; private set; }

        /// <summary>按输入、镜头、场景、实体更新的顺序注册系统，再打开登录界面。</summary>
        public override void Init()
        {
            base.Init();
            InputSystem = AddGameSystem(new InputSystem());
            CameraSystem = AddGameSystem(new CameraSystem());
            SpaceSceneSystem = AddGameSystem(new SpaceSceneSystem());
            EntityUpdateSystem = AddGameSystem(new EntityUpdateSystem());
            DELogger.Info("DemoGameInstance initialized");
            UIModule.Instance.PushPanel<LoginPanel>();
        }
    
        /// <summary>由框架先停止系统和切图，再清理全部实体，最后解除业务系统引用。</summary>
        public override void UnInit()
        {
            base.UnInit();
            SpaceSceneSystem = null;
            CameraSystem = null;
            InputSystem = null;
            EntityUpdateSystem = null;
            DELogger.Info("DemoGameInstance uninitialized");
        }
    }
}
