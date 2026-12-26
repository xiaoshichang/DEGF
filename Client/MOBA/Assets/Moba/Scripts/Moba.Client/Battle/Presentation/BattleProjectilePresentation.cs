using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>烘焙时用同一模型姿态估计箭身高度。</summary>
    public static class LaneArrowPose
    {
        public const float Height = 1.15f;
        public static readonly Vector3 Scale = new(2.6f, 2.6f, 1.6f);
    }

    /// <summary>视图按当前播放位置复用。场景根节点统一释放模型和资源句柄。</summary>
    internal sealed class BattleProjectilePresentation
    {
        private readonly BattleSceneView _scene;
        private readonly GameObject _arrow;
        private readonly IReadOnlyList<HeroInitData> _heroes;
        private readonly Dictionary<uint, int> _slots = new();
        private readonly List<Transform> _views = new();

        internal BattleProjectilePresentation(BattleSceneView scene, IReadOnlyList<HeroInitData> heroes)
        {
            _scene = scene;
            _heroes = heroes;
            _arrow = scene.Load<GameObject>("Moba/Asb/SkillArt/Props/SM_Prop_Arrow_01.prefab");
            foreach (var hero in heroes) _slots.Add(hero.EntityId.Value, hero.Seat.SeatId - 1);
        }

        internal void Render(in BattlePresentationFrame frame)
        {
            int used = 0;
            var states = frame.RenderAlpha >= 1 ? frame.NextHeroes : frame.Heroes;
            for (int i = 0; i < states.Length; ++i)
            {
                ref readonly var source = ref states[i];
                for (int j = 0; j < source.ProjectileCount; ++j)
                {
                    var shot = source.Projectile(j);
                    var position = shot.Position;
                    var direction = shot.Step;
                    if (shot.Slot == AbilitySlot.BasicAttack)
                    {
                        ref readonly var target = ref frame.NextHeroes[_slots[shot.TargetId]];
                        position = BattleAttackSampling.ProjectilePosition(shot, frame.NextHeroes[i], target,
                            _heroes[i].Definition.AttackProjectileSpeed, frame.RenderAlpha);
                        direction = target.Position - position;
                    }
                    else if (frame.RenderAlpha < 1)
                        position = BattleAttackSampling.LinearProjectilePosition(shot, frame.RenderAlpha);
                    if (direction == FixedNumerics.FixedVector2.Zero) direction = source.Direction;
                    if (used == _views.Count)
                    {
                        var arrow = Object.Instantiate(_arrow, _scene.Root).transform;
                        arrow.localScale = Vector3.Scale(arrow.localScale, LaneArrowPose.Scale);
                        _views.Add(arrow);
                    }
                    var view = _views[used++];
                    view.SetPositionAndRotation(BattleHeroPose.ToWorld(position) + Vector3.up * LaneArrowPose.Height,
                        Quaternion.LookRotation(BattleHeroPose.ToWorld(direction)));
                    view.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < _views.Count; ++i) _views[i].gameObject.SetActive(false);
        }
    }
}
