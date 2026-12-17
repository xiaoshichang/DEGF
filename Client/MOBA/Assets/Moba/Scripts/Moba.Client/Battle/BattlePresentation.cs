using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>单局的表现绑定。只读采样函数由表现层提供，局内模拟无需引用 Unity 或局外实体。</summary>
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

        internal BattlePresentation()
        {
        }

        /// <summary>为本局建立独立的视图绑定集合。</summary>
        internal void Init(ClientBattle owner)
        {
            _bindings = new Dictionary<Transform, Binding>();
            if (owner.Players.TryGetLocalEntityId(out var localId))
            {
                _scene = new BattleSceneView();
                _scene.Init(owner, localId);
            }
        }

        /// <summary>以当前逻辑姿态初始化两个端点。采样函数只返回局内状态对应的局部姿态，不修改对局或绑定。</summary>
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
        internal void CaptureFrame()
        {
            foreach (var binding in _bindings.Values)
            {
                binding.Previous = binding.Current;
                binding.Current = binding.ReadPose();
            }
        }

        /// <summary>每个渲染帧仅写入表现对象，插值结果不回写逻辑状态。</summary>
        internal void Interpolate(float alpha)
        {
            foreach (var pair in _bindings)
            {
                var previous = pair.Value.Previous;
                var current = pair.Value.Current;
                pair.Key.SetLocalPositionAndRotation(
                    Vector3.Lerp(previous.position, current.position, alpha),
                    Quaternion.Slerp(previous.rotation, current.rotation, alpha));
            }
            _scene?.Render();
        }

        /// <summary>解除视图绑定，清理场景与采样回调。</summary>
        internal void UnInit()
        {
            _scene?.UnInit();
            _scene = null;
            _bindings = null;
        }
    }
}
