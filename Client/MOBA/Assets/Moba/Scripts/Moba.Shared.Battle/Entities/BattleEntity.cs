using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    public enum BattleEntityType
    {
        Hero
    }

    /// <summary>局内实体只依赖共享模拟，按声明顺序装配组件，逆序清理。</summary>
    public abstract class BattleEntity
    {
        private readonly List<BattleComponent> _components = new();

        public BattleInstance Battle { get; private set; }
        public BattleEntityId Id { get; }
        public abstract BattleEntityType EntityType { get; }

        protected BattleEntity(BattleEntityId id)
        {
            Id = id;
        }

        public T GetComponent<T>() where T : BattleComponent
        {
            foreach (var component in _components)
            {
                if (component is T result)
                {
                    return result;
                }
            }
            throw new InvalidOperationException($"Missing component {typeof(T).Name} on entity {Id.Value}.");
        }

        protected void AddComponent(BattleComponent component)
        {
            _components.Add(component);
            component.Init(this);
        }

        internal void Init(BattleInstance battle)
        {
            Battle = battle;
            OnInit();
        }

        protected abstract void OnInit();

        internal void UnInit()
        {
            for (int i = _components.Count - 1; i >= 0; --i)
            {
                _components[i].UnInit();
            }
            _components.Clear();
            Battle = null;
        }
    }
}
