using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个英雄的模型、席位和 HUD 数据。观察者切换时只转移高亮。</summary>
    internal sealed class BattlePresentationHeroView : BattlePresentationUnitView
    {
        private Transform _highlight;
        internal BattlePresentationHeroPrediction Prediction { get; private set; }
        private readonly List<(Renderer renderer, Material normal, Material faded)> _stealth = new();
        internal bool Hidden => !Root.gameObject.activeSelf;
        internal int Slot { get; }
        internal HeroDefinition Definition { get; }
        internal Animator Animator { get; }
        internal Sprite Icon { get; }
        internal readonly List<(string kind, Sprite icon, int stacks)> StatusIcons = new();
        internal float ManaFraction => (float)Attributes.Mana / Attributes.MaxMana;
        internal float ChannelRemaining { get; private set; }
        internal int RespawnSeconds { get; private set; }

        internal BattlePresentationHeroView(Transform parent, BattleNavigationSystem navigation, in HeroInitData hero, GameObject prefab, Sprite icon,
            Material teamRing, Material localRing, Mesh quad, Material shadow)
            : base(parent, hero.EntityId, "Hero", prefab, BattlePresentationPose.ToPose(hero.SpawnPosition, hero.SpawnDirection),
                navigation, hero.Seat.TeamId, hero.Attributes, teamRing)
        {
            Slot = hero.Seat.SeatId - 1;
            Definition = hero.Definition;
            Icon = icon;
            Model.transform.localScale *= 1.12f;
            Animator = Model.GetComponent<Animator>();
            Animator.applyRootMotion = false;
            if (shadow != null)
            {
                AddShadow(Root, quad, shadow);
            }
            if (localRing != null)
            {
                _highlight = Ring(localRing, .73f, .08f).transform;
            }
        }

        // 快照按实例创建顺序遍历。同类状态保留最早仍生效的位置，层数取单一来源的最高值。
        internal void AddStatusIcon(string kind, Sprite icon, int stacks = 0)
        {
            for (int i = 0; i < StatusIcons.Count; ++i)
            {
                var current = StatusIcons[i];
                if (current.kind == kind)
                {
                    if (stacks > current.stacks)
                    {
                        StatusIcons[i] = (kind, icon, stacks);
                    }
                    return;
                }
            }
            StatusIcons.Add((kind, icon, stacks));
        }

        // 敌方隐藏整个单位，替身和已发射的弹道由独立的场景 Cue 继续显示。
        internal void SetStealth(bool active, int viewerTeam)
        {
            bool hide = active && TeamId != viewerTeam;
            if (Hidden != hide)
            {
                Root.gameObject.SetActive(!hide);
            }
            if (!active || hide)
            {
                if (_stealth.Count > 0)
                {
                    RestoreMaterials();
                }
                return;
            }
            if (_stealth.Count != 0)
            {
                return;
            }
            foreach (var renderer in Model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var normal = renderer.sharedMaterial;
                var faded = new Material(normal);
                faded.SetFloat("_Surface", 1);
                faded.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
                faded.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                faded.SetFloat("_ZWrite", 0);
                faded.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                faded.SetShaderPassEnabled("ShadowCaster", false);
                faded.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                faded.SetColor("_BaseColor", new Color(.58f, 1, .95f, .42f));
                _stealth.Add((renderer, normal, faded));
                renderer.sharedMaterial = faded;
            }
        }

        internal void RestoreMaterials()
        {
            foreach (var (renderer, normal, faded) in _stealth)
            {
                renderer.sharedMaterial = normal;
                Object.Destroy(faded);
            }
            _stealth.Clear();
        }

        internal void SetPredicted(bool active)
        {
            Prediction = active ? new BattlePresentationHeroPrediction(this) : null;
        }

        internal bool RenderPose(in BattlePresentationFrame frame, float? deltaSeconds)
        {
            // 预测只驱动姿态和动画，属性在权威端点离散切换。
            ref readonly var displayed = ref (frame.RenderAlpha >= 1 ? ref frame.NextHeroes[Slot] : ref frame.Heroes[Slot]);
            SampleAttributes(displayed, frame.RenderSeconds);
            bool predicted = false;
            var sample = Prediction == null ? SampleAuthority(frame) : Prediction.Sample(frame, displayed, out predicted);
            Pose.Apply(sample, ModelScale, deltaSeconds);
            return predicted;
        }

        internal Pose SampleAuthority(in BattlePresentationFrame frame) =>
            SamplePose(frame.Heroes[Slot], frame.NextHeroes[Slot], frame.RenderAlpha, frame.RenderAlpha);

        internal Vector3 SamplePosition(in BattleHeroState from, in BattleHeroState to, float alpha) =>
            from.LastBlink != to.LastBlink && alpha < 1 ? BattlePresentationPose.ToWorld(from.Position)
                : Pose.SamplePosition(from.Position, to.Position, from.PathingRadius, alpha);

        internal Pose SamplePose(in BattleHeroState from, in BattleHeroState to, float alpha, float rotationAlpha)
        {
            if ((from.LifeState == BattleLifeState.Dead || from.LastBlink != to.LastBlink) && alpha < 1)
            {
                return BattlePresentationPose.ToPose(from.Position, from.Direction);
            }
            // 前摇结束前保持指向目标，防止插值提前转向出手后恢复的摇杆方向。
            bool hold = alpha < 1 && from.Action.Phase == AbilityPhase.Windup && from.CurrentAnimation.Type == BattleAnimationType.Attack
                && to.CurrentAnimation.Type != BattleAnimationType.Attack;
            var rotation = hold ? Quaternion.LookRotation(BattlePresentationPose.ToWorld(from.Direction))
                : BattlePresentationPose.SampleRotation(from.Direction, to.Direction, rotationAlpha);
            return new Pose(SamplePosition(from, to, alpha), rotation);
        }

        private void SampleAttributes(in BattleHeroState state, double seconds)
        {
            SampleVitals(state.Attributes, state.UniversalShield, state.PhysicalShield, state.MagicalShield);
            var action = state.Action;
            ChannelRemaining = action.Phase == AbilityPhase.Channeling && action.CommandSeq != 0
                ? Mathf.Clamp01(1 - (float)((seconds - BattleAttackSampling.StepTime(action.PhaseStartTime)) / action.PhaseDuration.ToDouble()))
                : 0;
            RespawnSeconds = state.LifeState == BattleLifeState.Dead
                ? Mathf.Max(1, Mathf.CeilToInt((float)(state.RespawnTime.ToDouble() - seconds))) : 0;
        }

        private static void AddShadow(Transform parent, Mesh quad, Material material)
        {
            // 贴近战场平面，位于阵营圈下方，跟随逻辑根节点而非模型动画。
            var shadow = new GameObject("Hero Shadow");
            shadow.transform.SetParent(parent, false);
            shadow.transform.SetLocalPositionAndRotation(new Vector3(0, .015f, 0), Quaternion.Euler(90, 0, 0));
            shadow.transform.localScale = new Vector3(1.12f, .98f, 1);
            shadow.AddComponent<MeshFilter>().sharedMesh = quad;
            var renderer = shadow.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        internal void MoveHighlightTo(BattlePresentationHeroView target)
        {
            _highlight.SetParent(target.Root, false);
            target._highlight = _highlight;
            _highlight = null;
        }
    }
}
