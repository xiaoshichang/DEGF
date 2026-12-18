using System;
using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>本人读取相邻预测状态，代理读取相邻权威帧。独立的本地绑定按本地逻辑步插值。</summary>
    public sealed class BattlePresentation
    {
        private sealed class Binding
        {
            public readonly Func<Pose> ReadPose;
            public Pose Previous;
            public Pose Current;

            public Binding(Func<Pose> readPose)
            {
                ReadPose = readPose;
                Previous = Current = readPose();
            }
        }

        private Dictionary<Transform, Binding> _bindings;
        private BattleSceneView _scene;
        internal BattleSceneView Scene => _scene;
        private BattleNavigationSystem _navigation;
        internal BattleRenderCorrection Correction { get; } = new BattleRenderCorrection();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private BattleMovementTrace _trace;
#endif

        internal BattlePresentation()
        {
        }

        /// <summary>本人和远端英雄模型的最大转速（度/秒）。仅影响显示，不延迟逻辑转向和移动。</summary>
        public float TurnSpeedDegreesPerSecond { get; set; } = 1440f;

        /// <summary>为本局建立独立的视图绑定集合。</summary>
        internal void Init(ClientBattle owner)
        {
            _bindings = new Dictionary<Transform, Binding>();
            if (owner.Players.TryGetLocalEntityId(out var localId))
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _trace = owner.MovementTrace;
#endif
                _navigation = owner.Battle.GetSystem<BattleNavigationSystem>();
                _scene = new BattleSceneView();
                _scene.Init(owner, localId);
            }
        }

        /// <summary>绑定本地对象。联机英雄由场景按席位单独更新。</summary>
        public void Bind(Transform target, Func<Pose> readPose)
        {
            if (_bindings == null)
            {
                throw new InvalidOperationException("Battle presentation is not initialized.");
            }
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }
            _bindings.Add(target, new Binding(readPose ?? throw new ArgumentNullException(nameof(readPose))));
        }

        /// <summary>在释放表现对象或对应逻辑对象之前解除绑定。</summary>
        public void Unbind(Transform target)
        {
            _bindings?.Remove(target);
        }

        /// <summary>每个逻辑步结束后只保存相邻两个姿态，补帧期间不更新场景。</summary>
        internal void CaptureLocalBindings()
        {
            foreach (var binding in _bindings.Values)
            {
                binding.Previous = binding.Current;
                binding.Current = binding.ReadPose();
            }
        }

        /// <summary>用同一插值进度采样校正前后的路径。正常移动和已有的显示偏移均不参与差值计算。</summary>
        internal void OnPredictionCorrected(in BattleHeroState oldPrevious, in BattleHeroState oldCurrent, ClientBattlePrediction prediction, float alpha)
        {
            if (_scene == null)
            {
                return;
            }
            var before = SamplePosition(oldPrevious, oldCurrent, alpha);
            var after = SamplePosition(prediction.PreviousState, prediction.CurrentState, alpha);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            // 关闭平滑进行对照时仍记录校正前后的同一时刻。
            _trace.RecordCorrection(Vector3.Distance(before, after));
#endif
            if (Correction.Enabled)
            {
                Correction.AddCorrection(before, after, prediction.CurrentState.CollisionRadius, _navigation);
            }
        }

        private Vector3 SamplePosition(in BattleHeroState from, in BattleHeroState to, float alpha)
        {
            return alpha >= 1 ? BattleHeroPose.ToWorld(to.Position) : BattleHeroPose.Sample(from, to, alpha, _navigation, out _).position;
        }

        /// <summary>每个渲染帧仅写入表现对象，插值结果不回写逻辑状态。</summary>
        internal void Render(ClientBattleTimeline timeline, ClientBattleFrameStateSync sync, ClientBattlePrediction prediction, float localAlpha)
        {
            foreach (var pair in _bindings)
            {
                var previous = pair.Value.Previous;
                var current = pair.Value.Current;
                pair.Key.SetLocalPositionAndRotation(
                    Vector3.Lerp(previous.position, current.position, localAlpha),
                    Quaternion.Slerp(previous.rotation, current.rotation, localAlpha));
            }
            if (_scene == null)
            {
                return;
            }

            ulong id = timeline.RenderFrameID;
            if (sync.TryGetFrame(id, out var from))
            {
                // 整数帧也按相邻位置判断是否在走。首份全量或播放耗尽时保持末端姿态。
                var to = from;
                float alpha = 0;
                if (sync.TryGetFrame(id + 1, out var next))
                {
                    to = next;
                    alpha = (float)timeline.RenderAlpha;
                }
                float maxTurnDegrees = Mathf.Max(0f, TurnSpeedDegreesPerSecond) * Time.unscaledDeltaTime;
                for (int i = 0; i < from.Heroes.Length; i++)
                {
                    bool local = prediction.IsActive && i == prediction.LocalSlot;
                    var pose = local
                        ? BattleHeroPose.Sample(prediction.PreviousState, prediction.CurrentState, localAlpha, _navigation, out bool moving)
                        : BattleHeroPose.Sample(from.Heroes[i], to.Heroes[i], alpha, _navigation, out moving);
                    if (local && Correction.Enabled)
                    {
                        pose.position = Correction.Apply(pose.position, prediction.CurrentState, _navigation);
                    }
                    _scene.ApplyPose(i, pose, moving, maxTurnDegrees);
                }
            }
            _scene.Render();
        }

        /// <summary>解除视图绑定，清理场景与采样回调。</summary>
        internal void UnInit()
        {
            Correction.Reset();
            _scene?.UnInit();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _trace = null;
#endif
            _scene = null;
            _navigation = null;
            _bindings = null;
        }
    }
}
