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
        private BattleAnimationTimeline _replayAnimations;
        private readonly float[] _healthRatios = new float[BattleSeat.Capacity];
        private BattleNavigationSystem _navigation;
        private readonly BattleRenderCorrection _correction = new BattleRenderCorrection();
        private bool _renderingChase;

        internal BattleAttributeValues LocalAttributes { get; private set; }
        internal float HealthRatio(int slot) => _healthRatios[slot];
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
                    LocalAttributes = hero.Attributes;
                }
                _healthRatios[slot] = (float)hero.Attributes.Health / hero.Attributes.MaxHealth;
                _views[slot] = new BattleHeroView(scene.Root, hero, heroAssets.Prefab, heroAssets.Icon,
                    hero.Seat.TeamId == 1 ? blue : red, local ? gold : null, quad, shadow);
            }
        }

        internal void AdvanceCorrection(float deltaTime) => _correction.Advance(deltaTime);
        internal void ResetCorrection()
        {
            _renderingChase = false;
            _correction.Reset();
        }

        /// <summary>正向补帧前，以同一插值进度比较重放前后的路径。关闭平滑时仍可记录偏差。</summary>
        internal float OnPredictionCorrected(in BattleHeroState oldPrevious, in BattleHeroState oldCurrent,
            in BattleHeroState previous, in BattleHeroState current, float alpha)
        {
            // 追击播放权威轨迹，收到新位置是正常前进。切换时间轴时在 Render 按实际显示位置衔接。
            if (_renderingChase || current.Movement.Control == BattleMovementControl.Chase) return 0;
            var before = BattleHeroPose.SamplePosition(oldPrevious, oldCurrent, alpha, _navigation);
            var after = BattleHeroPose.SamplePosition(previous, current, alpha, _navigation);
            if (_correction.Enabled)
            {
                _correction.AddCorrection(before, after, current.CollisionRadius, _navigation);
            }
            return Vector3.Distance(before, after);
        }

        internal void Observe(int slot)
        {
            _views[LocalSlot].MoveHighlightTo(_views[slot]);
            LocalSlot = slot;
        }

        internal void InitReplay(BattleReplayFile file) => _replayAnimations = new BattleAnimationTimeline(file, _views);

        internal void RenderReplay(in BattlePresentationFrame frame, int step)
        {
            // 位置、朝向和动作都取自同一播放时刻，倒拖不依赖上一轮显示的姿势。
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                SampleAttributes(i, frame.Heroes[i]);
                var pose = BattleHeroPose.Sample(frame.Heroes[i], frame.NextHeroes[i], frame.RenderAlpha, _navigation, false);
                _views[i].ApplyReplayPose(pose);
            }
            _replayAnimations.Sample(step, frame);
        }

        internal void Render(in BattlePresentationFrame frame, float maxTurnDegrees)
        {
            // 帧末状态描述本次插值对应的逻辑步。播放耗尽时保持最后的权威状态。
            var next = frame.NextHeroes.IsEmpty ? frame.Heroes : frame.NextHeroes;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                if (i == frame.PredictedSlot)
                {
                    // 预测只负责移动，血条、属性面板和飘字统一采样权威播放端点。
                    SampleAttributes(i, frame.Heroes[i]);
                    var control = frame.PredictedCurrent.Movement.Control;
                    // 追击结束后播完最后一段权威轨迹。新摇杆立即接管，不等播放时间轴追上。
                    bool chase = control == BattleMovementControl.Chase
                        || (_renderingChase && control == BattleMovementControl.None && frame.Heroes[i].Movement.Control == BattleMovementControl.Chase);
                    var pose = chase
                        ? BattleHeroPose.Sample(frame.Heroes[i], next[i], frame.RenderAlpha, _navigation, false)
                        : BattleHeroPose.Sample(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, _navigation, true);
                    if (_renderingChase != chase)
                    {
                        _renderingChase = chase;
                        _correction.Reset();
                        if (_correction.Enabled)
                            _correction.AddCorrection(LocalPosition, pose.position, frame.PredictedCurrent.CollisionRadius, _navigation);
                    }
                    if (_correction.Enabled)
                    {
                        pose.position = _correction.Apply(pose.position, frame.PredictedCurrent, _navigation);
                    }
                    var locomotion = chase ? next[i].Movement.Locomotion : frame.PredictedCurrent.Movement.Locomotion;
                    _views[i].ApplyPose(pose, locomotion, maxTurnDegrees);
                }
                else
                {
                    // 生命按播放时刻离散切换，不提前显示下个插值端点的扣血。
                    if (frame.RenderAlpha >= 1) SampleAttributes(i, next[i]);
                    else SampleAttributes(i, frame.Heroes[i]);
                    var pose = BattleHeroPose.Sample(frame.Heroes[i], next[i], frame.RenderAlpha, _navigation, false);
                    _views[i].ApplyPose(pose, next[i].Movement.Locomotion, maxTurnDegrees);
                }
            }
        }

        private void SampleAttributes(int slot, in BattleHeroState state)
        {
            _healthRatios[slot] = (float)state.Health / state.MaxHealth;
            if (slot == LocalSlot)
                LocalAttributes = state.Attributes;
        }

        internal void UnInit()
        {
            _replayAnimations?.Dispose();
            _replayAnimations = null;
            LocalAttributes = default;
            ResetCorrection();
            _views = null;
            _navigation = null;
        }
    }
}
