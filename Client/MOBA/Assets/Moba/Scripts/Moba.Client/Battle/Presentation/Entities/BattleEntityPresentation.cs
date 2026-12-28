using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个战斗实体对应一个场景根节点。模型和挂点随本局场景释放。</summary>
    internal abstract class BattleEntityPresentation
    {
        private readonly Dictionary<string, Transform> _sockets = new();

        internal BattleEntityId EntityId { get; }
        internal Transform Root { get; }
        protected GameObject Model { get; }
        internal Vector3 Position => Root.position;
        internal float Scale => Root.localScale.x;
        internal Vector3 Anchor(float height) => Position + Vector3.up * (height * Scale);

        protected BattleEntityPresentation(Transform parent, BattleEntityId id, string name, GameObject prefab, Pose spawn)
        {
            EntityId = id;
            Root = new GameObject($"{name} {id.Value}").transform;
            Root.SetParent(parent, false);
            Root.SetLocalPositionAndRotation(spawn.position, spawn.rotation);
            Model = Object.Instantiate(prefab, Root, false);
        }

        internal Transform Socket(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return Root;
            }
            if (_sockets.TryGetValue(path, out var socket))
            {
                return socket;
            }
            socket = Root.Find(path);
            if (socket == null)
            {
                foreach (var child in Root.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == path)
                    {
                        socket = child;
                        break;
                    }
                }
            }
            if (socket == null)
            {
                Debug.LogWarning($"Missing effect socket {path} on {Root.name}.");
            }
            return _sockets[path] = socket != null ? socket : Root;
        }

        /// <summary>联机每次显示只推进一次转角。回放直接使用采样朝向，倒拖时不依赖上一画面。</summary>
        protected void ApplyPose(Pose pose, float? maxTurnDegrees, float scale)
        {
            if (Scale != scale)
            {
                Root.localScale = Vector3.one * scale;
            }
            var rotation = maxTurnDegrees.HasValue
                ? Quaternion.RotateTowards(Root.localRotation, pose.rotation, maxTurnDegrees.Value)
                : pose.rotation;
            Root.SetLocalPositionAndRotation(pose.position, rotation);
        }
    }
}
