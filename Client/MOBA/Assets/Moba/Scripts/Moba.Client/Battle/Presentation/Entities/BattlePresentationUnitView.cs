using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>单位的阵营标记、碰撞半径缩放和权威血条。</summary>
    internal abstract class BattlePresentationUnitView : BattlePresentationEntityView
    {
        internal readonly List<(string kind, Sprite icon, int stacks)> StatusIcons = new();
        private readonly float _baseRadius;
        private readonly Vector3 _groundedPosition;

        private float _lift;

        internal void SetLift(float height)
        {
            if (height == _lift) return;
            _lift = height;
            Model.transform.localPosition = _groundedPosition + Vector3.up * height;
        }
        internal int TeamId { get; }
        internal BattleEntityAttributeValues Attributes { get; private set; }
        internal (float Health, float Universal, float Physical, float Magical) HealthBarEnds { get; private set; }

        protected BattlePresentationUnitView(Transform parent, BattleEntityId id, string name, GameObject prefab, Pose spawn,
            BattleNavigationSystem navigation, int teamId, in BattleEntityAttributeValues attributes, Material teamRing)
            : base(parent, id, name, prefab, spawn, navigation)
        {
            _groundedPosition = Model.transform.localPosition;
            TeamId = teamId;
            _baseRadius = attributes.CollisionRadius.ToFloat();
            SampleVitals(attributes, 0, 0, 0);
            Ring(teamRing, .59f, .055f);
        }

        protected void SampleVitals(in BattleEntityAttributeValues attributes, int universalShield, int physicalShield, int magicalShield)
        {
            Attributes = attributes;
            // 同一标尺下按累计值计算各段右端点，满血加盾也能完整显示。
            long universal = (long)attributes.Health + universalShield;
            long physical = universal + physicalShield;
            long magical = physical + magicalShield;
            float scale = Mathf.Max(attributes.MaxHealth, magical);
            HealthBarEnds = (attributes.Health / scale, universal / scale, physical / scale, magical / scale);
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

        protected float ModelScale => Attributes.CollisionRadius.ToFloat() / _baseRadius;

        protected LineRenderer Ring(Material material, float radius, float width)
        {
            var ring = new GameObject("Indicator").AddComponent<LineRenderer>();
            ring.transform.SetParent(Root, false);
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
    }
}
