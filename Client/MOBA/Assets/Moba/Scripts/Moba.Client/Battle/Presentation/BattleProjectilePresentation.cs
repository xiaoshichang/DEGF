using FixedNumerics;
using Moba.Battle;
using UnityEngine;
using static Moba.Battle.BattleAttackSampling;

namespace Moba.Client
{
    internal sealed partial class BattleCuePlayer
    {
        private GameplayCueConfig ProjectileCue(int caster, BattleProjectileState shot)
        {
            var ability = _initial[caster].Definition[shot.Slot];
            string effect = shot.ModifierNodeId == 0 ? null : Binding(shot.ModifierAbilityId, shot.ModifierNodeId)?.Active;
            return Find(string.IsNullOrEmpty(effect) ? Binding(ability.Id, shot.NodeId)?.Active : effect);
        }

        private GameplayCueParameters ProjectileSource(int caster, BattleProjectileState shot, Pose pose)
        {
            var ability = _initial[caster].Definition[shot.Slot];
            return new GameplayCueParameters(CueHost.Projectile, caster, caster, pose, pose.position,
                ability.Shape.Radius.ToFloat(), ability.Id, shot.ActionSequence,
                shot.TargetId == 0 ? -1 : _slots[shot.TargetId], shot.NodeId, shot.Id);
        }

        private void Projectile(in BattlePresentationFrame frame, int caster, in BattleHeroState state, BattleProjectileState shot)
        {
            var cue = ProjectileCue(caster, shot);
            if (cue == null) return;
            var position = shot.Position;
            var direction = shot.Step;
            if (shot.Slot == AbilitySlot.BasicAttack)
            {
                ref readonly var end = ref frame.NextHeroes[_slots[shot.TargetId]];
                position = ProjectilePosition(shot, frame.NextHeroes[caster], end,
                    _initial[caster].Definition[shot.Slot].Graph.ProjectileSpeed(shot.NodeId), frame.RenderAlpha);
                direction = end.Position - position;
            }
            else if (frame.RenderAlpha < 1) position = LinearProjectilePosition(shot, frame.RenderAlpha);
            var pose = BattleHeroPose.ToPose(position, direction == FixedVector2.Zero ? state.Direction : direction);
            Sustain(cue, ProjectileSource(caster, shot, pose), frame.RenderSeconds, StepTime(shot.LaunchTime), 0);
        }
    }
}
