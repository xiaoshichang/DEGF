using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个席位一个实例。只有这里写入英雄根节点和模型动画。</summary>
    internal sealed class BattleHeroView
    {
        private static readonly int Speed = Animator.StringToHash("Speed");
        private readonly Transform _root;
        private readonly Animator _model;
        private double _runUntil;

        internal Sprite Icon { get; }
        internal Vector3 Position => _root.position;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 Forward => _root.forward;
#endif

        internal BattleHeroView(Transform parent, in HeroInitData hero, GameObject prefab, Sprite icon,
            Material teamRing, Material localRing, Mesh quad, Material shadow)
        {
            Icon = icon;
            _root = new GameObject($"Hero {hero.EntityId.Value}").transform;
            _root.SetParent(parent, false);
            var model = Object.Instantiate(prefab, _root, false);
            model.transform.localScale *= 1.12f;
            _model = model.GetComponent<Animator>();
            _model.applyRootMotion = false;
            var pose = BattleHeroPose.ToPose(hero.SpawnPosition, hero.SpawnDirection);
            _root.SetLocalPositionAndRotation(pose.position, pose.rotation);
            if (shadow != null)
            {
                AddShadow(_root, quad, shadow);
            }
            Ring(_root, teamRing, .59f, .055f);
            if (localRing != null)
            {
                Ring(_root, localRing, .73f, .08f);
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

        private static void Ring(Transform parent, Material material, float radius, float width)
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
        }

        /// <summary>从上次显示的朝向转向采样目标，每个渲染帧仅推进一次，预测重放不消耗转角。</summary>
        internal void ApplyPose(Pose pose, bool? moving, float maxTurnDegrees)
        {
            var rotation = Quaternion.RotateTowards(_root.localRotation, pose.rotation, maxTurnDegrees);
            _root.SetLocalPositionAndRotation(pose.position, rotation);
            // 只在缺少远端样本时短暂延续跑步。已知的松手、顶墙和卡角立即切回待机。
            double now = Time.unscaledTimeAsDouble;
            if (moving.HasValue)
            {
                _runUntil = moving.Value ? now + 1.0 / BattleInstance.FrameRate : 0;
            }
            _model.SetFloat(Speed, now < _runUntil ? 1 : 0);
        }
    }
}
