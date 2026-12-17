using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    public enum BattleEntityType
    {
        Hero
    }

    public enum BattleEntitySimulationMode
    {
        Proxy,
        Authority,
        Prediction
    }

    /// <summary>局内实体只依赖共享模拟，按声明顺序装配组件，逆序清理。</summary>
    public abstract class BattleEntity
    {
        private readonly List<BattleComponent> _components = new();

        public BattleInstance Battle { get; private set; }
        public BattleEntityId Id { get; }
        public abstract BattleEntityType EntityType { get; }
        public BattleEntitySimulationMode SimulationMode { get; private set; }
        public bool IsSimulated => SimulationMode != BattleEntitySimulationMode.Proxy;

        // 各组件在修改同步状态时标记所属实体。采集全量和差异都不清除标记。
        internal ulong ChangedFrameID { get; set; }

        /// <summary>只切换本地模拟范围。主控关系由驱动层决定，切入预测时由驱动层恢复权威基准。</summary>
        public void SetPredicted(bool predicted)
        {
            if (SimulationMode == BattleEntitySimulationMode.Authority)
            {
                throw new InvalidOperationException("Cannot change the simulation mode of an authoritative entity.");
            }
            SimulationMode = predicted ? BattleEntitySimulationMode.Prediction : BattleEntitySimulationMode.Proxy;
        }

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

        internal void Init(BattleInstance battle, BattleEntitySimulationMode mode)
        {
            Battle = battle;
            SimulationMode = mode;
            OnInit();
        }

        protected abstract void OnInit();

        /// <summary>从已校验的同局帧读取本实体数据。恢复组件值时不执行输入、触发玩法事件或重新注册实体。</summary>
        internal abstract void RestoreState(BattleFrameState frame);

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
