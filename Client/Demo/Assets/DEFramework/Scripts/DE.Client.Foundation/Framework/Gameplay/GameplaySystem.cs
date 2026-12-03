using System;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>由 GameInstance 持有的客户端功能系统；消费逻辑状态并维护自身表现及本地资源。</summary>
    public abstract class GameplaySystem
    {
        public GameInstance GameInstance { get; private set; }

        internal void InitializeSystem(GameInstance gameInstance)
        {
            if (GameInstance != null)
            {
                throw new InvalidOperationException("GameplaySystem is already attached.");
            }
            GameInstance = gameInstance;
            Initialize();
        }

        internal void UnInitializeSystem()
        {
            UnInitialize();
            GameInstance = null;
        }

        /// <summary>由 GameInstance 挂载后调用，建立状态订阅和本地资源；派生系统可重写。</summary>
        public virtual void Initialize()
        {
        }

        /// <summary>在本帧网络逻辑处理完成后推进本地功能及表现。</summary>
        public virtual void Update()
        {
        }

        /// <summary>由 GameInstance 逆序调用，撤销订阅、中断异步工作并释放资源；派生系统可重写。</summary>
        public virtual void UnInitialize()
        {
        }
    }
}
