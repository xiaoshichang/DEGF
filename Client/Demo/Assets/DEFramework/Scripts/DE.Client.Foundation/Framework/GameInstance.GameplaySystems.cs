using System;
using System.Collections.Generic;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        private readonly List<GameplaySystem> _GameplaySystems = new List<GameplaySystem>();
        private readonly Dictionary<Type, GameplaySystem> _GameplaySystemsByType = new Dictionary<Type, GameplaySystem>();
        private bool _Uninitializing;

        public IReadOnlyList<GameplaySystem> GameplaySystems => _GameplaySystems;

        protected T AddGameplaySystem<T>(T system) where T : GameplaySystem
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }
            if (system.GameInstance != null)
            {
                throw new InvalidOperationException("GameplaySystem is already attached to a GameInstance.");
            }
            if (_Uninitializing || _GameplaySystemsByType.ContainsKey(system.GetType()))
            {
                throw new InvalidOperationException("Cannot add GameplaySystem during shutdown or register the same type twice.");
            }
            _GameplaySystemsByType.Add(system.GetType(), system);
            _GameplaySystems.Add(system);
            system.InitializeSystem(this);
            return system;
        }

        public T GetGameplaySystem<T>() where T : GameplaySystem
        {
            return _GameplaySystemsByType.TryGetValue(typeof(T), out var system) ? (T)system : null;
        }

        private void _UpdateGameplaySystems()
        {
            for (int index = 0; !_Uninitializing && index < _GameplaySystems.Count; index++)
            {
                _GameplaySystems[index].Update();
            }
        }

        private void _UninitGameplaySystems()
        {
            for (int index = _GameplaySystems.Count - 1; index >= 0; index--)
            {
                _GameplaySystems[index].UnInitializeSystem();
            }
            _GameplaySystems.Clear();
            _GameplaySystemsByType.Clear();
        }
    }
}
