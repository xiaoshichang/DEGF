using System;
using System.Collections.Generic;
using System.IO;

namespace Moba.Battle
{
    public enum ReplayEventKind : byte { Change, Unbind, Command, ClearControl, Probe }

    /// <summary>Change 和 Unbind 在步前，Command 与 ClearControl 在输入阶段，Probe 在模拟完成后。</summary>
    public readonly struct ReplayEvent
    {
        public readonly ReplayEventKind Kind;
        public readonly BattleEntityId Entity;
        public readonly BattleInput Input;
        // 执行结果只存在于回放内存中，不写入录像。
        public readonly BattleCommandResult Result;
        public readonly BattleTargetResult? Target;
        public readonly BattleChange Change;
        public readonly int Probe;

        internal ReplayEvent(ReplayEventKind kind, BattleEntityId entity, BattleInput input = default,
            BattleCommandResult result = default, BattleChange change = default, int probe = 0, BattleTargetResult? target = null)
        {
            Kind = kind;
            Entity = entity;
            Input = input;
            Result = result;
            Target = target;
            Change = change;
            Probe = probe;
        }
    }

    public sealed class ReplayFrame
    {
        public BattleFrameState State { get; } = new();
        public ReplayEvent[] Events { get; internal set; } = Array.Empty<ReplayEvent>();
        public List<(BattleEntityId Hero, BattleAbilityIntent Intent)> Independent { get; internal set; }
    }

    /// <summary>JSON 只保存初态和输入序列。打开后跑完权威模拟，任意跳转直接索引内存。</summary>
    public sealed class BattleReplayFile : IDisposable
    {
        private readonly List<int> _eventSteps = new();
        private ReplayFrame[] _frames;
        public BattleInitData Init { get; }
        public BattleNavigationMap Map { get; }
        public int Count => _frames.Length - 1;
        public IReadOnlyList<int> EventSteps => _eventSteps;

        public static BattleReplayFile Open(string path, IReadOnlyDictionary<int, HeroDefinition> definitions,
            BattleNavigationMap map)
        {
            if (!BattleCase.TryParsePath(path, out var source, out var variant))
                throw new InvalidDataException("Expected a JSON battle recording or scenario.");
            return BattleCase.Load(source, variant).Simulate(definitions, map);
        }

        internal BattleReplayFile(BattleInitData init, BattleNavigationMap map, int count,
            Dictionary<int, ReplayEvent[]> inputs, Action<BattleInstance, ReplayFrame> inspect)
        {
            Init = init;
            Map = map;
            Compute(count, inputs, inspect);
        }

        internal static void ValidateDuration(int steps)
        {
            // 紧凑的外部文件可以声明任意长的空白时间，分配整局缓存前先限制展开规模。
            if (steps < 1 || steps > 3600 * BattleInstance.FrameRate)
                throw new InvalidDataException("Replay must contain between one step and one hour of battle.");
        }

        private void Compute(int steps, Dictionary<int, ReplayEvent[]> inputs, Action<BattleInstance, ReplayFrame> inspect)
        {
            ValidateDuration(steps);
            _frames = new ReplayFrame[steps + 1];
            using var simulation = new BattleReplaySimulation(Init, Map);
            for (int step = 0; step <= steps; step++)
            {
                var frame = _frames[step] = new ReplayFrame();
                if (inputs.TryGetValue(step, out var events))
                {
                    frame.Events = events;
                    _eventSteps.Add(step);
                }
                simulation.Advance(step, frame);
                inspect?.Invoke(simulation.Battle, frame);
            }
        }

#if DE_SERVER
        /// <summary>输入录像没有历史结果。用另一局独立执行，比较每一步的回执和可见状态。</summary>
        public void VerifyRepeatability()
        {
            using var simulation = new BattleReplaySimulation(Init, Map);
            for (int step = 0; step <= Count; ++step)
            {
                var expected = _frames[step];
                var actual = new ReplayFrame { Events = (ReplayEvent[])expected.Events.Clone() };
                simulation.Advance(step, actual);
                for (int i = 0; i < actual.Events.Length; i++)
                {
                    var item = actual.Events[i];
                    if (item.Result != expected.Events[i].Result || !Equals(item.Target, expected.Events[i].Target))
                        throw new InvalidDataException($"step={step} entity={item.Entity.Value} command #{item.Input.CommandSeq} diverged.");
                }
                for (int i = 0; i < Init.Heroes.Count; i++)
                    if (actual.State.Heroes[i].Compare(expected.State.Heroes[i]).Components.Any)
                        throw new InvalidDataException($"step={step} seat={i + 1} state diverged.");
            }
        }
#endif

        public ReplayFrame Read(int step) => step >= 0 && step <= Count
            ? _frames[step] : throw new ArgumentOutOfRangeException(nameof(step));

        public BattleFrameState Seek(int step) => Read(step).State;
        public void Dispose() => _frames = Array.Empty<ReplayFrame>();
    }
}
