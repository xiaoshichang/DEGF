using System;
using System.Collections.Generic;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>独立本地对象按相邻逻辑步插值，不参与联机英雄的快照播放或预测重放。</summary>
    internal sealed class BattlePoseBindings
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

        private readonly Dictionary<Transform, Binding> _bindings = new();

        internal void Bind(Transform target, Func<Pose> readPose)
        {
            if (target == null)
            {
                throw new ArgumentNullException(nameof(target));
            }
            _bindings.Add(target, new Binding(readPose ?? throw new ArgumentNullException(nameof(readPose))));
        }

        internal void Unbind(Transform target) => _bindings.Remove(target);

        /// <summary>每个逻辑步结束后只保存相邻两个姿态，补帧期间不更新场景。</summary>
        internal void Capture()
        {
            foreach (var binding in _bindings.Values)
            {
                binding.Previous = binding.Current;
                binding.Current = binding.ReadPose();
            }
        }

        internal void Render(float alpha)
        {
            foreach (var pair in _bindings)
            {
                var previous = pair.Value.Previous;
                var current = pair.Value.Current;
                pair.Key.SetLocalPositionAndRotation(
                    Vector3.Lerp(previous.position, current.position, alpha),
                    Quaternion.Slerp(previous.rotation, current.rotation, alpha));
            }
        }
    }
}
