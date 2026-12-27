using System.Collections.Generic;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using static Moba.Client.BattleIndicatorRenderer;

namespace Moba.Client
{
    /// <summary>组合本机瞄准预览与技能阶段效果。预览只表示理论方向和距离。</summary>
    internal sealed class BattleIndicatorPresentation
    {
        internal static readonly Color Invalid = new(1, .12f, .12f);
        internal static readonly Color Chase = new(1, .58f, .06f);
        private static readonly Color Aim = new(.08f, .84f, 1);
        private readonly BattleIndicatorRenderer _draw;
        private readonly BattleHeroPresentation _heroes;

        private readonly IReadOnlyList<HeroInitData> _initial;

        internal BattleIndicatorPresentation(BattleIndicatorRenderer draw, BattleHeroPresentation heroes,
            IReadOnlyList<HeroInitData> initial)
        {
            _draw = draw;
            _heroes = heroes;
            _initial = initial;
        }

        // 用当前播放端点还原前摇预警和持续效果，回放跳转无需补播事件。
        internal void RenderEffects(in BattlePresentationFrame frame)
        {
            var states = frame.RenderAlpha >= 1 ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < states.Length; ++i)
            {
                ref readonly var state = ref states[i];
                var action = state.Action;
                if (action.CommandSeq != 0 && action.Phase is AbilityPhase.Windup or AbilityPhase.Recovery)
                {
                    var ability = _initial[i].Definition[action.Slot];
                    if (ability.Graph?.HasCircle == true)
                    {
                        var point = BattleHeroPose.ToWorld(action.Point);
                        if (action.Phase == AbilityPhase.Windup)
                        {
                            var color = _initial[i].Seat.TeamId == _initial[_heroes.LocalSlot].Seat.TeamId ? Aim : Invalid;
                            Area(point, ability.Shape, color);
                            _draw.Cross(point, color);
                        }
                        if (ability.Id == 100202)
                            ArrowRain(point, ability.Shape.Radius.ToFloat(), action, frame.RenderSeconds);
                    }
                }
                bool slowed = false, empowered = false;
                for (int j = 0; j < state.BuffCount; ++j)
                {
                    var buff = state.Buff(j);
                    slowed |= buff.Slow > 0;
                    empowered |= buff.AttackMultiplier > 0;
                }
                var position = _heroes.HeroPosition(i);
                // 滑步贴着最终显示位置，避免本人位移已结束时又在远端播放轴上拉出第二道残影。
                if (i == frame.PredictedSlot)
                {
                    ref readonly var local = ref (frame.LocalAlpha < 1 ? ref frame.PredictedPrevious : ref frame.PredictedCurrent);
                    Dash(position, local, frame.PredictedSeconds);
                }
                else Dash(position, state, frame.RenderSeconds);
                if (slowed) _draw.Ring(position, .86f * _heroes.HeroScale(i), new Color(.46f, .76f, 1), .08f, true);
                if (empowered) _draw.Ring(position, .97f * _heroes.HeroScale(i), new Color(1, .72f, .18f), .085f);
            }
        }

        private void ArrowRain(Vector3 center, float radius, BattleActionState action, double seconds)
        {
            bool falling = action.Phase == AbilityPhase.Windup;
            var impact = falling ? action.PhaseStartTime + action.PhaseDuration : action.PhaseStartTime;
            float age = (float)(seconds - BattleAttackSampling.StepTime(impact));
            if (age < -.24f || age >= .18f) return;

            var violet = new Color(.56f, .30f, 1);
            var light = new Color(.89f, .82f, 1);
            var slope = new Vector3(.13f, 1, .40f);
            // 固定的螺旋分布，错开起落高度，所有箭尖在同一个结算帧触地。
            const int count = 15;
            for (int j = 0; j < count; ++j)
            {
                float angle = j * 2.399963f;
                var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                var ground = center + radial * (radius * .91f * Mathf.Sqrt(j / (float)(count - 1)));
                if (falling)
                {
                    float t = 1 + age / (.24f - .017f * (j % 5));
                    if (t <= 0) continue;
                    var tip = ground + slope * (4.2f * (1 - t * t));
                    float opacity = Mathf.Min(1, t * 4);
                    _draw.Streak(tip + slope * 1.5f, tip, .16f, Fade(violet, opacity));
                    _draw.Streak(tip + slope * .48f, tip, .095f, Fade(light, opacity));
                }
                else
                {
                    float t = Mathf.Clamp01(age / .18f);
                    _draw.Streak(ground + slope * (1.3f * (1 - t)), ground, .15f, Fade(violet, 1 - t));
                    _draw.Ring(ground, .10f + .29f * t, Fade(light, 1 - t), .065f);
                }
            }
        }

        private void Dash(Vector3 position, in BattleHeroState state, double seconds)
        {
            var action = state.Action;
            if (action.Phase != AbilityPhase.Dashing || action.CommandSeq == 0) return;
            var forward = BattleHeroPose.ToWorld(state.Direction);
            var side = Right(forward);
            float elapsed = (float)(seconds - BattleAttackSampling.StepTime(action.PhaseStartTime));
            float progress = Mathf.Clamp01(elapsed / action.PhaseDuration.ToFloat());
            float length = Mathf.Lerp(.35f, 2.25f, progress * 1.8f);
            var gold = new Color(1, .55f, .06f);
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var offset = side * sign;
                var hip = position + offset * .34f + Vector3.up * .62f;
                _draw.Streak(hip - forward * length + offset * .26f, hip, .18f, gold);
                var foot = position + offset * .47f + Vector3.up * .14f;
                _draw.Streak(foot - forward * (length * .72f), foot, .10f, new Color(1, .88f, .46f));
            }
            _draw.Arc(position, forward, 112, .56f, .67f, Fade(gold, .9f - .5f * progress));
        }

        internal void Render(in BattleAbilityPreview preview, BattleHero source)
        {
            var state = preview.State;
            if (state.Phase == BattleAbilityInputPhase.Idle) return;
            var type = state.IndicatorType;
            var origin = _heroes.LocalPosition;
            float range = preview.Spec.CastRange.ToFloat();
            var shape = preview.Spec.Ability.Shape;
            var color = state.IsCancelling ? Fade(Invalid, .4f) : preview.Invalid ? Invalid
                : preview.Result.Status == BattleTargetStatus.RequiresChase ? Chase : Aim;

            if (state.Slot == AbilitySlot.BasicAttack)
            {
                _draw.Ring(origin, range, color);
                return;
            }
            if (type == AbilityIndicatorType.None) return;
            if (type == AbilityIndicatorType.SelfCircle)
            {
                Area(origin, shape, color);
                return;
            }

            var requested = preview.Requested;
            if (range > 0) _draw.Ring(origin, range, Fade(color, .52f), .065f);
            if (requested.Kind == BattleTargetKind.Point)
            {
                var point = BattleHeroPose.ToWorld(preview.Invalid ? requested.Vector : preview.Effective.Vector);
                if (preview.Invalid)
                {
                    _draw.Cross(point, color, true);
                    return;
                }
                if (requested.Vector != preview.Effective.Vector)
                {
                    var original = BattleHeroPose.ToWorld(requested.Vector);
                    _draw.Dashes(point, original, Fade(color, .4f));
                    _draw.Cross(original, Fade(color, .65f));
                }
                if (type == AbilityIndicatorType.DashPoint)
                {
                    _draw.Dashes(origin, point, color);
                    _draw.Ring(point, .7f, color);
                }
                else
                {
                    Area(point, shape, color);
                    if (type == AbilityIndicatorType.PlacementCircle) _draw.Ring(point, .53f, color, .1f, true);
                }
                _draw.Cross(point, color);
                return;
            }
            if (type == AbilityIndicatorType.Knockback && requested.Kind == BattleTargetKind.Entity && !preview.Invalid)
            {
                var target = (BattleHero)source.Battle.GetSystem<BattleEntitySystem>().GetEntity(requested.EntityId);
                var start = _heroes.HeroPosition(target.Seat.SeatId - 1);
                var d = BattleHeroPose.ToWorld(target.Transform.Position - source.Transform.Position).normalized;
                if (d != Vector3.zero) Strip(start, d, shape.Distance.ToFloat(), shape.Width.ToFloat(), color, type);
                return;
            }
            if (requested.Kind != BattleTargetKind.Direction) return;
            var direction = BattleHeroPose.ToWorld(requested.Vector).normalized;
            switch (type)
            {
                case AbilityIndicatorType.Sector:
                    Sector(origin, direction, range, shape, color);
                    break;
                case AbilityIndicatorType.DashArrow:
                    var end = origin + direction * range;
                    _draw.Arrow(origin, end, color);
                    _draw.Ring(end, .65f, color);
                    break;
                case AbilityIndicatorType.DirectionArrow:
                case AbilityIndicatorType.ReturnArrow:
                case AbilityIndicatorType.Rectangle:
                    Strip(origin, direction, range, shape.Width.ToFloat(), color, type);
                    break;
            }
        }

        private void Area(Vector3 center, AbilityShape shape, Color color)
        {
            float radius = shape.Radius.ToFloat();
            _draw.Arc(center, Vector3.forward, 360, 0, radius, Fade(color, .17f));
            _draw.Ring(center, radius, color);
            float inner = shape.InnerRadius.ToFloat();
            if (inner <= 0) return;
            _draw.Arc(center, Vector3.forward, 360, 0, inner, Fade(color, .23f));
            _draw.Ring(center, inner, color);
        }

        private void Sector(Vector3 origin, Vector3 direction, float radius, AbilityShape shape, Color color)
        {
            float angle = shape.AngleDegrees.ToFloat(), inner = shape.InnerRadius.ToFloat();
            _draw.Arc(origin, direction, angle, 0, radius, Fade(color, .18f));
            if (inner > 0)
            {
                _draw.Arc(origin, direction, angle, inner, radius, Fade(color, .3f));
                _draw.Arc(origin, direction, angle, inner - .07f, inner, color);
            }
            _draw.Arc(origin, direction, angle, radius - .11f, radius, color);
            if (angle >= 360) return;
            var edge = direction * (radius * Mathf.Cos(angle * Mathf.Deg2Rad * .5f));
            var side = Right(direction) * (radius * Mathf.Sin(angle * Mathf.Deg2Rad * .5f));
            _draw.Line(origin, origin + edge + side, .085f, color);
            _draw.Line(origin, origin + edge - side, .085f, color);
        }

        private void Strip(Vector3 origin, Vector3 d, float distance, float width, Color color, AbilityIndicatorType type)
        {
            var end = origin + d * distance;
            var side = Right(d) * (.5f * width);
            _draw.Line(origin, end, width, Fade(color, .2f));
            _draw.Line(origin + side, end + side, .065f, color);
            _draw.Line(origin - side, end - side, .065f, color);
            if (type == AbilityIndicatorType.Rectangle)
            {
                _draw.Line(end - side, end + side, .11f, color);
                for (int i = 1; i <= 3; i++) _draw.Tip(origin + d * (distance * i * .25f), d, .53f, color);
            }
            else if (type == AbilityIndicatorType.ReturnArrow)
            {
                var offset = side * .48f;
                _draw.Arrow(origin + offset, end + offset, color);
                _draw.Dashes(end - offset, origin - offset, Fade(color, .7f));
                _draw.Tip(origin - offset + d, -d, .46f, color);
            }
            else _draw.Arrow(origin, end, color);
        }
    }
}
