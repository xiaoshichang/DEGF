

using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using Assets.Scripts.Demo.Client.UI;
using Demo.Client.GameSystems.SpaceScene;
using Demo.Client.GameSystems.Camera;
using Demo.Client.GameSystems.PlayerInput;
using Assets.Scripts.Demo.Client.Entities;
using UnityEngine;

namespace Demo.Client.Application
{
    public class DemoGameInstance : GameInstance
    {
        public SpaceSceneGameSystem SpaceSceneSystem { get; private set; }
        public CameraGameSystem CameraGameSystem { get; private set; }
        public PlayerInputGameSystem PlayerInputGameSystem { get; private set; }

        /// <summary>按输入、镜头、场景的顺序初始化业务系统，再打开登录界面。</summary>
        public override void Init()
        {
            base.Init();
            PlayerInputGameSystem = AddGameSystem(new PlayerInputGameSystem());
            CameraGameSystem = AddGameSystem(new CameraGameSystem());
            SpaceSceneSystem = AddGameSystem(new SpaceSceneGameSystem());
            DELogger.Info("DemoGameInstance initialized");
            UIManager.Instance.PushPanel<LoginPanel>();
        }
    
        /// <summary>系统更新先处理镜头输入和切图，再推进本人移动；镜头在 Application 的 LateUpdate 输出。</summary>
        public override void Update()
        {
            base.Update();
            if (!IsSessionEnding)
            {
                (PlayerAvatar as DemoClientPlayerAvatarEntity)?.MovementCmpt?.UpdateMovement(Time.deltaTime);
            }
        }
    
        /// <summary>由框架先停止系统和切图，再清理全部实体，最后解除业务系统引用。</summary>
        public override void UnInit()
        {
            base.UnInit();
            SpaceSceneSystem = null;
            CameraGameSystem = null;
            PlayerInputGameSystem = null;
            DELogger.Info("DemoGameInstance uninitialized");
        }
    }
}
