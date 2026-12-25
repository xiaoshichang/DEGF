using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个席位一个实例。负责英雄根节点，模型动画由战斗采样器驱动。</summary>
    internal sealed class BattleHeroView
    {
        private readonly Transform _root;
        private readonly float _baseRadius;
        private Transform _highlight;
        private readonly LineRenderer _teamRing;

        internal Animator Model { get; }
        internal Sprite Icon { get; }
        internal Vector3 Position => _root.position;
        internal float Scale => _root.localScale.x;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 Forward => _root.forward;
#endif

        internal BattleHeroView(Transform parent, in HeroInitData hero, GameObject prefab, Sprite icon,
            Material teamRing, Material localRing, Mesh quad, Material shadow)
        {
            Icon = icon;
            _baseRadius = hero.Attributes.CollisionRadius.ToFloat();
            _root = new GameObject($"Hero {hero.EntityId.Value}").transform;
            _root.SetParent(parent, false);
            var model = Object.Instantiate(prefab, _root, false);
            model.transform.localScale *= 1.12f;
            Model = model.GetComponent<Animator>();
            Model.applyRootMotion = false;
            var pose = BattleHeroPose.ToPose(hero.SpawnPosition, hero.SpawnDirection);
            _root.SetLocalPositionAndRotation(pose.position, pose.rotation);
            if (shadow != null)
            {
                AddShadow(_root, quad, shadow);
            }
            _teamRing = Ring(_root, teamRing, .59f, .055f);
            if (localRing != null)
            {
                _highlight = Ring(_root, localRing, .73f, .08f).transform;
            }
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

        internal void MoveHighlightTo(BattleHeroView target)
        {
            _highlight.SetParent(target._root, false);
            target._highlight = _highlight;
            _highlight = null;
        }

        internal void ShowRelease(float pulse)
        {
            float width = .055f + .065f * pulse;
            if (_teamRing.widthMultiplier != width) _teamRing.widthMultiplier = width;
        }

        private static LineRenderer Ring(Transform parent, Material material, float radius, float width)
        {
            var ring = new GameObject("Indicator").AddComponent<LineRenderer>();
            ring.transform.SetParent(parent, false);
            ring.sharedMaterial = material;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.generateLightingData = true;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.widthMultiplier = width;
            ring.positionCount = 40;
            for (int i = 0; i < ring.positionCount; ++i)
            {
                float angle = 2 * Mathf.PI * i / ring.positionCount;
                ring.SetPosition(i, new Vector3(radius * Mathf.Cos(angle), .045f, radius * Mathf.Sin(angle)));
            }
            return ring;
        }

        /// <summary>联机每次显示只推进一次转角。回放直接使用采样朝向，倒拖时不依赖上一画面。</summary>
        internal void ApplyPose(Pose pose, float? maxTurnDegrees, float collisionRadius)
        {
            float scale = collisionRadius / _baseRadius;
            if (Scale != scale) _root.localScale = Vector3.one * scale;
            var rotation = maxTurnDegrees.HasValue
                ? Quaternion.RotateTowards(_root.localRotation, pose.rotation, maxTurnDegrees.Value)
                : pose.rotation;
            _root.SetLocalPositionAndRotation(pose.position, rotation);
        }
    }
}
