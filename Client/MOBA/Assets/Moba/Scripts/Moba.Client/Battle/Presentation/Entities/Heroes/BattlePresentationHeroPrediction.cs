using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>仅在本机预测此英雄期间存在。接管时创建，失去控制时连同平滑偏移一起释放。</summary>
    internal sealed class BattlePresentationHeroPrediction
    {
        private readonly BattlePresentationHeroView _hero;
        private readonly BattleRenderCorrection _correction = new();
        private bool _renderingChase;

        internal BattlePresentationHeroPrediction(BattlePresentationHeroView hero) => _hero = hero;

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal void SetSmoothing(bool enabled) => _correction.SetEnabled(enabled);
#endif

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
            if (oldCurrent.LastBlink != current.LastBlink || oldCurrent.LifeState != current.LifeState || current.LifeState != BattleLifeState.Alive)
            {
                ResetCorrection();
                return 0;
            }
            if (_renderingChase || current.Movement.Control == BattleMovementControl.Chase)
            {
                return 0;
            }
            var before = _hero.SamplePosition(oldPrevious, oldCurrent, alpha);
            var after = _hero.SamplePosition(previous, current, alpha);
            if (_correction.Enabled)
            {
                _correction.AddCorrection(before, after, current.PathingRadius, _hero.Pose.Navigation);
            }
            return Vector3.Distance(before, after);
        }

        internal Pose Sample(in BattlePresentationFrame frame, in BattleHeroState displayed, out bool predicted)
        {
            ref readonly var from = ref frame.Heroes[_hero.Slot];
            if (!CanPredict(_hero.Definition, displayed, frame))
            {
                predicted = false;
                ResetCorrection();
                return _hero.SampleAuthority(frame);
            }

            // 追击结束后播完最后一段权威轨迹。新摇杆立即接管，不等播放时间轴追上。
            var control = frame.PredictedCurrent.Movement.Control;
            bool chase = control == BattleMovementControl.Chase ||
                (_renderingChase && control == BattleMovementControl.None && from.Movement.Control == BattleMovementControl.Chase);
            predicted = !chase;
            var pose = chase
                ? _hero.SampleAuthority(frame)
                : _hero.SamplePose(frame.PredictedPrevious, frame.PredictedCurrent, frame.LocalAlpha, 1);
            if (_renderingChase != chase)
            {
                _renderingChase = chase;
                _correction.Reset();
                if (_correction.Enabled)
                {
                    _correction.AddCorrection(_hero.Pose.Position, pose.position, frame.PredictedCurrent.PathingRadius, _hero.Pose.Navigation);
                }
            }
            if (_correction.Enabled)
            {
                pose.position = _correction.Apply(pose.position, frame.PredictedCurrent, _hero.Pose.Navigation);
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
    }
}
