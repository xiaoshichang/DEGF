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

        // 直接由箭的当前姿态和飞行时间画出尾迹。复用模型、暂停和跳帧都不会把两枚箭连在一起。
        private static void DrawTrail(BattleIndicatorRenderer draw, Vector3 center, Vector3 forward,
            float distance, bool empowered)
        {
            var side = BattleIndicatorRenderer.Right(forward);
            if (empowered)
            {
                var gold = new Color(1, .53f, .035f);
                float length = Mathf.Min(1.65f, .28f + distance);
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    var offset = side * sign;
                    draw.Streak(center - forward * length + offset * .31f,
                        center + forward * .27f + offset * .075f, .14f, gold);
                }
                draw.Tip(center + forward * .63f, forward, .32f, new Color(1, .91f, .39f));
                return;
            }

            var cyan = new Color(.015f, .73f, 1);
            var head = center + forward * .64f;
            var tail = center - forward * Mathf.Min(2.65f, .32f + distance);
            draw.Streak(tail, head, .30f, cyan);
            // 两道向后掠的侧翼使贯阵神箭在与普攻交叠时仍有独立轮廓。
            var wing = center - forward * .54f;
            draw.Streak(wing + side * .48f, head, .16f, cyan);
            draw.Streak(wing - side * .48f, head, .16f, cyan);
            draw.Tip(head + forward * .14f, forward, .39f, new Color(.74f, .98f, 1));
        }

        internal void Render(in BattlePresentationFrame frame, BattleIndicatorRenderer draw)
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
                    var center = BattleHeroPose.ToWorld(position) + Vector3.up * LaneArrowPose.Height;
                    var forward = BattleHeroPose.ToWorld(direction).normalized;
                    view.SetPositionAndRotation(center, Quaternion.LookRotation(forward));
                    if (shot.Empowered || _heroes[i].Definition[shot.Slot].Id == 100201)
                    {
                        float age = (float)(frame.RenderSeconds - BattleAttackSampling.StepTime(shot.LaunchTime));
                        float speed = shot.Empowered ? _heroes[i].Definition.AttackProjectileSpeed.ToFloat()
                            : BattleHeroPose.ToWorld(shot.Step).magnitude * BattleInstance.FrameRate;
                        DrawTrail(draw, center, forward, age * speed, shot.Empowered);
                    }
                    view.gameObject.SetActive(true);
                }
            }
            for (int i = used; i < _views.Count; ++i) _views[i].gameObject.SetActive(false);
        }
    }
}
