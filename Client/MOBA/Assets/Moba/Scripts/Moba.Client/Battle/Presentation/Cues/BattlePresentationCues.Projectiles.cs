using System;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    internal sealed partial class BattlePresentationCues
    {
        private GameplayCueConfig ProjectileCue(BattleProjectileState shot) =>
            Find(_projectiles[shot.ProjectileDefId].Presentation?.Active);

        private FixedVector2 Destination(uint target, ReadOnlySpan<BattleHeroState> heroes,
            in BattleWorldState world, FixedVector2 fallback)
        {
            int seat = HeroSlot(target);
            if (seat >= 0) return heroes[seat].Position;
            return world.TrySummon(target, out var unit) ? unit.Position : fallback;
        }

        private GameplayCueParameters ProjectileSource(int caster, Ability ability, BattleProjectileState shot, Pose pose) =>
            new GameplayCueParameters(CueHost.Projectile, caster, caster, pose, pose.position,
                ability.Shape.Radius.ToFloat(), ability.Id, shot.ActionSequence,
                shot.TargetId == 0 ? -1 : HeroSlot(shot.TargetId), shot.ProjectileDefId, shot.Id);

        private void Projectile(in BattlePresentationFrame frame, BattleProjectileState shot)
        {
            var cue = ProjectileCue(shot);
            if (cue == null) return;
            var ability = ResolveSource(frame.VisibleWorld, shot.SourceId, shot.Slot, shot.AbilityId, out int caster);
            var position = shot.Position;
            var direction = shot.Step;
            if (shot.TargetId != 0)
            {
                var destination = Destination(shot.TargetId, frame.NextHeroes, frame.NextWorld, position);
                if (frame.RenderAlpha < 1)
                {
                    position = ProjectilePosition(shot, frame.NextWorld, destination,
                        ability.Graph.GetProjectile(shot.ProjectileDefId).Speed, frame.RenderAlpha);
                }
                direction = destination - position;
            }
            else if (frame.RenderAlpha < 1)
            {
                position = LinearProjectilePosition(shot, frame.RenderAlpha);
            }
            var pose = BattlePresentationPose.ToPose(position, direction == FixedVector2.Zero ? frame.Heroes[caster].Direction : direction);
            Sustain(cue, ProjectileSource(caster, ability, shot, pose), frame.RenderSeconds, StepTime(shot.LaunchTime), 0);
        }
    }
}
