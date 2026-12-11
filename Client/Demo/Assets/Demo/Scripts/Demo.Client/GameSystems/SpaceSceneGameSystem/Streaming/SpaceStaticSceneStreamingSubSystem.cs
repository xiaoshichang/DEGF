using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.Core;
using DE.Client.Entities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Demo.Client.GameSystems.SpaceScene
{
    /// <summary>空间静态场景的流式加载子模块；当前策略为整张 Prefab 加载，独立管理各空间的场景资源。</summary>
    public sealed class SpaceStaticSceneStreamingSubSystem : GameSubsystem
    {
        private sealed class SceneLoad
        {
            public ClientSpaceEntity Space;
            public Func<bool> IsCurrent;
            public AssetLoadHandle Asset;
            public GameObject Root;
            public bool Started;
            public bool Ready;
        }

        private readonly Dictionary<ClientSpaceEntity, SceneLoad> _scenes = new Dictionary<ClientSpaceEntity, SceneLoad>();
        private bool _disposed;

        public SpaceSceneGameSystem Owner => (SpaceSceneGameSystem)GameSystem;

        /// <summary>挂载到空间场景系统后，准备静态场景加载状态。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _disposed = false;
        }

        /// <summary>准备阶段只请求静态场景资源，不实例化；后续可在本模块替换为分块流式策略。</summary>
        public void Prepare(ClientSpaceEntity space, string prefabPath, Func<bool> isCurrent)
        {
            if (_disposed || !space.IsInitialized || !isCurrent() || _scenes.ContainsKey(space))
            {
                return;
            }
            var scene = new SceneLoad { Space = space, IsCurrent = isCurrent, Root = new GameObject("StaticScene") };
            scene.Root.SetActive(false);
            _scenes.Add(space, scene);
            scene.Root.transform.SetParent(space.Root.transform, false);
            if (!CanUse(scene))
            {
                return;
            }
            scene.Asset = AssetManager.Instance.LoadAssetAsync<GameObject>(prefabPath);
        }

        private bool CanUse(SceneLoad scene)
        {
            return !_disposed && scene.Space.IsInitialized && scene.Root != null && scene.IsCurrent()
                && _scenes.TryGetValue(scene.Space, out var current) && ReferenceEquals(current, scene);
        }

        /// <summary>依赖满足后，将已请求的整个 Prefab 实例化到空间根节点下，先保持隐藏。</summary>
        public void Load(ClientSpaceEntity space, Action onFailed)
        {
            if (!_scenes.TryGetValue(space, out var scene))
            {
                throw new InvalidOperationException("The static scene must be prepared before loading.");
            }
            if (!CanUse(scene) || scene.Started)
            {
                return;
            }
            scene.Started = true;
            scene.Asset.RegisterCompleted(handle =>
            {
                if (!CanUse(scene))
                {
                    return;
                }
                if (!handle.IsSuccess)
                {
                    DELogger.Error(nameof(SpaceStaticSceneStreamingSubSystem), "Static scene asset failed to load: " + handle.Error);
                    onFailed();
                    return;
                }
                try
                {
                    var map = Object.Instantiate(handle.GetAsset<GameObject>(), scene.Root.transform, false);
                    if (!CanUse(scene))
                    {
                        Object.Destroy(map);
                        return;
                    }
                    scene.Ready = true;
                }
                catch (Exception exception)
                {
                    DELogger.Error(nameof(SpaceStaticSceneStreamingSubSystem), "Static scene creation failed: " + exception);
                    onFailed();
                }
            });
        }

        public bool IsReady(ClientSpaceEntity space)
        {
            return _scenes.TryGetValue(space, out var scene) && CanUse(scene) && scene.Ready;
        }

        public bool Show(ClientSpaceEntity space)
        {
            if (!_scenes.TryGetValue(space, out var scene) || !CanUse(scene) || !scene.Ready)
            {
                return false;
            }
            scene.Root.SetActive(true);
            return CanUse(scene);
        }

        public void Release(ClientSpaceEntity space)
        {
            if (_scenes.TryGetValue(space, out var scene))
            {
                _scenes.Remove(space);
                ReleaseScene(scene);
            }
        }

        private static void ReleaseScene(SceneLoad scene)
        {
            if (scene.Root != null)
            {
                scene.Root.SetActive(false);
                Object.Destroy(scene.Root);
            }
            scene.Asset?.Release();
        }

        public void Clear()
        {
            var scenes = new List<SceneLoad>(_scenes.Values);
            _scenes.Clear();
            foreach (var scene in scenes)
            {
                ReleaseScene(scene);
            }
        }

        /// <summary>停止后续请求并释放全部场景实例与句柄。</summary>
        public override void UnInitialize()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Clear();
            base.UnInitialize();
        }
    }
}
