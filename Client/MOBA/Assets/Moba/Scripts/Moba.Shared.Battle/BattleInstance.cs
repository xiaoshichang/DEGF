using System;
using System.Collections.Generic;
using FixedTick;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>双端共享的单局逻辑状态。驱动层决定何时推进，每次调用只执行一个固定步长。</summary>
    public sealed class BattleInstance
    {
        public const int FrameRate = 30;

        private readonly Dictionary<Type, BattleSystem> _systemMap = new();
        private readonly List<BattleSystem> _systems = new();
        private int _initializedCount;
        private bool _isTicking;
        internal BattleEventBuffer Events { get; private set; }
        public ReadOnlySpan<BattleEvent> FrameEvents => Events == null ? ReadOnlySpan<BattleEvent>.Empty : Events.Completed;
        internal BattleRecorder Recorder { get; set; }
        internal bool IsTicking => _isTicking;

        /// <summary>离线场景的第零步属于初始状态，不向第一个逻辑步交付表现事件。</summary>
        public void EndInitialSetup()
        {
            if (CurrentFrameID != 0 || _isTicking || Events == null)
            {
                throw new InvalidOperationException("Initial setup requires an authority before its first tick.");
            }
            GetSystem<BattleSettlementSystem>().Resolve(0);
            Events.Clear();
            GetSystem<BattleWorldSnapshotSystem>().Publish();
        }

        public bool IsInitialized { get; private set; }

        /// <summary>本局最近完成的逻辑帧，首帧执行前为零。</summary>
        public ulong CurrentFrameID { get; private set; }

        /// <summary>当前逻辑秒，系统推进时取正在处理的逻辑步末，初态为零。</summary>
        public FixedPoint Time => FixedPoint.FromRatio((long)CurrentFrameID + (_isTicking ? 1 : 0), FrameRate);

        public T GetSystem<T>() where T : BattleSystem => (T)_systemMap[typeof(T)];

        private void RegisterSystem(BattleSystem system)
        {
            _systemMap.Add(system.GetType(), system);
            _systems.Add(system);
        }

        private void RegisterSystems(BattleInitData initData, BattleNavigationMap map, BattleEntitySimulationMode initialMode, BattleSystem input)
        {
            RegisterSystem(new BattleInitDataSystem(initData));
            RegisterSystem(new BattleRandomSystem());
            RegisterSystem(new BattleCollisionSystem());
            RegisterSystem(new BattleEntitySystem(initialMode));
            RegisterSystem(new BattleNavigationSystem(map));
            RegisterSystem(new BattleTargetingSystem());

            // 离线回放在客户端也使用权威模拟，联机代理和预测不结算法力。
            if (initialMode == BattleEntitySimulationMode.Authority)
            {
                RegisterSystem(new BattleHeroRespawnSystem());
                RegisterSystem(new BattleManaSystem());
                RegisterSystem(new BattleBuffSystem());
            }
            RegisterSystem(new BattleSummonSystem());
            RegisterSystem(new BattleWorldSnapshotSystem());
            RegisterSystem(input);
            RegisterSystem(new BattleIntentSystem());
            if (initialMode == BattleEntitySimulationMode.Authority)
            {
                RegisterSystem(new BattleControllerSystem());
                RegisterSystem(new BattleAbilitySystem());
            }
            RegisterSystem(new BattleMovementControlSystem());
            RegisterSystem(new BattleMovementSystem());
            if (initialMode == BattleEntitySimulationMode.Authority)
            {
                RegisterSystem(new BattleAreaSystem());
                RegisterSystem(new BattleProjectileSystem());
                RegisterSystem(new BattleSettlementSystem());
            }
            RegisterSystem(new BattleAnimationSystem());
        }

        /// <summary>先注册并初始化全部系统，再创建开局实体。两个阶段都完成后才允许推进第 1 帧。</summary>
        public void Init(BattleInitData initData, BattleNavigationMap map, BattleEntitySimulationMode initialMode, BattleSystem input)
        {
            if (_systems.Count != 0)
            {
                throw new InvalidOperationException("The battle is already initialized.");
            }

            CurrentFrameID = 0;
            try
            {
                if (initialMode == BattleEntitySimulationMode.Authority)
                {
                    Events = new BattleEventBuffer();
                }
                RegisterSystems(initData, map, initialMode, input);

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
        public void ApplyProxyState(BattleFrameState state, bool allowInitial = false)
        {
            RestoreEntities(state, BattleEntitySimulationMode.Proxy, allowInitial);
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

        private bool RestoreEntities(BattleFrameState state, BattleEntitySimulationMode mode, bool allowInitial = false)
        {
            if (!IsInitialized || state.BattleId != GetSystem<BattleInitDataSystem>().BattleId || (!allowInitial && state.FrameID == 0))
            {
                throw new InvalidOperationException("A complete frame from the active battle is required.");
            }
            bool restored = false;
            if (mode == BattleEntitySimulationMode.Proxy)
            {
                GetSystem<BattleWorldSnapshotSystem>().ApplyProxy(state.World);
            }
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

        /// <summary>所有系统执行完毕后提交帧号。玩法结束由最后一个系统判定，销毁留给帧外驱动。</summary>
        public void FixedTick(in FixedFrameContext context)
        {
            ValidateFrame(context);
            _isTicking = true;
            try
            {
                for (int i = 0; i < _systems.Count; ++i)
                {
                    _systems[i].FixedTick(context);
                }
                if (Events != null)
                {
                    Events.Complete();
                    GetSystem<BattleWorldSnapshotSystem>().Publish();
                }
                CurrentFrameID = context.FrameID;
            }
            finally
            {
                _isTicking = false;
            }
        }

        private void ValidateFrame(in FixedFrameContext context)
        {
            if (!IsInitialized || _isTicking)
            {
                throw new InvalidOperationException("Cannot advance an uninitialized battle or reenter a battle tick.");
            }
            if (context.FrameRate != FrameRate || context.FrameID != checked(CurrentFrameID + 1))
            {
                throw new InvalidOperationException(
                    $"Cannot advance battle from frame {CurrentFrameID} at {FrameRate} Hz to frame {context.FrameID} at {context.FrameRate} Hz.");
            }
        }

        /// <summary>在所有系统可用时先销毁实体，再逆序关闭系统。允许重复清理，保留最终帧号。</summary>
        public void UnInit()
        {
            if (_isTicking)
            {
                throw new InvalidOperationException("A battle cannot be destroyed during a tick.");
            }
            IsInitialized = false;
            if (_initializedCount != 0 && _initializedCount == _systems.Count)
            {
                GetSystem<BattleEntitySystem>().DestroyAll();
            }
            while (_initializedCount > 0)
            {
                _systems[--_initializedCount].UnInit();
            }
            Events = null;
            _systems.Clear();
            _systemMap.Clear();
        }
    }
}
