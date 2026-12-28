using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>将两个相邻的权威或预测状态转换为当前播放时刻的 Unity 姿态。</summary>
    internal sealed class BattleHeroPose
    {
        private BattleNavigationSystem _navigation;
        private readonly BattleRenderCorrection _correction = new();
        private bool _renderingChase;

        internal static Vector3 ToWorld(FixedVector2 p) => new Vector3(p.X.ToFloat(), 0, p.Y.ToFloat());

        internal static Pose ToPose(FixedVector2 position, FixedVector2 direction) =>
            new Pose(ToWorld(position), Quaternion.LookRotation(ToWorld(direction)));

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal bool SmoothingEnabled
        {
            get => _correction.Enabled;
            set => _correction.SetEnabled(value);
        }
#endif

        internal void Init(BattleNavigationSystem navigation) => _navigation = navigation;

        internal void UnInit()
        {
            ResetCorrection();
            _navigation = null;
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
            var before = SamplePosition(oldPrevious, oldCurrent, alpha);
            var after = SamplePosition(previous, current, alpha);
            if (_correction.Enabled)
            {
                _correction.AddCorrection(before, after, current.PathingRadius, _navigation);
            }
            return Vector3.Distance(before, after);
        }

        internal Pose Sample(BattleHeroPresentation hero, in BattlePresentationFrame frame, in BattleHeroState displayed, out bool predicted)
        {
            int slot = hero.Slot;
            ref readonly var from = ref frame.Heroes[slot];
            ref readonly var to = ref frame.NextHeroes[slot];
            predicted = false;
            if (slot != frame.PredictedSlot)
            {
                return Interpolate(from, to, frame.RenderAlpha, false);
            }
            if (!CanPredict(hero.Definition, displayed, frame))
            {
                ResetCorrection();
                return Interpolate(from, to, frame.RenderAlpha, false);
            }

            // 追击结束后播完最后一段权威轨迹。新摇杆立即接管，不等播放时间轴追上。
            var control = frame.PredictedCurrent.Movement.Control;
            bool chase = control == BattleMovementControl.Chase ||
                (_renderingChase && control == BattleMovementControl.None && from.Movement.Control == BattleMovementControl.Chase);
            predicted = !chase;
            var pose = chase
                ? Interpolate(from, to, frame.RenderAlpha, false)
                : Interpolate(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, true);
            if (_renderingChase != chase)
            {
                _renderingChase = chase;
                _correction.Reset();
                if (_correction.Enabled)
                {
                    _correction.AddCorrection(hero.Position, pose.position, frame.PredictedCurrent.PathingRadius, _navigation);
                }
            }
            if (_correction.Enabled)
            {
                pose.position = _correction.Apply(pose.position, frame.PredictedCurrent, _navigation);
            }
            return pose;
        }

        private static bool CanPredict(HeroDefinition definition, in BattleHeroState displayed, in BattlePresentationFrame frame)
        {
            // 滑步和落地后摇共用 Attack 动画，播放轴追上前仍需使用本人已还原的位移。
            bool IsDash(in BattleActionState action) => action.CommandSeq != 0 &&
                definition.Resolve(action.Slot, action.AbilityId)?.Graph?.HasDash == true;

            ref readonly var current = ref frame.PredictedCurrent;
            return displayed.LifeState == BattleLifeState.Alive && current.LifeState == BattleLifeState.Alive &&
                (IsDash(displayed.Action) || IsDash(current.Action) ||
                 (frame.CancelledAttack != 0 && displayed.Action.ActionSequence == frame.CancelledAttack) ||
                 (displayed.CurrentAnimation.Type != BattleAnimationType.Attack &&
                    (frame.AttackWindup.HasValue || current.CurrentAnimation.Type != BattleAnimationType.Attack)));
        }

        // 本人模型直接追随当前预测朝向，避免急转时叠加两次旋转插值。代理仍按播放时刻取朝向。
        private Pose Interpolate(in BattleHeroState from, in BattleHeroState to, float alpha, bool predicted)
        {
            if (from.LifeState == BattleLifeState.Dead && alpha < 1)
            {
                return ToPose(from.Position, from.Direction);
            }
            var rotation = Quaternion.LookRotation(ToWorld(to.Direction));
            // 前摇结束前保持指向目标，防止插值提前转向出手后恢复的摇杆方向。
            if (alpha < 1 && from.Action.Phase == AbilityPhase.Windup && from.CurrentAnimation.Type == BattleAnimationType.Attack
                && to.CurrentAnimation.Type != BattleAnimationType.Attack)
            {
                rotation = Quaternion.LookRotation(ToWorld(from.Direction));
            }
            else if (!predicted && from.Direction != to.Direction)
            {
                rotation = Quaternion.Slerp(Quaternion.LookRotation(ToWorld(from.Direction)), rotation, alpha);
            }
            return new Pose(SamplePosition(from, to, alpha), rotation);
        }

        private Vector3 SamplePosition(in BattleHeroState from, in BattleHeroState to, float alpha)
        {
            if (alpha >= 1)
            {
                return ToWorld(to.Position);
            }
            var start = ToWorld(from.Position);
            if (alpha <= 0 || from.Position == to.Position)
            {
                return start;
            }

            var end = ToWorld(to.Position);
            // 只对相邻权威或预测位置插值。直线受阻时保持前帧位置，禁止在表现层切过墙角。
            return _navigation.CanMove(from.Position, to.Position, from.PathingRadius) ? Vector3.Lerp(start, end, alpha) : start;
        }
    }
}
