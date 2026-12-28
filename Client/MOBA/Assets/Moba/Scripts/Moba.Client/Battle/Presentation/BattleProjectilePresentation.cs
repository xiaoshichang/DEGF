using FixedNumerics;
using Moba.Battle;
using UnityEngine;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    internal sealed partial class BattleCuePlayer
    {
        private GameplayCueConfig ProjectileCue(BattleProjectileState shot) =>
            Find(Binding(shot.AbilityId, shot.NodeId)?.Active);

        private GameplayCueParameters ProjectileSource(int caster, BattleProjectileState shot, Pose pose)
        {
            var ability = _initial[caster].Definition.Resolve(shot.Slot, shot.AbilityId);
            return new GameplayCueParameters(CueHost.Projectile, caster, caster, pose, pose.position,
                ability.Shape.Radius.ToFloat(), ability.Id, shot.ActionSequence,
                shot.TargetId == 0 ? -1 : _slots[shot.TargetId], shot.NodeId, shot.Id);
        }

        private void Projectile(in BattlePresentationFrame frame, int caster, in BattleHeroState state, BattleProjectileState shot)
        {
            var cue = ProjectileCue(shot);
            if (cue == null)
            {
                return;
            }
            var position = shot.Position;
            var direction = shot.Step;
            if (shot.Slot == AbilitySlot.BasicAttack)
            {
                ref readonly var end = ref frame.NextHeroes[_slots[shot.TargetId]];
                position = ProjectilePosition(shot, frame.NextHeroes[caster], end,
                    _initial[caster].Definition.Resolve(shot.Slot, shot.AbilityId).Graph.ProjectileSpeed(shot.NodeId), frame.RenderAlpha);
                direction = end.Position - position;
            }
            else if (frame.RenderAlpha < 1)
            {
                position = LinearProjectilePosition(shot, frame.RenderAlpha);
            }
            var pose = BattleHeroPose.ToPose(position, direction == FixedVector2.Zero ? state.Direction : direction);
            Sustain(cue, ProjectileSource(caster, shot, pose), frame.RenderSeconds, StepTime(shot.LaunchTime), 0);
        }
    }
}
