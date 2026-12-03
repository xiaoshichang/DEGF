using System;
using Assets.Scripts.DE.Client.Asset;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DE.Client.Entities
{
    public enum ClientModelState
    {
        Unloaded,
        Prepared,
        Loading,
        Loaded,
    }

    /// <summary>实体本地模型组件，独立拥有模型请求、根节点和加载状态，不参与服务器属性协议。</summary>
    public sealed class ClientModelComponent : ClientEntityComponent
    {
        private sealed class ModelLoad
        {
            public ClientSpaceEntity Space;
            public string PrefabPath;
            public Func<bool> IsCurrent;
            public AssetLoadHandle Asset;
            public GameObject Root;
            public bool Ready;
            public bool Visible;
        }

        // 本人跨空间复用：新 IO 提前发起，旧模型由 DAG 清理后才实例化新模型。
        private ModelLoad _current;
        private ModelLoad _prepared;
        private ClientAvatarTransformComponent _transform;

        public GameObject Root => _current?.Root;
        public override bool ParticipatesInPropertyTree => false;
        public ClientModelState State => _prepared != null ? ClientModelState.Prepared
            : _current == null ? ClientModelState.Unloaded : _current.Ready ? ClientModelState.Loaded : ClientModelState.Loading;
        public float Progress => (_prepared ?? _current)?.Asset?.Progress ?? (_current?.Ready == true ? 1 : 0);

        /// <summary>准备本地字段；组件由非 Space 实体的 PreInitialize 装配。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            _current = null;
            _prepared = null;
            _transform = null;
        }

        /// <summary>全部组件构造完成后订阅本地坐标变化。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            _transform = (OwnerEntity as ClientAvatarEntity)?.TransformCmpt;
            if (_transform != null)
            {
                _transform.TransformChanged += SynchronizeTransform;
            }
        }

        /// <summary>停止所有模型回调并释放已加载和预加载资源。</summary>
        protected override void PreUnInitialize()
        {
            Release();
            base.PreUnInitialize();
        }

        /// <summary>解除坐标组件订阅，容忍部分初始化状态。</summary>
        protected override void UnInitialize()
        {
            if (_transform != null)
            {
                _transform.TransformChanged -= SynchronizeTransform;
            }
            base.UnInitialize();
        }

        /// <summary>清理本地组件引用，随后由组件入口解除实体挂载。</summary>
        protected override void PostUnInitialize()
        {
            _transform = null;
            base.PostUnInitialize();
        }

        private bool CanUse(ModelLoad model)
        {
            var entity = OwnerEntity;
            return model != null && (ReferenceEquals(_current, model) || ReferenceEquals(_prepared, model))
                && entity != null && entity.IsInitialized && entity.Root != null && model.Space.IsInitialized && model.IsCurrent()
                && model.Space.Entities.TryGetValue(entity.Guid, out var member) && ReferenceEquals(member, entity);
        }

        /// <summary>提前请求指定空间的模型，不实例化，也不销毁仍在旧空间显示的模型。</summary>
        public void Prepare(ClientSpaceEntity space, string prefabPath, Func<bool> isCurrent)
        {
            if (space == null || isCurrent == null)
            {
                throw new ArgumentNullException(space == null ? nameof(space) : nameof(isCurrent));
            }
            if (OwnerEntity == null || !OwnerEntity.IsInitialized || !space.IsInitialized || !isCurrent())
            {
                return;
            }
            if ((_current != null && ReferenceEquals(_current.Space, space))
                || (_prepared != null && ReferenceEquals(_prepared.Space, space)))
            {
                return;
            }
            var previous = _prepared;
            _prepared = null;
            DestroyModel(previous);
            var request = new ModelLoad { Space = space, PrefabPath = prefabPath, IsCurrent = isCurrent };
            _prepared = request;
            if (!CanUse(request))
            {
                _prepared = null;
                return;
            }
            if (prefabPath != null)
            {
                request.Asset = AssetManager.Instance.LoadAssetAsync<GameObject>(prefabPath);
            }
        }

        /// <summary>空间依赖满足后执行实例化；旧模型必须已由切图流程释放。</summary>
        public void Load(ClientSpaceEntity space)
        {
            var request = _prepared;
            if (request == null || !ReferenceEquals(request.Space, space) || !CanUse(request))
            {
                return;
            }
            if (_current != null)
            {
                throw new InvalidOperationException("Release the previous entity model before loading another space.");
            }
            _prepared = null;
            _current = request;
            if (request.PrefabPath == null)
            {
                request.Ready = true;
                return;
            }
            request.Root = new GameObject("Model");
            request.Root.SetActive(false);
            request.Root.transform.SetParent(OwnerEntity.Root.transform, false);
            if (!CanUse(request))
            {
                return;
            }
            request.Asset.RegisterCompleted(handle =>
            {
                if (!CanUse(request))
                {
                    return;
                }
                if (!handle.IsSuccess)
                {
                    throw new InvalidOperationException("Entity model asset must load successfully: " + handle.Error);
                }
                var model = Object.Instantiate(handle.GetAsset<GameObject>(), request.Root.transform, false);
                if (!CanUse(request))
                {
                    Object.Destroy(model);
                    return;
                }
                request.Ready = true;
                SynchronizeTransform();
                request.Root.SetActive(request.Visible);
            });
        }

        public bool IsReady(ClientSpaceEntity space)
        {
            return _current != null && ReferenceEquals(_current.Space, space) && _current.Ready && CanUse(_current)
                && (_current.PrefabPath == null || _current.Root != null);
        }

        /// <summary>记录显示意图；资源尚未完成时，在模型完成后显示。</summary>
        public bool Show(ClientSpaceEntity space)
        {
            var request = _current != null && ReferenceEquals(_current.Space, space) ? _current : _prepared;
            if (request == null || !ReferenceEquals(request.Space, space) || !CanUse(request))
            {
                return false;
            }
            request.Visible = true;
            if (request.Ready && request.Root != null)
            {
                request.Root.SetActive(true);
            }
            return IsReady(space);
        }

        /// <summary>由本地坐标变化和属性包应用入口同步坐标，旧代次模型不会跟随新空间坐标。</summary>
        public void SynchronizeTransform()
        {
            if (_transform == null || !CanUse(_current))
            {
                return;
            }
            var position = _transform.Position;
            var rotation = _transform.Rotation;
            OwnerEntity.Root.transform.localPosition = new Vector3(position.X, position.Y, position.Z);
            OwnerEntity.Root.transform.localRotation = new Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W);
        }

        /// <summary>按空间引用释放，旧 DAG 不得误清理本人已准备的新空间模型。</summary>
        public void Release(ClientSpaceEntity space)
        {
            var current = _current != null && ReferenceEquals(_current.Space, space) ? _current : null;
            var prepared = _prepared != null && ReferenceEquals(_prepared.Space, space) ? _prepared : null;
            if (current != null)
            {
                _current = null;
            }
            if (prepared != null)
            {
                _prepared = null;
            }
            DestroyModel(current);
            DestroyModel(prepared);
        }

        public void Release()
        {
            var current = _current;
            var prepared = _prepared;
            _current = null;
            _prepared = null;
            DestroyModel(current);
            DestroyModel(prepared);
        }

        private static void DestroyModel(ModelLoad model)
        {
            if (model == null)
            {
                return;
            }
            if (model.Root != null)
            {
                model.Root.SetActive(false);
                Object.Destroy(model.Root);
            }
            model.Asset?.Release();
        }
    }
}
