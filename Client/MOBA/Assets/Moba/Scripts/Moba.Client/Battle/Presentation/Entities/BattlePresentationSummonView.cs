using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    internal sealed class BattlePresentationSummonView : BattlePresentationUnitView
    {
        private readonly SummonDefinition _definition;
        internal int DisplayIndex { get; set; }
        internal RectTransform Plate { get; set; }
        internal BattlePresentationHeroView Owner { get; }

        internal BattlePresentationSummonView(Transform parent, BattleNavigationSystem navigation, GameObject prefab, float scale,
            BattlePresentationHeroView owner, in BattleSummonState unit, Material ring)
            : base(parent, new BattleEntityId(unit.EntityId), "Summon", prefab,
                BattlePresentationPose.ToPose(unit.Position, unit.Direction), navigation, owner.TeamId,
                owner.Definition.Summons[unit.DefinitionId].Attributes, ring)
        {
            Model.transform.localScale *= scale;
            Owner = owner;
            _definition = owner.Definition.Summons[unit.DefinitionId];
        }

        internal void Sample(in BattleSummonState unit, in BattlePresentationFrame frame, float? deltaSeconds)
        {
            var attributes = unit.Vitals(_definition.Attributes);
            SampleVitals(attributes, unit.Universal, unit.Physical, unit.Magical);
            if (!frame.NextWorld.TrySummon(unit.EntityId, out var next)) next = unit;
            var pose = new Pose(Pose.SamplePosition(unit.Position, next.Position, _definition.PathingRadius, frame.RenderAlpha),
                BattlePresentationPose.SampleRotation(unit.Direction, next.Direction, frame.RenderAlpha));
            Pose.Apply(pose, ModelScale, deltaSeconds);
        }
    }
}
