using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using UnityEngine;

namespace Assets.Scripts.DE.Client.UI
{
    public partial class UIManager
    {
        private sealed class LoadingViewInstance
        {
            public GameObject Node;
            public AssetLoadHandle AssetHandle;
        }

        private readonly Dictionary<ILoadingView, LoadingViewInstance> _LoadingInstances = new Dictionary<ILoadingView, LoadingViewInstance>();

        /// <summary>同步创建独立的 Loading 实例，失败时释放创建资源并返回 null；不修改玩家输入许可。</summary>
        public ILoadingView ShowLoading(LoadingRequest request)
        {
            if (string.IsNullOrWhiteSpace(request.ResourcePath))
            {
                DELogger.Error(nameof(UIManager), "Loading resource path is required.");
                return null;
            }
            if (_LoadingLayerNode == null || AssetManager.Instance == null)
            {
                DELogger.Error(nameof(UIManager), "Loading requires initialized UIManager and AssetManager.");
                return null;
            }

            AssetLoadHandle handle = null;
            GameObject node = null;
            ILoadingView view = null;
            try
            {
                handle = AssetManager.Instance.LoadAssetAsync<GameObject>(request.ResourcePath);
                handle.WaitForCompletion();
                if (!handle.IsSuccess)
                {
                    throw new InvalidOperationException("Loading prefab load failed: " + handle.Error);
                }

                node = UnityEngine.Object.Instantiate(handle.GetAsset<GameObject>(), _LoadingLayerNode.transform, false);
                node.SetActive(false);
                var rectTransform = node.GetComponent<RectTransform>();
                if (rectTransform == null)
                {
                    throw new InvalidOperationException("Loading prefab root must have a RectTransform: " + request.ResourcePath);
                }
                _StretchToFullScreen(rectTransform);

                foreach (var component in node.GetComponents<MonoBehaviour>())
                {
                    if (!(component is ILoadingView candidate))
                    {
                        continue;
                    }
                    if (view != null)
                    {
                        throw new InvalidOperationException("Loading prefab root must have exactly one ILoadingView: " + request.ResourcePath);
                    }
                    view = candidate;
                }
                if (view == null)
                {
                    throw new InvalidOperationException("Loading prefab root must implement ILoadingView: " + request.ResourcePath);
                }

                _LoadingInstances.Add(view, new LoadingViewInstance { Node = node, AssetHandle = handle });
                view.Show(request.Args);
                return view;
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(UIManager), "ShowLoading failed: " + exception);
                if (view != null)
                {
                    _LoadingInstances.Remove(view);
                }
                if (node != null)
                {
                    node.SetActive(false);
                    UnityEngine.Object.Destroy(node);
                }
                handle?.Release();
                return null;
            }
        }

        /// <summary>仅关闭指定实例；重复关闭或关闭其他 UIManager 的实例无效。</summary>
        public void CloseLoading(ILoadingView view)
        {
            if (view == null || !_LoadingInstances.TryGetValue(view, out var instance))
            {
                return;
            }
            _LoadingInstances.Remove(view);
            try
            {
                if (instance.Node != null)
                {
                    view.Hide();
                }
            }
            finally
            {
                if (instance.Node != null)
                {
                    instance.Node.SetActive(false);
                    UnityEngine.Object.Destroy(instance.Node);
                }
                instance.AssetHandle.Release();
            }
        }

        private void _UninitLoading()
        {
            // 先撤销创建入口，防止业务 Hide 回调在清理过程中重新打开视图。
            _LoadingLayerNode = null;
            foreach (var view in new List<ILoadingView>(_LoadingInstances.Keys))
            {
                CloseLoading(view);
            }
        }
    }
}
