using System;
using System.Collections.Generic;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        /// <summary>按注册顺序保存本实例持有的系统，用于顺序更新和逆序清理。</summary>
        private readonly List<GameplaySystem> _GameSystems = new List<GameplaySystem>();
        /// <summary>按系统实际类型建立唯一索引，同一实例中不允许重复注册同类型系统。</summary>
        private readonly Dictionary<Type, GameplaySystem> _GameSystemsByType = new Dictionary<Type, GameplaySystem>();

        /// <summary>已注册的系统，顺序与初始化及更新顺序一致。</summary>
        public IReadOnlyList<GameplaySystem> GameSystems => _GameSystems;

        /// <summary>登记并立即初始化系统；初始化失败时仍保留所有权，供实例清理部分资源。</summary>
        /// <typeparam name="T">待注册的玩法系统类型。</typeparam>
        /// <param name="system">非空且尚未挂载的系统；实际类型必须唯一，注册和清理的调用顺序由业务保证。</param>
        /// <returns>已完成初始化的同一系统实例。</returns>
        protected T AddGameSystem<T>(T system) where T : GameplaySystem
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }
            if (system.GameInstance != null)
            {
                throw new InvalidOperationException("GameSystem is already attached to a GameInstance.");
            }
            // 类型唯一性由 Dictionary.Add 在登记入口保证。
            _GameSystemsByType.Add(system.GetType(), system);
            _GameSystems.Add(system);
            system.InitializeSystem(this);
            return system;
        }

        /// <summary>按系统的实际注册类型查询，不搜索继承关系。</summary>
        /// <typeparam name="T">注册时系统的实际类型。</typeparam>
        /// <returns>本实例持有的系统；未注册时返回 null。</returns>
        public T GetGameSystem<T>() where T : GameplaySystem
        {
            return _GameSystemsByType.TryGetValue(typeof(T), out var system) ? (T)system : null;
        }

        /// <summary>按注册顺序更新 Running 系统，退出期间的调度顺序由业务保证。</summary>
        private void _UpdateGameSystems()
        {
            for (int index = 0; index < _GameSystems.Count; index++)
            {
                var system = _GameSystems[index];
                if (system.State == GameSystemState.Running)
                {
                    system.Update();
                }
            }
        }

        /// <summary>按注册逆序清理系统；全部成功后清空集合，异常中断时保留引用并向外传播。</summary>
        private void _UninitGameSystems()
        {
            for (int index = _GameSystems.Count - 1; index >= 0; index--)
            {
                _GameSystems[index].UnInitializeSystem();
            }
            _GameSystems.Clear();
            _GameSystemsByType.Clear();
        }
    }
}
