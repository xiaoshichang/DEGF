using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>按实体 ID 查找本局表现，按席位对齐英雄快照和动画轨道。</summary>
    internal sealed class BattlePresentationEntityViews
    {
        private readonly Dictionary<BattleEntityId, BattleEntityPresentation> _entities = new();
        private BattleHeroPresentation[] _heroes;
        private BattleAnimationSampler _animations;

        internal BattleHeroPose HeroPoses { get; } = new();
        internal BattleHeroPresentation LocalHero { get; private set; }
        internal BattleEntityPresentation Get(BattleEntityId id) => _entities[id];
        internal BattleHeroPresentation GetHero(BattleEntityId id) => (BattleHeroPresentation)Get(id);
        internal BattleHeroPresentation HeroAt(int slot) => _heroes[slot];

        internal void Init(BattlePresentationSceneView scene, IReadOnlyList<HeroInitData> heroes, BattleEntityId localId,
            BattleNavigationSystem navigation)
        {
            HeroPoses.Init(navigation);
            _heroes = new BattleHeroPresentation[heroes.Count];
            var blue = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "Dawn.mat");
            var red = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "Dusk.mat");
            var gold = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "Brass.mat");
            var shadow = Application.platform == RuntimePlatform.Android
                ? scene.Load<Material>(BattlePresentationSceneView.MapFolder + "HeroShadow.mat") : null;
            var quad = shadow != null ? Resources.GetBuiltinResource<Mesh>("Quad.fbx") : null;
            var configs = ((MobaGameInstance)GameInstance.Instance).Heroes;
            var assets = new Dictionary<int, (GameObject Prefab, Sprite Icon)>();
            foreach (var hero in heroes)
            {
                int id = hero.Seat.HeroId;
                if (!assets.TryGetValue(id, out var heroAssets))
                {
                    var presentation = configs[id].Presentation;
                    heroAssets = (scene.Load<GameObject>(presentation.PrefabPath), scene.Load<Sprite>(presentation.IconPath));
                    assets.Add(id, heroAssets);
                }
                bool local = hero.EntityId == localId;
                var view = new BattleHeroPresentation(scene.Root, hero, heroAssets.Prefab, heroAssets.Icon,
                    hero.Seat.TeamId == 1 ? blue : red, local ? gold : null, quad, shadow);
                _entities.Add(view.EntityId, view);
                _heroes[view.Slot] = view;
                if (local)
                {
                    LocalHero = view;
                }
            }
            _animations = new BattleAnimationSampler(_heroes);
        }

        internal void Observe(int slot)
        {
            LocalHero.MoveHighlightTo(_heroes[slot]);
            LocalHero = _heroes[slot];
        }

        internal int RenderPoses(in BattlePresentationFrame frame, float? maxTurnDegrees)
        {
            int predictedSlot = -1;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                var hero = _heroes[i];
                // 预测只驱动本人姿态与动画，属性在权威端点离散切换。
                ref readonly var displayed = ref (frame.RenderAlpha >= 1 ? ref frame.NextHeroes[i] : ref frame.Heroes[i]);
                hero.SampleAttributes(displayed, frame.RenderSeconds);
                var pose = HeroPoses.Sample(hero, frame, displayed, out bool predicted);
                hero.ApplyPose(pose, maxTurnDegrees);
                if (predicted)
                {
                    predictedSlot = i;
                }
            }
            return predictedSlot;
        }

        internal void SampleAnimations(in BattlePresentationFrame frame, int predictedSlot,
            Dictionary<int, (AnimationClip clip, float time)> cues)
        {
            if (!frame.Heroes.IsEmpty)
            {
                _animations.Sample(frame, predictedSlot, cues);
            }
        }

        internal void UnInit()
        {
            _animations?.Dispose();
            _animations = null;
            LocalHero = null;
            HeroPoses.UnInit();
            _entities.Clear();
            _heroes = null;
        }
    }
}
