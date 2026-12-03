using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameSystems.SpaceScene.Loading;

namespace Demo.Client.GameSystems.SpaceScene
{
    /// <summary>空间场景系统：组织切图和静态场景流式子系统，只处理空间级逻辑。</summary>
    public sealed class SpaceSceneGameSystem : GameSystem
    {
        public SpaceLoadingSubSystem LoadingSubSystem { get; private set; }
        public SpaceStaticSceneStreamingSubSystem StaticSceneStreamingSubSystem { get; private set; }
        public LoadingInstance ActiveLoading => LoadingSubSystem?.ActiveLoading;
        public ClientSpaceEntity LoadedSpaceEntity => LoadingSubSystem?.LoadedSpaceEntity;

        /// <summary>先准备静态场景子系统，再准备依赖它的空间切图子系统。</summary>
        public override void Initialize()
        {
            base.Initialize();
            StaticSceneStreamingSubSystem = AddGameSubsystem(new SpaceStaticSceneStreamingSubSystem());
            LoadingSubSystem = AddGameSubsystem(new SpaceLoadingSubSystem());
        }

        internal void ReleaseSpaceScene(ClientSpaceEntity space)
        {
            StaticSceneStreamingSubSystem?.Release(space);
        }

        internal void ClearSpaceScenes()
        {
            StaticSceneStreamingSubSystem?.Clear();
        }

        /// <summary>先停止系统活动，再逆序清理切图和静态场景子系统。</summary>
        public override void UnInitialize()
        {
            base.UnInitialize();
            LoadingSubSystem = null;
            StaticSceneStreamingSubSystem = null;
        }
    }
}
