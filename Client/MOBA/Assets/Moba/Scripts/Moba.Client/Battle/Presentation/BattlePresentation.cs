using System;
using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>按局创建表现模块，统一决定视图的更新和释放顺序。</summary>
    public sealed class BattlePresentation
    {
        private BattlePoseBindings _bindings;
        private BattleSceneView _scene;
        private BattleProjectilePresentation _projectiles;
        private BattleIndicatorRenderer _draw;
        private BattleIndicatorPresentation _indicators;
        internal BattleTargetPresentation Targets { get; private set; }
        internal BattleEventPresentation Events { get; } = new();
        internal BattleHeroPresentation Heroes { get; } = new BattleHeroPresentation();
        internal BattleCamera Camera { get; private set; }

        internal BattlePresentation()
        {
        }

        /// <summary>本人和远端英雄模型的最大转速（度/秒）。仅影响显示，不延迟逻辑转向和移动。</summary>
        public float TurnSpeedDegreesPerSecond { get; set; } = 1440f;

        internal void Init(IReadOnlyList<HeroInitData> heroes, BattleEntityId localId, BattleNavigationSystem navigation)
        {
            _bindings = new BattlePoseBindings();
            Events.Init(heroes);
            if (!localId.IsValid)
            {
                return;
            }
            _scene = new BattleSceneView();
            _scene.Init();
            Heroes.Init(_scene, heroes, localId, navigation);
            _projectiles = new BattleProjectilePresentation(_scene, heroes);
            _draw = new BattleIndicatorRenderer(_scene);
            _indicators = new BattleIndicatorPresentation(_draw, Heroes, heroes);
            Targets = new BattleTargetPresentation(_draw, Heroes);
            Camera = new BattleCamera();
            Camera.Init(_scene.Root, Heroes.LocalPosition);
        }

        /// <summary>绑定独立本地对象，联机英雄由英雄模块按席位更新。</summary>
        public void Bind(Transform target, Func<Pose> readPose)
        {
            if (_bindings == null)
            {
                throw new InvalidOperationException("Battle presentation is not initialized.");
            }
            _bindings.Bind(target, readPose);
        }

        /// <summary>在释放表现对象或对应逻辑对象之前解除绑定。</summary>
        public void Unbind(Transform target) => _bindings?.Unbind(target);

        internal void CaptureLocalBindings() => _bindings.Capture();

        /// <summary>每轮只显示一次。镜头跟随英雄校正后的最终显示位置。</summary>
        internal void Render(in BattlePresentationFrame frame, BattleAbilityInputController input, ClientBattleFrameStateSync sync,
            bool isReplay = false)
        {
            _bindings.Render(frame.LocalAlpha);
            if (_scene == null)
            {
                return;
            }

            Heroes.Render(frame, isReplay ? null : Mathf.Max(0f, TurnSpeedDegreesPerSecond) * Time.unscaledDeltaTime);
            if (input != null && input.CanInput)
            {
                var preview = input.Preview;
                _indicators.Render(preview, input.Hero);
                Targets.Render(input, preview, sync);
            }
            else Targets.Clear();
            _indicators.RenderEffects(frame);
            _projectiles.Render(frame, _draw);
            _draw.Submit();
            Camera.Render(Heroes.LocalPosition);
        }

        internal void UnInit()
        {
            Camera?.UnInit();
            Camera = null;
            Targets = null;
            _indicators = null;
            _draw?.UnInit();
            _draw = null;
            Events.UnInit();
            _projectiles = null;
            Heroes.UnInit();
            _scene?.UnInit();
            _scene = null;
            _bindings = null;
        }
    }
}
