using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;

namespace Demo.Client.GameplaySystems.Camera
{
    /// <summary>通用镜头模式栈；只有栈顶消费输入，CameraModule 负责最终混合输出。</summary>
    public sealed class CameraSystem : GameplaySystem
    {
        private readonly Stack<CameraStackItem> _stack = new Stack<CameraStackItem>();
        private readonly List<CameraStackItem> _retiring = new List<CameraStackItem>();

        internal CameraModule Module { get; private set; }
        public CameraStackItem ActiveItem => _stack.Count > 0 ? _stack.Peek() : null;
        public int Count => _stack.Count;

        /// <summary>取得应用镜头模块；模式由调用方创建并压栈。</summary>
        public override void Initialize()
        {
            base.Initialize();
            Module = CameraModule.Instance;
        }

        /// <summary>压入模式并按指定参数过渡到新栈顶，保留下层模式的控制状态。</summary>
        public void Push(CameraStackItem item, BlendParam blendParam)
        {
            if (State != GameSystemState.Initializing && State != GameSystemState.Running)
            {
                throw new InvalidOperationException("Camera modes require an initializing or running CameraSystem.");
            }
            if (item == null)
            {
                throw new ArgumentNullException(nameof(item));
            }
            if (item.System != null)
            {
                throw new InvalidOperationException("CameraStackItem is already owned by a CameraSystem.");
            }
            var previous = ActiveItem;
            item.System = this;
            _stack.Push(item);
            item.OnInitialize();
            previous?.OnDeactivated();
            item.OnActivated();
            Module.ActivateCamera(item.Camera, blendParam);
            if (blendParam.BlendType == BlendType.Cut)
            {
                _ReleaseRetiring();
            }
        }

        /// <summary>弹出栈顶并过渡回下层模式；过渡结束后释放出栈资源，空栈冻结当前输出。</summary>
        public void Pop(BlendParam blendParam)
        {
            if (State != GameSystemState.Running)
            {
                throw new InvalidOperationException("Camera modes require a running CameraSystem.");
            }
            if (_stack.Count == 0)
            {
                return;
            }
            var outgoing = _stack.Pop();
            outgoing.OnDeactivated();
            _retiring.Add(outgoing);
            if (ActiveItem != null)
            {
                ActiveItem.OnActivated();
                Module.ActivateCamera(ActiveItem.Camera, blendParam);
                if (blendParam.BlendType == BlendType.Cut)
                {
                    _ReleaseRetiring();
                }
            }
            else
            {
                Module.DeactivateCamera(outgoing.Camera);
                _ReleaseRetiring();
            }
        }

        /// <summary>推进栈顶控制，过渡完成后释放出栈模式。</summary>
        public override void Update()
        {
            base.Update();
            if (_retiring.Count > 0 && ActiveItem != null
                && Module.IsReady(ActiveItem.Camera) && !Module.IsBlending)
            {
                _ReleaseRetiring();
            }
            ActiveItem?.OnUpdate();
        }

        /// <summary>立即停用并逆序销毁所有模式，取消过渡并冻结当前输出；允许空栈和部分初始化。</summary>
        public void Clear()
        {
            var active = ActiveItem;
            active?.OnDeactivated();
            if (active?.Camera != null)
            {
                Module.DeactivateCamera(active.Camera);
            }
            _ReleaseRetiring();
            while (_stack.Count > 0)
            {
                var item = _stack.Peek();
                item.OnUnInitialize();
                item.System = null;
                _stack.Pop();
            }
        }

        private void _ReleaseRetiring()
        {
            foreach (var item in _retiring)
            {
                item.OnUnInitialize();
                item.System = null;
            }
            _retiring.Clear();
        }

        /// <summary>清理全部模式，再解除应用镜头模块依赖。</summary>
        public override void UnInitialize()
        {
            Clear();
            Module = null;
            base.UnInitialize();
        }
    }
}
