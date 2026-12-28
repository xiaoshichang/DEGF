using System.Collections.Generic;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按局创建表现模块，统一决定视图的更新和释放顺序。</summary>
    public sealed class BattlePresentation
    {
        private BattlePresentationSceneView _scene;
        internal BattlePresentationCues Cues { get; private set; }
        internal BattlePresentationIndicators Indicators { get; private set; }
        internal BattlePresentationEvents Events { get; } = new();
        internal BattlePresentationEntityViews Entities { get; } = new();
        internal BattlePresentationCamera Camera { get; private set; }

        internal BattlePresentation()
        {
        }

        internal void Init(IReadOnlyList<HeroInitData> heroes, BattleEntityId localId, BattleNavigationSystem navigation)
        {
            if (!localId.IsValid)
            {
                return;
            }
            _scene = new BattlePresentationSceneView();
            _scene.Init();
            Entities.Init(_scene, heroes, localId, navigation);
            Events.Init(Entities);
            Cues = new BattlePresentationCues(_scene, Entities);
            Indicators = new BattlePresentationIndicators(_scene, Entities);
            Camera = new BattlePresentationCamera();
            Camera.Init(_scene.Root, Entities.LocalHero.Pose.Position);
        }

        /// <summary>每轮只显示一次。镜头跟随英雄校正后的最终显示位置。</summary>
        internal void Render(in BattlePresentationRenderParams args)
        {
            if (_scene == null)
            {
                return;
            }

            var frame = new BattlePresentationFrame(args);
            int predictedSlot = Entities.RenderPoses(frame, args.IsReplay);
            Indicators.Collect(args.Input, args.Sync);
            Cues.Render(frame, predictedSlot, args.PlaybackRate);
            Indicators.Submit();
            Camera.Render(Entities.LocalHero.Pose.Position, Cues.CameraOffset);
        }

        internal void UnInit()
        {
            Camera?.UnInit();
            Camera = null;
            Indicators?.UnInit();
            Indicators = null;
            Events.UnInit();
            Cues?.Clear();
            Cues = null;
            Entities.UnInit();
            _scene?.UnInit();
            _scene = null;
        }
    }
}
