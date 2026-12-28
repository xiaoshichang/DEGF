using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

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

        /// <summary>本人和远端英雄模型的最大转速（度/秒）。仅影响显示，不延迟逻辑转向和移动。</summary>
        public float TurnSpeedDegreesPerSecond { get; set; } = 1440f;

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
            Camera.Init(_scene.Root, Entities.LocalHero.Position);
        }

        /// <summary>每轮只显示一次。镜头跟随英雄校正后的最终显示位置。</summary>
        internal void Render(in BattlePresentationFrame frame, BattleAbilityInputController input, ClientBattleFrameStateSync sync,
            bool isReplay = false, float playbackRate = 1)
        {
            if (_scene == null)
            {
                return;
            }

            float? maxTurnDegrees = isReplay ? null : Mathf.Max(0f, TurnSpeedDegreesPerSecond) * Time.unscaledDeltaTime;
            int predictedSlot = Entities.RenderPoses(frame, maxTurnDegrees);
            Indicators.Collect(input, sync);
            Cues.Render(frame, predictedSlot, playbackRate);
            Indicators.Submit();
            Camera.Render(Entities.LocalHero.Position, Cues.CameraOffset);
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
