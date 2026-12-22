using System;
using System.Collections.Generic;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>双端共享的单局逻辑状态。驱动层决定何时推进，每次调用只执行一个固定步长。</summary>
    public sealed class BattleInstance
    {
        public const int FrameRate = 30;

        private readonly Dictionary<Type, BattleSystem> _systemMap = new();
        private readonly List<BattleSystem> _systems = new();
        private readonly List<IBattleFixedTick> _fixedTickSystems = new();
        private int _initializedCount;

        public bool IsInitialized { get; private set; }

        /// <summary>本局最近完成的逻辑帧，首帧执行前为零。</summary>
        public ulong CurrentFrameID { get; private set; }

        public T GetSystem<T>() where T : BattleSystem => (T)_systemMap[typeof(T)];

        private void RegisterSystem(BattleSystem system)
        {
            _systemMap.Add(system.GetType(), system);
            _systems.Add(system);
            if (system is IBattleFixedTick tick)
            {
                _fixedTickSystems.Add(tick);
            }
        }

        /// <summary>先注册并初始化全部系统，再创建开局实体。两个阶段都完成后才允许推进第 1 帧。</summary>
        public void Init(BattleInitData initData, BattleNavigationMap map, BattleEntitySimulationMode initialMode, IBattleFixedTick input = null)
        {
            if (_systems.Count != 0)
            {
                throw new InvalidOperationException("The battle is already initialized.");
            }

            CurrentFrameID = 0;
            try
            {
                RegisterSystem(new BattleInitDataSystem(initData));
                RegisterSystem(new BattleRandomSystem());
                RegisterSystem(new BattleCollisionSystem());
                RegisterSystem(new BattleEntitySystem(initialMode));
                RegisterSystem(new BattleNavigationSystem(map));
                RegisterSystem(new BattleManaSystem());
                // 权威输入读取本帧恢复后的资源，移动在输入之后积分。客户端仍由预测驱动重放。
                if (input != null)
                {
                    _fixedTickSystems.Add(input);
                }
                RegisterSystem(new BattleMovementSystem());

                foreach (var system in _systems)
                {
                    // 包括正在初始化的系统，失败时也要清理已申请的资源。
                    ++_initializedCount;
                    system.Init(this);
                }

                GetSystem<BattleEntitySystem>().CreateInitialEntities();
                IsInitialized = true;
            }
            catch
            {
                UnInit();
                throw;
            }
        }

        /// <summary>快照提交时只更新代理。预测实体和本地模拟帧号保持不变。</summary>
        public void ApplyProxyState(BattleFrameState state)
        {
            RestoreEntities(state, BattleEntitySimulationMode.Proxy);
        }

        /// <summary>重建预测基准时同时还原预测实体和帧号。下一步仍必须严格执行 FrameID + 1。</summary>
        public void RestoreFrame(BattleFrameState state)
        {
            if (!RestoreEntities(state, BattleEntitySimulationMode.Prediction))
            {
                throw new InvalidOperationException("Frame restore requires a predicted entity.");
            }
            CurrentFrameID = state.FrameID;
        }

        private bool RestoreEntities(BattleFrameState state, BattleEntitySimulationMode mode)
        {
            if (!IsInitialized || state.BattleId != GetSystem<BattleInitDataSystem>().BattleId || state.FrameID == 0)
            {
                throw new InvalidOperationException("A complete frame from the active battle is required.");
            }
            bool restored = false;
            var entities = GetSystem<BattleEntitySystem>().Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                var entity = entities[i];
                if (entity.SimulationMode == mode)
                {
                    entity.RestoreState(state);
                    restored = true;
                }
            }
            return restored;
        }

        public void FixedTick(in FixedFrameContext context)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("The battle must be initialized before advancing a frame.");
            }
            if (context.FrameRate != FrameRate || context.FrameID != checked(CurrentFrameID + 1))
            {
                throw new InvalidOperationException(
                    $"Cannot advance battle from frame {CurrentFrameID} at {FrameRate} Hz to frame {context.FrameID} at {context.FrameRate} Hz.");
            }

            foreach (var system in _fixedTickSystems)
            {
                system.FixedTick(context);
                // 输入回调可能结束本局，不能继续遍历已清理的系统或提交帧号。
                if (!IsInitialized)
                {
                    return;
                }
            }
            CurrentFrameID = context.FrameID;
        }

        /// <summary>在所有系统可用时先销毁实体，再逆序关闭系统。允许重复清理，保留最终帧号。</summary>
        public void UnInit()
        {
            IsInitialized = false;
            if (_initializedCount != 0 && _initializedCount == _systems.Count)
            {
                GetSystem<BattleEntitySystem>().DestroyAll();
            }
            while (_initializedCount > 0)
            {
                _systems[--_initializedCount].UnInit();
            }
            _fixedTickSystems.Clear();
            _systems.Clear();
            _systemMap.Clear();
        }
    }
}
