using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DE.Client.Entities
{
    /// <summary>只负责模型异步加载、实例替换和资源释放；不依赖空间、切图或坐标组件。</summary>
    public sealed class ClientModelComponent : ClientEntityComponent
    {
        private AssetLoadHandle _modelAsset;

        public GameObject Root { get; private set; }
        /// <summary>最新一次加载请求的句柄，可能尚未生成模型。</summary>
        public AssetLoadHandle LoadHandle { get; private set; }
        /// <summary>当前已实例化并挂接的模型所持有的资源句柄。</summary>
        public AssetLoadHandle ModelHandle => _modelAsset;
        /// <summary>当前有已实例化并挂接到实体 Root 的模型；新请求加载期间继续保留旧模型的可用状态。</summary>
        public bool IsLoaded => Root != null;
        public override bool ParticipatesInPropertyTree => false;

        /// <summary>发起模型加载并返回组件持有的句柄；调用方通过 RegisterCompleted 订阅结果，不负责释放已加载模型的句柄。</summary>
        public AssetLoadHandle LoadAsync(string prefabPath)
        {
            if (OwnerEntity == null || !OwnerEntity.IsInitialized || OwnerEntity.Root == null)
            {
                DELogger.Error(nameof(ClientModelComponent), $"Cannot load model '{prefabPath}': entity is not initialized or has no Root.");
                return null;
            }
            var handle = AssetManager.Instance.LoadAssetAsync<GameObject>(prefabPath);
            var previous = LoadHandle;
            LoadHandle = handle;
            if (!ReferenceEquals(previous, _modelAsset))
            {
                previous?.Release();
            }
            // 内部替换先于调用方回调；句柄已经完成时也按相同顺序处理。
            handle.RegisterCompleted(_OnLoadCompleted);
            return handle;
        }

        private void _OnLoadCompleted(AssetLoadHandle handle)
        {
            // 被后续请求替换或已随实体清理的句柄不再应用。
            if (!ReferenceEquals(LoadHandle, handle))
            {
                return;
            }
            if (!handle.IsSuccess)
            {
                DELogger.Error(nameof(ClientModelComponent), $"Failed to load model '{handle.AssetPath}': {handle.Error}");
                return;
            }
            // 模型根节点默认启用，Prefab 保留自身的初始状态。
            var root = new GameObject("Model");
            root.transform.SetParent(OwnerEntity.Root.transform, false);
            Object.Instantiate(handle.GetAsset<GameObject>(), root.transform, false);
            // Prefab Awake 可以同步触发下一次加载或实体清理。
            if (!ReferenceEquals(LoadHandle, handle))
            {
                Object.Destroy(root);
                return;
            }
            var previousRoot = Root;
            var previousAsset = _modelAsset;
            Root = root;
            _modelAsset = handle;
            _DestroyModel(previousRoot, previousAsset);
        }

        /// <summary>取消尚未完成的请求，销毁当前模型并释放组件持有的资源；重复调用无效。</summary>
        public void Release()
        {
            var handle = LoadHandle;
            var asset = _modelAsset;
            var root = Root;
            LoadHandle = null;
            _modelAsset = null;
            Root = null;
            if (!ReferenceEquals(handle, asset))
            {
                handle?.Release();
            }
            _DestroyModel(root, asset);
        }

        private static void _DestroyModel(GameObject root, AssetLoadHandle asset)
        {
            if (root != null)
            {
                root.SetActive(false);
                Object.Destroy(root);
            }
            asset?.Release();
        }

        /// <summary>先使异步回调失效，再销毁模型并释放全部句柄。</summary>
        protected override void PreUnInitialize()
        {
            Release();
            base.PreUnInitialize();
        }
    }
}
