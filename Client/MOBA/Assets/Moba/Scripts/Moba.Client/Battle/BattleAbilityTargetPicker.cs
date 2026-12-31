using Assets.Scripts.DE.Client.Framework;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>按玩家看到的模型和名牌拾取候选。实际阵营、距离和锁定仍由权威端复核。</summary>
    internal sealed class BattleAbilityTargetPicker
    {
        private readonly BattleHero _source;
        private readonly BattlePresentationEntityViews _views;
        private readonly RectTransform[] _plates;
        private readonly BattleEntitySystem _entities;
        private readonly BattleTargetingSystem _targeting;

        internal BattleAbilityTargetPicker(BattleHero source, BattlePresentationEntityViews views, RectTransform[] plates)
        {
            _source = source;
            _views = views;
            _plates = plates;
            _entities = source.Battle.GetSystem<BattleEntitySystem>();
            _targeting = source.Battle.GetSystem<BattleTargetingSystem>();
        }

        internal static BattleTarget Direction(Vector2 direction) =>
            BattleTarget.FromDirection(new FixedVector2((FixedPoint)direction.x, (FixedPoint)direction.y));

        internal static BattleTarget Ground(Vector2 screen)
        {
            if (!BattlePresentationCamera.TryGroundPoint(screen, out var point))
            {
                return default;
            }
            return BattleTarget.FromPoint(new FixedVector2((FixedPoint)point.x, (FixedPoint)point.z));
        }

        internal BattleTarget Aim(AbilitySpec spec, Vector2 offset, float radius, FixedPoint range)
        {
            if (offset.sqrMagnitude < 12 * 12)
            {
                if (spec.Ability.InputTrigger == AbilityInputTrigger.Charge)
                    return BattleTarget.FromPoint(_source.Transform.Position + _source.Transform.Direction * range);
                return default;
            }
            var direction = BattleInputController.WorldDirection(offset);
            var type = spec.Ability.TargetType;
            if (type == AbilityTargetType.Direction)
            {
                return Direction(direction);
            }

            var distance = range * (FixedPoint)Mathf.Clamp01(offset.magnitude / radius);
            var point = _source.Transform.Position + Direction(direction).Vector * distance;
            if (type == AbilityTargetType.Point)
            {
                return BattleTarget.FromPoint(point);
            }

            // 单体轮盘用落点附近的屏幕候选，仍须明确命中一个单位。
            var screen = CameraModule.Instance.OutputCamera.WorldToScreenPoint(BattlePresentationPose.ToWorld(point) + Vector3.up);
            return screen.z > 0 ? PickUnit(screen, type) : default;
        }

        internal BattleTarget PickUnit(Vector2 screen, AbilityTargetType type)
        {
            var camera = CameraModule.Instance.OutputCamera;
            var entities = _entities.Entities;
            BattleEntityId best = default;
            float bestDistance = float.PositiveInfinity;
            bool onPlate = false;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is not BattleUnit candidate || !BattleTargetRules.IsSelectable(candidate)
                    || !BattleTargetRules.IsVisible(_source, candidate)
                    || BattleTargetRules.IsAlly(_source, candidate) != (type == AbilityTargetType.Ally))
                {
                    continue;
                }

                if (!_views.TryView(candidate.Id, out var view)) continue;
                var plate = candidate is BattleHero hero ? _plates[hero.Seat.SeatId - 1] : ((BattlePresentationSummonView)view).Plate;
                var pose = view.Pose;
                var position = pose.Position;
                var height = Vector3.up * ((candidate is BattleHero ? 2.3f : 1.45f) * pose.Scale);
                var center = camera.WorldToScreenPoint(position + height * .5f);
                if (center.z <= 0)
                {
                    continue;
                }
                bool hit = plate != null && plate.gameObject.activeInHierarchy && RectTransformUtility.RectangleContainsScreenPoint(plate, screen);
                float distance = (screen - (Vector2)(hit ? plate.position : center)).sqrMagnitude;
                if (!hit)
                {
                    // 拉近镜头后，脚底和头部也应当能点中。
                    Vector2 feet = camera.WorldToScreenPoint(position);
                    Vector2 axis = (Vector2)camera.WorldToScreenPoint(position + height) - feet;
                    float along = Mathf.Clamp01(Vector2.Dot(screen - feet, axis) / Mathf.Max(axis.sqrMagnitude, 1f));
                    distance = (screen - feet - axis * along).sqrMagnitude;
                }
                float radius = (candidate is BattleHero ? 55 : 38) * _plates[0].lossyScale.x;
                if (!hit && (onPlate || distance > radius * radius))
                {
                    continue;
                }
                if (hit == onPlate && (distance > bestDistance || distance == bestDistance && candidate.Id.Value >= best.Value))
                {
                    continue;
                }
                best = candidate.Id;
                bestDistance = distance;
                onPlate = hit;
            }
            return best.IsValid ? BattleTarget.FromEntity(best) : default;
        }

        internal BattleTargetResult FirstEnemy(AbilitySpec spec, BattleEntityId id) =>
            _targeting.ValidateFirstEnemy(_source, spec, id);

        internal BattleTargetResult Evaluate(AbilitySpec spec, in BattleTarget target) =>
            _targeting.ValidateTarget(_source, spec, target);

        internal static string Error(in BattleTargetResult result)
        {
            if (result.Failure == BattleTargetFailure.InvalidTargetType)
            {
                return "No valid target";
            }
            if (result.Status != BattleTargetStatus.Invalid)
            {
                return null;
            }
            return result.Failure switch
            {
                BattleTargetFailure.OutOfRange => "Out of range",
                BattleTargetFailure.DuplicateTarget => "Choose a different enemy",
                BattleTargetFailure.InvalidPosition => "Invalid placement",
                _ => "Invalid target"
            };
        }
    }
}
