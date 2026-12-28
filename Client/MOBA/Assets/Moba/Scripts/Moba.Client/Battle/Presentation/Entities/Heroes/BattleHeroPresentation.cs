using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个英雄的模型、席位和 HUD 数据。观察者切换时只转移高亮。</summary>
    internal sealed class BattleHeroPresentation : BattleUnitPresentation
    {
        private Transform _highlight;
        internal int Slot { get; }
        internal HeroDefinition Definition { get; }
        internal Animator Animator { get; }
        internal Sprite Icon { get; }
        internal float ManaFraction => (float)Attributes.Mana / Attributes.MaxMana;
        internal int RespawnSeconds { get; private set; }

        internal BattleHeroPresentation(Transform parent, in HeroInitData hero, GameObject prefab, Sprite icon,
            Material teamRing, Material localRing, Mesh quad, Material shadow)
            : base(parent, hero.EntityId, "Hero", prefab, BattleHeroPose.ToPose(hero.SpawnPosition, hero.SpawnDirection),
                hero.Seat.TeamId, hero.Attributes, teamRing)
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

        internal void SampleAttributes(in BattleHeroState state, double seconds)
        {
            SampleVitals(state.Attributes, state.UniversalShield, state.PhysicalShield, state.MagicalShield);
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

        internal void MoveHighlightTo(BattleHeroPresentation target)
        {
            _highlight.SetParent(target.Root, false);
            target._highlight = _highlight;
            _highlight = null;
        }
    }
}
