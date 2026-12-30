#if UNITY_EDITOR || DEVELOPMENT_BUILD
#define DE_DEBUG
#endif

using System;
using System.Collections.Generic;
using System.IO;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>场景和录像共用正式权威系统。外部变更、输入和帧末探针严格按录制阶段执行。</summary>
    internal sealed class BattleReplaySimulation : BattleSystem, IDisposable
    {
        private readonly BattleInstance _battle = new();
        private readonly BattleInitData _init;
        private readonly Dictionary<(BattleEntityId, ulong), BattleModifierHandle> _handles = new();
        private ReplayFrame _frame;

        internal BattleReplaySimulation(BattleInitData init, BattleNavigationMap map)
        {
            _init = init;
            _battle.Init(init, map, BattleEntitySimulationMode.Authority, this);
            _battle.GetSystem<BattleIntentSystem>().IndependentRequested += (hero, intent) =>
                (_frame.Independent ??= new()).Add((hero.Id, intent));
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var intents = _battle.GetSystem<BattleIntentSystem>();
            for (int i = 0; i < _frame.Operations.Length; i++)
            {
                var item = _frame.Operations[i];
                if (item.Kind == ReplayOperationKind.ClearControl)
                {
                    intents.ClearControl(item.Entity);
                }
                if (item.Kind != ReplayOperationKind.Command)
                {
                    continue;
                }
                var result = intents.ProcessInput(item.Entity, item.Input, out var target);
                _frame.Operations[i] = new ReplayOperation(item.Kind, item.Entity, item.Input, result, target: target);
            }
        }

        internal void Advance(int step, ReplayFrame frame)
        {
            _frame = frame;
            var entities = _battle.GetSystem<BattleEntitySystem>();
            int phase = 0;
            foreach (var item in frame.Operations)
            {
                int next = item.Kind switch
                {
                    ReplayOperationKind.Change or ReplayOperationKind.Unbind => 0,
                    ReplayOperationKind.Command or ReplayOperationKind.ClearControl => 1,
                    _ => 2
                };
                if (next < phase || (step == 0 && next != 0) || !entities.TryGetEntity(item.Entity, out var entity)
                    || entity is not BattleHero hero)
                {
                    throw new InvalidDataException($"step={step} invalid {item.Kind} for entity {item.Entity.Value}");
                }
                phase = next;
                if (item.Kind == ReplayOperationKind.Unbind)
                {
                    _battle.GetSystem<BattleIntentSystem>().ClearControl(item.Entity);
                }
                if (item.Kind == ReplayOperationKind.Change)
                {
                    ApplyChange(hero, item.Change, step);
                }
            }
            if (step != 0)
            {
                _battle.FixedTick(new FixedFrameContext((ulong)step, BattleInstance.FrameRate));
            }
            foreach (var item in frame.Operations)
            {
                if (item.Kind != ReplayOperationKind.Probe)
                {
                    continue;
                }
#if DE_DEBUG
                var attributes = ((BattleHero)entities.GetEntity(item.Entity)).Attributes;
                if (item.Probe == -1)
                {
                    attributes.ResetPropertyProbe();
                }
                else
                {
                    attributes.ApplyPropertyProbe(item.Probe);
                }
#else
                throw new InvalidDataException($"step={step} debug probe in release recording.");
#endif
            }
            if (step == 0)
            {
                _battle.EndInitialSetup();
            }
            frame.State.World = _battle.GetSystem<BattleWorldSnapshotSystem>().World;
            frame.State.FrameEvents = _battle.Events.Completed;
            frame.State.FrameID = (ulong)step;
            frame.State.BattleId = _init.BattleId;
            for (int i = 0; i < _init.Heroes.Count; ++i)
            {
                frame.State.HeroStates[i] = ((BattleHero)entities.GetEntity(_init.Heroes[i].EntityId)).CaptureState();
            }
        }

        private void ApplyChange(BattleHero hero, BattleChange change, int step)
        {
            var key = (hero.Id, change.Handle);
            if (change.Kind is BattleChangeKind.Remove or BattleChangeKind.Update)
            {
                if (!_handles.TryGetValue(key, out var source))
                {
                    throw new InvalidDataException($"step={step} entity={hero.Id.Value} unknown modifier {change.Handle}");
                }
                change.Apply(hero, source);
                if (change.Kind == BattleChangeKind.Remove)
                {
                    _handles.Remove(key);
                }
                return;
            }
            var handle = change.Apply(hero);
            if (handle.Value != change.Handle)
            {
                throw new InvalidDataException($"step={step} entity={hero.Id.Value} expected modifier {change.Handle}, actual {handle.Value}");
            }
            if (handle.IsValid)
            {
                _handles.Add(key, handle);
            }
        }

        public void Dispose() => _battle.UnInit();
    }
}
