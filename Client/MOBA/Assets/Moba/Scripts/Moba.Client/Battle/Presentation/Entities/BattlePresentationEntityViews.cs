using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>按实体 ID 查找本局表现，按席位对齐英雄快照和动画轨道。</summary>
    internal sealed class BattlePresentationEntityViews
    {
        private readonly Dictionary<BattleEntityId, BattlePresentationEntityView> _entities = new();
        private readonly Dictionary<int, (GameObject prefab, float scale)> _prefabs = new();
        private readonly List<BattlePresentationSummonView> _summons = new();
        private BattlePresentationSceneView _scene;
        private BattleNavigationSystem _navigation;
        private Material _blue, _red;
        internal IReadOnlyList<BattlePresentationSummonView> Summons => _summons;
        internal bool TryView(BattleEntityId id, out BattlePresentationEntityView view) => _entities.TryGetValue(id, out view);
        internal int HeroSlot(uint id) => TryView(new BattleEntityId(id), out var view) && view is BattlePresentationHeroView hero ? hero.Slot : -1;
        private BattlePresentationHeroView[] _heroes;
        private BattleAnimationSampler _animations;

        internal BattlePresentationHeroView LocalHero { get; private set; }
        internal BattlePresentationEntityView Get(BattleEntityId id) => _entities[id];
        internal BattlePresentationHeroView GetHero(BattleEntityId id) => (BattlePresentationHeroView)Get(id);
        internal BattlePresentationHeroView HeroAt(int slot) => _heroes[slot];

        internal void Init(BattlePresentationSceneView scene, IReadOnlyList<HeroInitData> heroes, BattleEntityId localId,
            BattleNavigationSystem navigation)
        {
            _scene = scene;
            _navigation = navigation;
            _heroes = new BattlePresentationHeroView[heroes.Count];
            _blue = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "Dawn.mat");
            _red = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "Dusk.mat");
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
                var view = new BattlePresentationHeroView(scene.Root, navigation, hero, heroAssets.Prefab, heroAssets.Icon,
                    hero.Seat.TeamId == 1 ? _blue : _red, local ? gold : null, quad, shadow);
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

        internal int RenderPoses(in BattlePresentationFrame frame, bool isReplay)
        {
            float? deltaSeconds = isReplay ? null : Time.unscaledDeltaTime;
            int predictedSlot = -1;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                if (_heroes[i].RenderPose(frame, deltaSeconds))
                {
                    predictedSlot = i;
                }
            }
            var world = frame.VisibleWorld;
            for (int i = _summons.Count - 1; i >= 0; --i)
            {
                var view = _summons[i];
                if (world.TrySummon(view.EntityId.Value, out _)) continue;
                _entities.Remove(view.EntityId);
                _summons.RemoveAt(i);
                view.Root.gameObject.SetActive(false);
                Object.Destroy(view.Root.gameObject);
            }
            for (int i = 0; i < world.SummonCount; ++i)
            {
                var unit = world.SummonAt(i);
                if (!TryView(new BattleEntityId(unit.EntityId), out var existing))
                {
                    var owner = GetHero(new BattleEntityId(unit.OwnerId));
                    if (!_prefabs.TryGetValue(unit.DefinitionId, out var asset))
                    {
                        var config = ((MobaGameInstance)GameInstance.Instance).Config.Summons[unit.DefinitionId];
                        float scale = (float)config.Presentation.ModelScale;
                        asset = (_scene.Load<GameObject>(config.Presentation.PrefabPath), scale > 0 ? scale : 1);
                        _prefabs.Add(unit.DefinitionId, asset);
                    }
                    var view = new BattlePresentationSummonView(_scene.Root, _navigation, asset.prefab, asset.scale, owner, unit,
                        owner.TeamId == 1 ? _blue : _red);
                    _entities.Add(view.EntityId, view);
                    _summons.Add(view);
                    existing = view;
                }
                var summon = (BattlePresentationSummonView)existing;
                summon.DisplayIndex = i;
                summon.Root.gameObject.SetActive(!unit.HiddenFromEnemies || summon.TeamId == LocalHero.TeamId);
                summon.Sample(unit, frame, deltaSeconds);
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
            if (_heroes != null)
            {
                foreach (var hero in _heroes)
                {
                    hero?.RestoreMaterials();
                }
            }
            LocalHero = null;
            _summons.Clear();
            _prefabs.Clear();
            _scene = null;
            _navigation = null;
            _entities.Clear();
            _heroes = null;
        }
    }
}
