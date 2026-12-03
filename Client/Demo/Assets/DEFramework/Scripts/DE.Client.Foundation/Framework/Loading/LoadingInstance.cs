using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Asset;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    public enum LoadingState
    {
        Created,
        Running,
        Completed,
        Interrupted,
    }

    /// <summary>一次主线程异步加载；独立持有资源与表现，中断后所有完成回调失效。</summary>
    public sealed class LoadingInstance : IDisposable
    {
        private readonly Func<bool> _isCurrent;
        private readonly List<AssetLoadHandle> _assets = new List<AssetLoadHandle>();
        private bool _disposed;

        public LoadingInstance(string name, Func<bool> isCurrent, Transform parent = null)
        {
            _isCurrent = isCurrent ?? throw new ArgumentNullException(nameof(isCurrent));
            Root = new GameObject(name);
            Root.SetActive(false);
            Root.transform.SetParent(parent, false);
        }

        public GameObject Root { get; }
        public LoadingState State { get; private set; }
        public bool IsCurrent => !_disposed && _isCurrent();
        public float Progress
        {
            get
            {
                if (State == LoadingState.Completed)
                {
                    return 1.0f;
                }
                float total = 0.0f;
                foreach (var handle in _assets)
                {
                    total += handle.Progress;
                }
                return _assets.Count == 0 ? 0.0f : total / _assets.Count;
            }
        }

        public void Start(Action<LoadingInstance> load)
        {
            if (State != LoadingState.Created || !IsCurrent)
            {
                return;
            }
            State = LoadingState.Running;
            load(this);
        }

        public void LoadAssetAsync<T>(string path, Action<T> onLoaded) where T : UnityEngine.Object
        {
            if (State != LoadingState.Running || !IsCurrent)
            {
                return;
            }
            var handle = AssetManager.Instance.LoadAssetAsync<T>(path);
            _assets.Add(handle);
            handle.RegisterCompleted(completed =>
            {
                if (State != LoadingState.Running || !IsCurrent)
                {
                    return;
                }
                if (!completed.IsSuccess)
                {
                    throw new InvalidOperationException("Space asset must load successfully: " + completed.Error);
                }
                onLoaded(completed.GetAsset<T>());
            });
        }

        public GameObject InstantiatePrefab(GameObject prefab)
        {
            if (State != LoadingState.Running || !IsCurrent)
            {
                return null;
            }
            return UnityEngine.Object.Instantiate(prefab, Root.transform, false);
        }

        /// <summary>准备完成后激活本实例的表现；不会修改任何逻辑实体或空间引用。</summary>
        public bool Complete()
        {
            if (State != LoadingState.Running || !IsCurrent)
            {
                return false;
            }
            foreach (var handle in _assets)
            {
                if (!handle.IsSuccess)
                {
                    throw new InvalidOperationException("Complete requires all requested assets to be loaded.");
                }
            }
            State = LoadingState.Completed;
            Root.SetActive(true);
            return IsCurrent;
        }

        public void Interrupt()
        {
            if (State == LoadingState.Created || State == LoadingState.Running)
            {
                State = LoadingState.Interrupted;
                Dispose();
            }
        }

        /// <summary>由 GameplaySystem 释放已完成或中断的表现资源；不可取消的 IO 不再通知业务。</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            if (State == LoadingState.Created || State == LoadingState.Running)
            {
                State = LoadingState.Interrupted;
            }
            if (Root != null)
            {
                Root.SetActive(false);
                UnityEngine.Object.Destroy(Root);
            }
            foreach (var handle in _assets)
            {
                handle.Release();
            }
            _assets.Clear();
        }
    }
}
