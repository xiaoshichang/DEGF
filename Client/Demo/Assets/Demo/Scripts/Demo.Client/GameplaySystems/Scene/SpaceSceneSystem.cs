using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameplaySystems.SpaceScene.Loading;

namespace Demo.Client.GameplaySystems.SpaceScene
{
    /// <summary>空间场景系统：组织切图和静态场景流式子系统，只处理空间级逻辑。</summary>
    public sealed class SpaceSceneSystem : GameplaySystem
    {
        public SpaceLoadingSubSystem LoadingSubSystem { get; private set; }
        public SpaceSceneStreamingSubSystem SceneStreamingSubSystem { get; private set; }
        public LoadingInstance ActiveLoading => LoadingSubSystem?.ActiveLoading;
        public ClientSpaceEntity LoadedSpaceEntity => LoadingSubSystem?.LoadedSpaceEntity;

        /// <summary>先准备静态场景子系统，再准备依赖它的空间切图子系统。</summary>
        public override void Initialize()
        {
            base.Initialize();
            SceneStreamingSubSystem = AddGameSubsystem(new SpaceSceneStreamingSubSystem());
            LoadingSubSystem = AddGameSubsystem(new SpaceLoadingSubSystem());
        }

        internal void ReleaseSpaceScene(ClientSpaceEntity space)
        {
            SceneStreamingSubSystem?.Release(space);
        }

        internal void ClearSpaceScenes()
        {
            SceneStreamingSubSystem?.Clear();
        }

        /// <summary>先停止系统活动，再逆序清理切图和静态场景子系统。</summary>
        public override void UnInitialize()
        {
            base.UnInitialize();
            LoadingSubSystem = null;
            SceneStreamingSubSystem = null;
        }
    }
}
