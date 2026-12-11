using System;
using System.Collections.Generic;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        private readonly List<GameSystem> _GameSystems = new List<GameSystem>();
        private readonly Dictionary<Type, GameSystem> _GameSystemsByType = new Dictionary<Type, GameSystem>();
        private bool _Uninitializing;

        public IReadOnlyList<GameSystem> GameSystems => _GameSystems;

        protected T AddGameSystem<T>(T system) where T : GameSystem
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }
            if (system.GameInstance != null)
            {
                throw new InvalidOperationException("GameSystem is already attached to a GameInstance.");
            }
            if (_Uninitializing || _GameSystemsByType.ContainsKey(system.GetType()))
            {
                throw new InvalidOperationException("Cannot add GameSystem during shutdown or register the same type twice.");
            }
            _GameSystemsByType.Add(system.GetType(), system);
            _GameSystems.Add(system);
            system.InitializeSystem(this);
            return system;
        }

        public T GetGameSystem<T>() where T : GameSystem
        {
            return _GameSystemsByType.TryGetValue(typeof(T), out var system) ? (T)system : null;
        }

        private void _UpdateGameSystems()
        {
            for (int index = 0; !_Uninitializing && !IsSessionEnding && index < _GameSystems.Count; index++)
            {
                var system = _GameSystems[index];
                if (system.State == GameSystemState.Running)
                {
                    system.Update();
                }
            }
        }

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
