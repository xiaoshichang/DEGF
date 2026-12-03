using System;
using System.Collections.Generic;

namespace Assets.Scripts.DE.Client.Framework
{
    public enum GameSystemState
    {
        Created,
        Initializing,
        Running,
        Stopping,
        Stopped,
    }

    /// <summary>由 GameInstance 持有的客户端功能系统；消费逻辑状态并维护自身表现及本地资源。</summary>
    public abstract class GameSystem
    {
        private readonly List<GameSubsystem> _subsystems = new List<GameSubsystem>();

        public GameInstance GameInstance { get; private set; }
        public GameSystemState State { get; private set; } = GameSystemState.Created;
        public IReadOnlyList<GameSubsystem> GameSubsystems => _subsystems.AsReadOnly();

        internal void InitializeSystem(GameInstance gameInstance)
        {
            if (GameInstance != null || (State != GameSystemState.Created && State != GameSystemState.Stopped))
            {
                throw new InvalidOperationException("GameSystem is already attached.");
            }
            GameInstance = gameInstance ?? throw new ArgumentNullException(nameof(gameInstance));
            State = GameSystemState.Initializing;
            Initialize();
            if (State != GameSystemState.Initializing || !ReferenceEquals(GameInstance, gameInstance))
            {
                throw new InvalidOperationException("GameSystem was stopped during initialization.");
            }
            State = GameSystemState.Running;
        }

        internal void UnInitializeSystem()
        {
            if (State == GameSystemState.Stopping || State == GameSystemState.Stopped)
            {
                return;
            }
            State = GameSystemState.Stopping;
            UnInitialize();
            GameInstance = null;
            State = GameSystemState.Stopped;
        }

        protected T AddGameSubsystem<T>(T subsystem) where T : GameSubsystem
        {
            if (subsystem == null)
            {
                throw new ArgumentNullException(nameof(subsystem));
            }
            if ((State != GameSystemState.Initializing && State != GameSystemState.Running)
                || GameInstance == null || subsystem.GameSystem != null)
            {
                throw new InvalidOperationException("GameSubsystem requires an initialized owner and cannot be attached twice or during shutdown.");
            }
            foreach (var existing in _subsystems)
            {
                if (existing.GetType() == subsystem.GetType())
                {
                    throw new InvalidOperationException("Cannot register the same GameSubsystem type twice.");
                }
            }
            _subsystems.Add(subsystem);
            subsystem.InitializeSubsystem(this);
            return subsystem;
        }

        public T GetGameSubsystem<T>() where T : GameSubsystem
        {
            foreach (var subsystem in _subsystems)
            {
                if (subsystem.GetType() == typeof(T))
                {
                    return (T)subsystem;
                }
            }
            return null;
        }

        /// <summary>框架入口先切换为 Initializing 再调用此钩子，正常返回后进入 Running；派生系统可重写。</summary>
        public virtual void Initialize()
        {
        }

        /// <summary>仅在 Running 状态按注册顺序推进子模块；派生系统调用 base。</summary>
        public virtual void Update()
        {
            for (int index = 0; State == GameSystemState.Running && index < _subsystems.Count; index++)
            {
                _subsystems[index].Update();
            }
        }

        /// <summary>框架入口先进入 Stopping，再逆序释放子模块；派生钩子全部返回后框架才标记 Stopped。</summary>
        public virtual void UnInitialize()
        {
            for (int index = _subsystems.Count - 1; index >= 0; index--)
            {
                _subsystems[index].UnInitializeSubsystem();
            }
            _subsystems.Clear();
        }
    }
}
