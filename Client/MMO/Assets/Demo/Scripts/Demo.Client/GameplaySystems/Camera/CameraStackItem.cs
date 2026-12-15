using Assets.Scripts.DE.Client.Framework;

namespace Demo.Client.GameplaySystems.Camera
{
    /// <summary>一种镜头控制模式；覆盖时保留状态，出栈过渡结束后清理。</summary>
    public abstract class CameraStackItem
    {
        public CameraSystem System { get; internal set; }
        public CameraRig Camera { get; protected set; }
        protected CameraModule CameraModule => System.Module;

        /// <summary>入栈时创建模式资源和镜头，随后由系统激活。</summary>
        public virtual void OnInitialize()
        {
        }

        /// <summary>成为栈顶，包括从覆盖状态恢复；随后由系统激活镜头。</summary>
        public virtual void OnActivated()
        {
        }

        /// <summary>失去栈顶控制时停止输入等活动，保留过渡所需镜头。</summary>
        public virtual void OnDeactivated()
        {
        }

        /// <summary>仅在位于栈顶时推进控制。</summary>
        public virtual void OnUpdate()
        {
        }

        /// <summary>出栈过渡结束或系统清理时销毁模式镜头；允许部分初始化。</summary>
        public virtual void OnUnInitialize()
        {
            if (Camera != null)
            {
                Camera.ClearTargets();
                CameraModule.DestroyCamera(Camera);
                Camera = null;
            }
        }
    }
}
