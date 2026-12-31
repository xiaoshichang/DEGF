using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace Moba.Client
{
    /// <summary>本机瞄准预览和目标标记共用一张动态网格。预览只表示理论方向和距离。</summary>
    internal sealed partial class BattlePresentationIndicators
    {
        private static readonly Color Invalid = new(1, .12f, .12f);
        private static readonly Color Chase = new(1, .58f, .06f);
        private static readonly Color Aim = new(.08f, .84f, 1);
        private readonly BattlePresentationEntityViews _entities;

        internal BattlePresentationIndicators(BattlePresentationSceneView scene, BattlePresentationEntityViews entities)
        {
            _entities = entities;
            var material = scene.Load<Material>(BattlePresentationSceneView.MapFolder + "BattleIndicator.mat");
            _mesh = new Mesh { name = "Ability indicators" };
            var go = new GameObject("Ability indicators");
            go.transform.SetParent(scene.Root, true);
            go.transform.position = Vector3.up * .065f;
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
        }

        internal void UnInit() => Object.Destroy(_mesh);

        internal void Collect(BattleAbilityInputController input, ClientBattleFrameStateSync sync)
        {
            ClearTargets();
            if (input == null || !input.CanInput)
            {
                return;
            }
            var preview = input.Preview;
            DrawPreview(preview, input.Hero);
            DrawTargets(input, preview, sync);
        }

        private void DrawPreview(in BattleAbilityPreview preview, BattleHero source)
        {
            var state = preview.State;
            if (state.Phase == BattleAbilityInputPhase.Idle)
            {
                return;
            }
            var type = state.IndicatorType;
            var origin = _entities.LocalHero.Pose.Position;
            float range = state.PreviewRange(preview.Spec).ToFloat();
            var shape = preview.Spec.Ability.Shape;
            var color = state.IsCancelling ? Fade(Invalid, .4f) : preview.Invalid ? Invalid
                : preview.Result.Status == BattleTargetStatus.RequiresChase ? Chase : Aim;

            if (state.Slot == AbilitySlot.BasicAttack)
            {
                Ring(origin, range, color);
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
                Ring(origin, range, Fade(color, .52f), .065f);
            }
            if (requested.Kind == BattleTargetKind.Point)
            {
                var point = BattlePresentationPose.ToWorld(preview.Invalid ? requested.Vector : preview.Effective.Vector);
                if (preview.Invalid)
                {
                    Cross(point, color, true);
                    return;
                }
                if (requested.Vector != preview.Effective.Vector)
                {
                    var original = BattlePresentationPose.ToWorld(requested.Vector);
                    Dashes(point, original, Fade(color, .4f));
                    Cross(original, Fade(color, .65f));
                }
                if (type == AbilityIndicatorType.DashPoint)
                {
                    Dashes(origin, point, color);
                    Ring(point, .7f, color);
                }
                else
                {
                    Area(point, shape, color);
                    if (type == AbilityIndicatorType.PlacementCircle)
                    {
                        Ring(point, .53f, color, .1f, true);
                    }
                }
                Cross(point, color);
                return;
            }
            if (type == AbilityIndicatorType.Knockback && requested.Kind == BattleTargetKind.Entity && !preview.Invalid)
            {
                if (!_entities.TryView(requested.EntityId, out var view)) return;
                var target = (BattleUnit)source.Battle.GetSystem<BattleEntitySystem>().GetEntity(requested.EntityId);
                var start = view.Pose.Position;
                var d = BattlePresentationPose.ToWorld(target.Transform.Position - source.Transform.Position).normalized;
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
            var direction = BattlePresentationPose.ToWorld(requested.Vector).normalized;
            switch (type)
            {
                case AbilityIndicatorType.Sector:
                    Sector(origin, direction, range, shape, color);
                    break;
                case AbilityIndicatorType.DashArrow:
                    var end = origin + direction * range;
                    Arrow(origin, end, color);
                    Ring(end, .65f, color);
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
            Arc(center, Vector3.forward, 360, 0, radius, Fade(color, .17f));
            Ring(center, radius, color);
            float inner = shape.InnerRadius.ToFloat();
            if (inner <= 0)
            {
                return;
            }
            Arc(center, Vector3.forward, 360, 0, inner, Fade(color, .23f));
            Ring(center, inner, color);
        }

        private void Sector(Vector3 origin, Vector3 direction, float radius, AbilityShape shape, Color color)
        {
            float angle = shape.AngleDegrees.ToFloat(), inner = shape.InnerRadius.ToFloat();
            Arc(origin, direction, angle, 0, radius, Fade(color, .18f));
            if (inner > 0)
            {
                Arc(origin, direction, angle, inner, radius, Fade(color, .3f));
                Arc(origin, direction, angle, inner - .07f, inner, color);
            }
            Arc(origin, direction, angle, radius - .11f, radius, color);
            if (angle >= 360)
            {
                return;
            }
            var edge = direction * (radius * Mathf.Cos(angle * Mathf.Deg2Rad * .5f));
            var side = Right(direction) * (radius * Mathf.Sin(angle * Mathf.Deg2Rad * .5f));
            Line(origin, origin + edge + side, .085f, color);
            Line(origin, origin + edge - side, .085f, color);
        }

        private void Strip(Vector3 origin, Vector3 d, float distance, float width, Color color, AbilityIndicatorType type)
        {
            var end = origin + d * distance;
            var side = Right(d) * (.5f * width);
            Line(origin, end, width, Fade(color, .2f));
            Line(origin + side, end + side, .065f, color);
            Line(origin - side, end - side, .065f, color);
            if (type == AbilityIndicatorType.Rectangle)
            {
                Line(end - side, end + side, .11f, color);
                for (int i = 1; i <= 3; i++)
                {
                    Tip(origin + d * (distance * i * .25f), d, .53f, color);
                }
            }
            else if (type == AbilityIndicatorType.ReturnArrow)
            {
                var offset = side * .48f;
                Arrow(origin + offset, end + offset, color);
                Dashes(end - offset, origin - offset, Fade(color, .7f));
                Tip(origin - offset + d, -d, .46f, color);
            }
            else
            {
                Arrow(origin, end, color);
            }
        }
    }
}
