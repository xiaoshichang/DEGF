using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using static Moba.Client.BattleIndicatorRenderer;

namespace Moba.Client
{
    /// <summary>组合本机瞄准预览。预览只表示理论方向和距离。</summary>
    internal sealed class BattleIndicatorPresentation
    {
        internal static readonly Color Invalid = new(1, .12f, .12f);
        internal static readonly Color Chase = new(1, .58f, .06f);
        private static readonly Color Aim = new(.08f, .84f, 1);
        private readonly BattleIndicatorRenderer _draw;
        private readonly BattleHeroPresentation _heroes;

        internal BattleIndicatorPresentation(BattleIndicatorRenderer draw, BattleHeroPresentation heroes)
        {
            _draw = draw;
            _heroes = heroes;
        }

        internal void Render(in BattleAbilityPreview preview, BattleHero source)
        {
            var state = preview.State;
            if (state.Phase == BattleAbilityInputPhase.Idle)
            {
                return;
            }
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
            if (type == AbilityIndicatorType.None)
            {
                return;
            }
            if (type == AbilityIndicatorType.SelfCircle)
            {
                Area(origin, shape, color);
                return;
            }

            var requested = preview.Requested;
            if (range > 0)
            {
                _draw.Ring(origin, range, Fade(color, .52f), .065f);
            }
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
                    if (type == AbilityIndicatorType.PlacementCircle)
                    {
                        _draw.Ring(point, .53f, color, .1f, true);
                    }
                }
                _draw.Cross(point, color);
                return;
            }
            if (type == AbilityIndicatorType.Knockback && requested.Kind == BattleTargetKind.Entity && !preview.Invalid)
            {
                var target = (BattleHero)source.Battle.GetSystem<BattleEntitySystem>().GetEntity(requested.EntityId);
                var start = _heroes.HeroPosition(target.Seat.SeatId - 1);
                var d = BattleHeroPose.ToWorld(target.Transform.Position - source.Transform.Position).normalized;
                if (d != Vector3.zero)
                {
                    Strip(start, d, shape.Distance.ToFloat(), shape.Width.ToFloat(), color, type);
                }
                return;
            }
            if (requested.Kind != BattleTargetKind.Direction)
            {
                return;
            }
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
            if (inner <= 0)
            {
                return;
            }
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
            if (angle >= 360)
            {
                return;
            }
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
                for (int i = 1; i <= 3; i++)
                {
                    _draw.Tip(origin + d * (distance * i * .25f), d, .53f, color);
                }
            }
            else if (type == AbilityIndicatorType.ReturnArrow)
            {
                var offset = side * .48f;
                _draw.Arrow(origin + offset, end + offset, color);
                _draw.Dashes(end - offset, origin - offset, Fade(color, .7f));
                _draw.Tip(origin - offset + d, -d, .46f, color);
            }
            else
            {
                _draw.Arrow(origin, end, color);
            }
        }
    }
}
