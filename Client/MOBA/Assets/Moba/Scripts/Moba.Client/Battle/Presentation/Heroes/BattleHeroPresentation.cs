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
        private IReadOnlyList<HeroInitData> _heroes;
        private BattleAnimationSampler _animations;
        private readonly (float, float, float, float)[] _healthBarEnds = new (float, float, float, float)[BattleSeat.Capacity];
        private readonly float[] _manaFractions = new float[BattleSeat.Capacity];
        private readonly int[] _respawnSeconds = new int[BattleSeat.Capacity];
        internal (float Health, float Universal, float Physical, float Magical) HealthBarEnds(int slot) => _healthBarEnds[slot];
        internal float ManaFraction(int slot) => _manaFractions[slot];
        internal int RespawnSeconds(int slot) => _respawnSeconds[slot];
        private BattleNavigationSystem _navigation;
        private readonly BattleRenderCorrection _correction = new BattleRenderCorrection();
        private bool _renderingChase;

        internal BattleEntityAttributeValues LocalAttributes { get; private set; }
        internal int LocalSlot { get; private set; }
        internal Vector3 LocalPosition => HeroPosition(LocalSlot);
        internal Transform HeroRoot(int slot) => _views[slot].Root;
        internal Vector3 HeroPosition(int slot) => _views[slot].Position;
        internal float HeroScale(int slot) => _views[slot].Scale;
        internal Vector3 HeroAnchor(int slot, float localHeight) => HeroPosition(slot) + Vector3.up * (localHeight * HeroScale(slot));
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
            _heroes = heroes;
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
                float health = (float)hero.Attributes.Health / hero.Attributes.MaxHealth;
                _healthBarEnds[slot] = (health, health, health, health);
                _views[slot] = new BattleHeroView(scene.Root, hero, heroAssets.Prefab, heroAssets.Icon,
                    hero.Seat.TeamId == 1 ? blue : red, local ? gold : null, quad, shadow);
            }
            _animations = new BattleAnimationSampler(_views, heroes);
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
            if (oldCurrent.LifeState != current.LifeState || current.LifeState == BattleLifeState.Dead)
            {
                ResetCorrection();
                return 0;
            }
            if (_renderingChase || current.Movement.Control == BattleMovementControl.Chase)
            {
                return 0;
            }
            var before = BattleHeroPose.SamplePosition(oldPrevious, oldCurrent, alpha, _navigation);
            var after = BattleHeroPose.SamplePosition(previous, current, alpha, _navigation);
            if (_correction.Enabled)
            {
                _correction.AddCorrection(before, after, current.PathingRadius, _navigation);
            }
            return Vector3.Distance(before, after);
        }

        internal void Observe(int slot)
        {
            _views[LocalSlot].MoveHighlightTo(_views[slot]);
            LocalSlot = slot;
        }

        // 滑步和落地后摇共用 Attack 动画，播放轴追上前仍需使用本人已还原的位移。
        private bool IsDash(int slot, BattleActionState action) => action.CommandSeq != 0 &&
            _heroes[slot].Definition.Resolve(action.Slot, action.AbilityId)?.Graph?.HasDash == true;

        internal int RenderPoses(in BattlePresentationFrame frame, float? maxTurnDegrees)
        {
            if (frame.Heroes.IsEmpty)
            {
                return -1;
            }
            var next = frame.NextHeroes;
            int predictedSlot = -1;
            for (int i = 0; i < frame.Heroes.Length; ++i)
            {
                Pose pose;
                ref readonly var displayed = ref (frame.RenderAlpha >= 1 ? ref next[i] : ref frame.Heroes[i]);
                SampleAttributes(i, displayed, frame.RenderSeconds);
                if (i == frame.PredictedSlot && displayed.LifeState == BattleLifeState.Alive &&
                    frame.PredictedCurrent.LifeState == BattleLifeState.Alive &&
                    (IsDash(i, displayed.Action) || IsDash(i, frame.PredictedCurrent.Action) ||
                     (frame.CancelledAttack != 0 && displayed.Action.ActionSequence == frame.CancelledAttack) ||
                     (displayed.CurrentAnimation.Type != BattleAnimationType.Attack &&
                        (frame.AttackWindup.HasValue || frame.PredictedCurrent.CurrentAnimation.Type != BattleAnimationType.Attack))))
                {
                    // 预测只驱动本人姿态与动画，血条、属性面板和飘字统一采样权威播放端点。
                    var control = frame.PredictedCurrent.Movement.Control;
                    // 追击结束后播完最后一段权威轨迹。新摇杆立即接管，不等播放时间轴追上。
                    bool chase = control == BattleMovementControl.Chase
                        || (_renderingChase && control == BattleMovementControl.None && frame.Heroes[i].Movement.Control == BattleMovementControl.Chase);
                    if (!chase)
                    {
                        predictedSlot = i;
                    }
                    pose = chase
                        ? BattleHeroPose.Sample(frame.Heroes[i], next[i], frame.RenderAlpha, _navigation, false)
                        : BattleHeroPose.Sample(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, _navigation, true);
                    if (_renderingChase != chase)
                    {
                        _renderingChase = chase;
                        _correction.Reset();
                        if (_correction.Enabled)
                        {
                            _correction.AddCorrection(LocalPosition, pose.position, frame.PredictedCurrent.PathingRadius, _navigation);
                        }
                    }
                    if (_correction.Enabled)
                    {
                        pose.position = _correction.Apply(pose.position, frame.PredictedCurrent, _navigation);
                    }
                }
                else
                {
                    // 生命按播放时刻离散切换，不提前显示下个插值端点的扣血。
                    if (i == frame.PredictedSlot)
                    {
                        ResetCorrection();
                    }
                    pose = BattleHeroPose.Sample(frame.Heroes[i], next[i], frame.RenderAlpha, _navigation, false);
                }
                _views[i].ApplyPose(pose, maxTurnDegrees, displayed.CollisionRadius.ToFloat());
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

        private void SampleAttributes(int slot, in BattleHeroState state, double seconds)
        {
            // 同一标尺下按累计值计算各段右端点，满血加盾也能完整显示。
            long universal = (long)state.Health + state.UniversalShield;
            long physical = universal + state.PhysicalShield;
            long magical = physical + state.MagicalShield;
            float scale = Mathf.Max(state.MaxHealth, magical);
            _healthBarEnds[slot] = (state.Health / scale, universal / scale, physical / scale, magical / scale);
            _manaFractions[slot] = (float)state.Mana / state.Attributes.MaxMana;
            _respawnSeconds[slot] = state.LifeState == BattleLifeState.Dead
                ? Mathf.Max(1, Mathf.CeilToInt((float)(state.RespawnTime.ToDouble() - seconds))) : 0;
            if (slot == LocalSlot)
            {
                LocalAttributes = state.Attributes;
            }
        }

        internal void UnInit()
        {
            _animations?.Dispose();
            _animations = null;
            LocalAttributes = default;
            ResetCorrection();
            _views = null;
            _heroes = null;
            _navigation = null;
        }
    }
}
