using System.Collections.Generic;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>一个战斗实体对应一个场景根节点。模型和挂点随本局场景释放。</summary>
    internal abstract class BattlePresentationEntityView
    {
        private readonly Dictionary<string, Transform> _sockets = new();

        internal BattleEntityId EntityId { get; }
        internal Transform Root { get; }
        protected GameObject Model { get; }
        internal BattlePresentationPose Pose { get; }

        protected BattlePresentationEntityView(Transform parent, BattleEntityId id, string name, GameObject prefab, Pose spawn,
            BattleNavigationSystem navigation)
        {
            EntityId = id;
            Root = new GameObject($"{name} {id.Value}").transform;
            Root.SetParent(parent, false);
            Pose = new BattlePresentationPose(Root, navigation, spawn);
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
    }
}
