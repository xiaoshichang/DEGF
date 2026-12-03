using System;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>由 GameSystem 持有的职责明确的子模块；只由所属系统驱动生命周期。</summary>
    public abstract class GameSubsystem
    {
        public GameSystem GameSystem { get; private set; }
        public GameInstance GameInstance => GameSystem?.GameInstance;

        internal void InitializeSubsystem(GameSystem gameSystem)
        {
            if (GameSystem != null)
            {
                throw new InvalidOperationException("GameSubsystem is already attached.");
            }
            GameSystem = gameSystem;
            Initialize();
        }

        internal void UnInitializeSubsystem()
        {
            UnInitialize();
            GameSystem = null;
        }

        /// <summary>由所属系统挂载后调用，准备子模块资源和订阅。</summary>
        public virtual void Initialize()
        {
        }

        /// <summary>由所属系统按注册顺序推进本帧工作。</summary>
        public virtual void Update()
        {
        }

        /// <summary>由所属系统按逆序调用，停止活动并释放资源和订阅。</summary>
        public virtual void UnInitialize()
        {
        }
    }
}
