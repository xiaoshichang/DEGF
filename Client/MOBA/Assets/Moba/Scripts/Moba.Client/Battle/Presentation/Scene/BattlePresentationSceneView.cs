using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Asset;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Moba.Client
{
    /// <summary>本局的地图根节点和资源句柄。挂在根节点下的对象随场景一起释放。</summary>
    internal sealed class BattlePresentationSceneView
    {
        internal const string MapFolder = "Moba/Asb/Map/";
        private readonly List<AssetLoadHandle> _handles = new();
        private GameObject _root;

        internal Transform Root => _root.transform;

        internal void Init()
        {
            _root = Object.Instantiate(Load<GameObject>(MapFolder + "Lane.prefab"));
        }

        internal T Load<T>(string path) where T : Object
        {
            var handle = AssetModule.Instance.LoadAssetAsync<T>(path);
            _handles.Add(handle);
            var asset = handle.WaitForCompletion<T>();
            if (asset == null)
            {
                throw new InvalidOperationException($"Cannot load {path}. {handle.Error}");
            }
            return asset;
        }

        internal void UnInit()
        {
            if (_root != null)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            foreach (var handle in _handles)
            {
                handle.Release();
            }
            _handles.Clear();
        }
    }
}
