using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moba.Client
{
    public enum CueAnchor { Origin, Caster, Owner, CastPoint, Target }
    public enum GameplayCueEvent { OnActive, WhileActive, Executed, Removed }
    public enum CueInstancingPolicy { PerInstance = 0, PerOwner = 1 }
    public enum CueActionType { PlayEffect, PlaySound, CameraShake, PlayAnimation, SetMaterialProperty, CustomAction }

    [Serializable]
    public sealed class CueAction
    {
        public CueActionType Type;
        public CueAnchor Anchor;
        [Tooltip("相对挂点路径或骨骼名。留空使用根节点。")] public string Socket;
        [Tooltip("秒。负数从阶段结束时刻倒推，仅适用于有结束时刻的 WhileActive。")] public float Start;
        [Tooltip("秒。WhileActive 可用 0 跟随宿主，其他回调必须填写正值。")] public float Duration;
        [Min(.01f)] public float Speed = 1;

        public GameObject Prefab;
        [Tooltip("敌方施法时替换 Prefab，留空共用。")] public GameObject EnemyPrefab;
        public Vector3 Offset;
        public Vector3 Rotation;
        public Vector3 Scale = Vector3.one;
        public bool AlignRotation;
        [Tooltip("按技能的 shape.radius 缩放水平尺寸。")] public bool ScaleByRadius;

        public AudioClip Sound;
        [Range(0, 1)] public float Volume = 1;
        [Range(0, 1)] public float SpatialBlend;
        public bool Loop;
        [Tooltip("世界坐标位移振幅，单位为米。仅所选英雄是当前镜头观察者时生效。")] public Vector3 Amplitude;
        [Min(.01f)] public float Frequency;
        public AnimationClip Clip;
        [Tooltip("在所选英雄或挂点的 Renderer 上临时覆盖 Shader 的浮点属性。")] public string Property;
        public float Value;

        public bool UsesPrefab => Type is CueActionType.PlayEffect or CueActionType.CustomAction;

        internal string Validate(GameplayCueEvent phase)
        {
            if (Type < CueActionType.PlayEffect || Type > CueActionType.CustomAction ||
                Anchor < CueAnchor.Origin || Anchor > CueAnchor.Target)
            {
                return "动作类型或挂点无效";
            }
            if (!float.IsFinite(Start) || !float.IsFinite(Duration) || !float.IsFinite(Speed) ||
                Duration < 0 || Speed <= 0 || !float.IsFinite(Start + Duration))
            {
                return "时间或速度无效";
            }
            if (phase != GameplayCueEvent.WhileActive && (Start < 0 || Duration <= 0))
            {
                return "瞬时回调需要 Start >= 0 且 Duration > 0";
            }
            if (UsesPrefab)
            {
                if (!Prefab)
                {
                    return "缺少 Prefab";
                }
                if (!(Scale.x > 0 && Scale.y > 0 && Scale.z > 0))
                {
                    return "缩放必须为正数";
                }
                if (Type == CueActionType.CustomAction && (!Prefab.GetComponent<CustomCueAction>() ||
                    EnemyPrefab && !EnemyPrefab.GetComponent<CustomCueAction>()))
                {
                    return "自定义 Prefab 根节点需要 CustomCueAction";
                }
            }
            else if (Type == CueActionType.PlaySound)
            {
                if (!Sound || Sound.length <= 0 || !(Volume >= 0 && Volume <= 1 && SpatialBlend >= 0 && SpatialBlend <= 1))
                {
                    return "音频或音量无效";
                }
            }
            else
            {
                if (Anchor is not (CueAnchor.Caster or CueAnchor.Owner or CueAnchor.Target))
                {
                    return "需要选择英雄挂点";
                }
                if (Type == CueActionType.CameraShake && (Duration <= 0 || Amplitude == Vector3.zero || Frequency <= 0))
                {
                    return "震屏需要设置正时长、非零振幅和正频率";
                }
                if (Type == CueActionType.PlayAnimation && (!Clip || Clip.legacy || Clip.length <= 0))
                {
                    return "请选择非 Legacy 动画片段";
                }
                if (Type == CueActionType.SetMaterialProperty && (string.IsNullOrWhiteSpace(Property) || !float.IsFinite(Value)))
                {
                    return "请填写有效的 Shader 属性名及浮点值";
                }
            }
            return null;
        }
    }

    [Serializable]
    public sealed class GameplayCueConfig
    {
        public string Id;
        [Tooltip("CreateBuff.active 的持续表现。PerInstance 按 Buff 独立播放，PerOwner 由同一持有者的同一 Cue 共享。")]
        public CueInstancingPolicy InstancingPolicy;
        public CueAction[] OnActive = Array.Empty<CueAction>();
        public CueAction[] WhileActive = Array.Empty<CueAction>();
        public CueAction[] Executed = Array.Empty<CueAction>();
        public CueAction[] Removed = Array.Empty<CueAction>();

        public CueAction[] Actions(GameplayCueEvent phase) => phase switch
        {
            GameplayCueEvent.OnActive => OnActive,
            GameplayCueEvent.WhileActive => WhileActive,
            GameplayCueEvent.Executed => Executed,
            GameplayCueEvent.Removed => Removed,
            _ => throw new ArgumentOutOfRangeException(nameof(phase))
        };

        public bool HasLifecycle => OnActive.Length + WhileActive.Length + Removed.Length > 0;
    }

    public sealed class PresentationCueCatalog : ScriptableObject
    {
        public const string AssetPath = "Moba/Asb/SkillArt/Cues/PresentationCues.asset";
        public GameplayCueConfig[] Cues = Array.Empty<GameplayCueConfig>();

        public string Validate()
        {
            var ids = new HashSet<string>();
            foreach (var cue in Cues)
            {
                if (string.IsNullOrWhiteSpace(cue.Id) || !ids.Add(cue.Id))
                {
                    return $"Cue ID 为空或重复：{cue.Id}";
                }
                if (cue.InstancingPolicy is not (CueInstancingPolicy.PerInstance or CueInstancingPolicy.PerOwner))
                {
                    return $"{cue.Id} 的实例策略无效。";
                }
                if (!cue.HasLifecycle && cue.Executed.Length == 0)
                {
                    return $"{cue.Id} 缺少动作。";
                }
                foreach (GameplayCueEvent phase in Enum.GetValues(typeof(GameplayCueEvent)))
                {
                    var actions = cue.Actions(phase);
                    for (int i = 0; i < actions.Length; ++i)
                    {
                        if (actions[i].Validate(phase) is string error)
                        {
                            return $"{cue.Id} {phase} #{i + 1} {error}。";
                        }
                    }
                }
            }
            return null;
        }
    }
}
