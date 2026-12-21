using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>管理本局英雄的席位映射、姿态采样和本人校正。HUD 只读取最终显示值。</summary>
    internal sealed class BattleHeroPresentation
    {
        private BattleHeroView[] _views;
        private BattleNavigationSystem _navigation;
        private readonly BattleRenderCorrection _correction = new BattleRenderCorrection();

        internal int LocalSlot { get; private set; }
        internal Vector3 LocalPosition => HeroPosition(LocalSlot);
        internal Vector3 HeroPosition(int slot) => _views[slot].Position;
        internal Sprite HeroIcon(int slot) => _views[slot].Icon;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 LocalForward => _views[LocalSlot].Forward;
        internal bool SmoothingEnabled
        {
            get => _correction.Enabled;
            set => _correction.SetEnabled(value);
        }
#endif

        internal void Init(BattleSceneView scene, IReadOnlyList<HeroInitData> heroes, BattleEntityId localId,
            BattleNavigationSystem navigation)
        {
            _navigation = navigation;
            _views = new BattleHeroView[heroes.Count];
            var blue = scene.Load<Material>(BattleSceneView.MapFolder + "Dawn.mat");
            var red = scene.Load<Material>(BattleSceneView.MapFolder + "Dusk.mat");
            var gold = scene.Load<Material>(BattleSceneView.MapFolder + "Brass.mat");
            var shadow = Application.platform == RuntimePlatform.Android
                ? scene.Load<Material>(BattleSceneView.MapFolder + "HeroShadow.mat") : null;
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
                int slot = hero.Seat.SeatId - 1;
                bool local = hero.EntityId == localId;
                if (local)
                {
                    LocalSlot = slot;
                }
                _views[slot] = new BattleHeroView(scene.Root, hero, heroAssets.Prefab, heroAssets.Icon,
                    hero.Seat.TeamId == 1 ? blue : red, local ? gold : null, quad, shadow);
            }
        }

        internal void AdvanceCorrection(float deltaTime) => _correction.Advance(deltaTime);
        internal void ResetCorrection() => _correction.Reset();

        /// <summary>正向补帧前，以同一插值进度比较重放前后的路径。关闭平滑时仍可记录偏差。</summary>
        internal float OnPredictionCorrected(in BattleHeroState oldPrevious, in BattleHeroState oldCurrent,
            in BattleHeroState previous, in BattleHeroState current, float alpha)
        {
            var before = BattleHeroPose.SamplePosition(oldPrevious, oldCurrent, alpha, _navigation);
            var after = BattleHeroPose.SamplePosition(previous, current, alpha, _navigation);
            if (_correction.Enabled)
            {
                _correction.AddCorrection(before, after, current.CollisionRadius, _navigation);
            }
            return Vector3.Distance(before, after);
        }

        internal void Render(in BattlePresentationFrame frame, float maxTurnDegrees)
        {
            // 整数帧也按相邻样本判断移动。首份全量或播放耗尽时保持末端姿态。
            bool hasNext = !frame.NextHeroes.IsEmpty;
            var next = hasNext ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                if (i == frame.PredictedSlot)
                {
                    var pose = BattleHeroPose.Sample(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, _navigation, true);
                    if (_correction.Enabled)
                    {
                        pose.position = _correction.Apply(pose.position, frame.PredictedCurrent, _navigation);
                    }
                    _views[i].ApplyPose(pose, frame.PredictedPrevious.Position != frame.PredictedCurrent.Position, maxTurnDegrees);
                }
                else
                {
                    var pose = BattleHeroPose.Sample(frame.Heroes[i], next[i], frame.RenderAlpha, _navigation, false);
                    // 缓冲耗尽时尚不知道下一步有无位移，不能把重复采样当成主动停步。
                    bool? moving = hasNext ? frame.Heroes[i].Position != next[i].Position : null;
                    _views[i].ApplyPose(pose, moving, maxTurnDegrees);
                }
            }
        }

        internal void UnInit()
        {
            _correction.Reset();
            _views = null;
            _navigation = null;
        }
    }
}
