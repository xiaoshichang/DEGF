using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Demo.Client.GameplaySystems.SpaceScene.Loading
{
    public enum LoadingStage
    {
        Unspecified,
        OpenLoading,
        DestroyOldEntities,
        DestroyOldSpaces,
        LoadScene,
        LoadEntities,
        FinishLoading,
    }

    /// <summary>UTC 时间用于展示，Stopwatch 单调时钟计算耗时；未开始的时间为空，进行中的 Duration 持续增长。</summary>
    public sealed class LoadingTiming
    {
        private long _startedTimestamp;
        private long? _endedTimestamp;

        public DateTimeOffset? StartedAtUtc { get; private set; }
        public DateTimeOffset? EndedAtUtc { get; private set; }
        public TimeSpan Duration => StartedAtUtc.HasValue
            ? TimeSpan.FromSeconds(((_endedTimestamp ?? Stopwatch.GetTimestamp()) - _startedTimestamp) / (double)Stopwatch.Frequency)
            : TimeSpan.Zero;

        internal void Start()
        {
            if (StartedAtUtc.HasValue)
            {
                return;
            }
            _startedTimestamp = Stopwatch.GetTimestamp();
            StartedAtUtc = DateTimeOffset.UtcNow;
        }

        internal void Stop()
        {
            if (!StartedAtUtc.HasValue || _endedTimestamp.HasValue)
            {
                return;
            }
            _endedTimestamp = Stopwatch.GetTimestamp();
            EndedAtUtc = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>单节点统计；Execution 包含依赖满足后等待异步完成的时间，不包含依赖等待。</summary>
    public sealed class LoadingNodeStatistics
    {
        internal LoadingNodeStatistics(string name, LoadingStageStatistics stage)
        {
            Name = name;
            StageStatistics = stage;
        }

        public string Name { get; }
        public LoadingStage Stage => StageStatistics.Stage;
        public LoadingTiming Preparation { get; } = new LoadingTiming();
        public LoadingTiming Execution { get; } = new LoadingTiming();
        public LoadingTiming Interruption { get; } = new LoadingTiming();
        public DateTimeOffset? StartedAtUtc => Execution.StartedAtUtc;
        public DateTimeOffset? EndedAtUtc => Execution.EndedAtUtc;
        public TimeSpan Duration => Execution.Duration;
        public bool Completed { get; internal set; }
        public bool Interrupted { get; internal set; }
        internal LoadingStageStatistics StageStatistics { get; }
    }

    /// <summary>阶段耗时取实际时间跨度，包含并行节点的重叠时间一次，不累加节点耗时。</summary>
    public sealed class LoadingStageStatistics
    {
        private readonly List<LoadingNodeStatistics> _nodes = new List<LoadingNodeStatistics>();
        private int _preparedCount;
        private int _interruptedCount;

        internal LoadingStageStatistics(LoadingStage stage)
        {
            Stage = stage;
        }

        public LoadingStage Stage { get; }
        public IReadOnlyList<LoadingNodeStatistics> Nodes => _nodes.AsReadOnly();
        public int CompletedNodeCount { get; private set; }
        public LoadingTiming Preparation { get; } = new LoadingTiming();
        public LoadingTiming Execution { get; } = new LoadingTiming();
        public LoadingTiming Interruption { get; } = new LoadingTiming();
        public DateTimeOffset? StartedAtUtc => Execution.StartedAtUtc;
        public DateTimeOffset? EndedAtUtc => Execution.EndedAtUtc;
        public TimeSpan Duration => Execution.Duration;

        internal void Add(LoadingNodeStatistics node)
        {
            _nodes.Add(node);
        }

        internal void RecordPrepared()
        {
            if (++_preparedCount == _nodes.Count)
            {
                Preparation.Stop();
            }
        }

        internal void RecordCompleted()
        {
            if (++CompletedNodeCount == _nodes.Count)
            {
                Execution.Stop();
            }
        }

        internal void RecordInterrupted()
        {
            if (++_interruptedCount == _nodes.Count)
            {
                Interruption.Stop();
            }
        }
    }

    /// <summary>整图、调度阶段、业务阶段和节点统计；按图实例保留，不自动写日志。</summary>
    public sealed class LoadingGraphStatistics
    {
        private readonly List<LoadingNodeStatistics> _nodes = new List<LoadingNodeStatistics>();
        private readonly Dictionary<LoadingStage, LoadingStageStatistics> _stages = new Dictionary<LoadingStage, LoadingStageStatistics>();

        public LoadingTiming Total { get; } = new LoadingTiming();
        public LoadingTiming Compilation { get; } = new LoadingTiming();
        public LoadingTiming Preparation { get; } = new LoadingTiming();
        public LoadingTiming Execution { get; } = new LoadingTiming();
        public LoadingTiming Interruption { get; } = new LoadingTiming();
        public IReadOnlyList<LoadingNodeStatistics> Nodes => _nodes.AsReadOnly();
        public IReadOnlyDictionary<LoadingStage, LoadingStageStatistics> Stages => _stages;
        public bool Completed { get; internal set; }
        public bool Interrupted { get; internal set; }

        internal LoadingNodeStatistics AddNode(string name, LoadingStage stage)
        {
            if (!_stages.TryGetValue(stage, out var statistics))
            {
                statistics = new LoadingStageStatistics(stage);
                _stages.Add(stage, statistics);
            }
            var node = new LoadingNodeStatistics(name, statistics);
            _nodes.Add(node);
            statistics.Add(node);
            return node;
        }

        internal void StopPreparation()
        {
            Preparation.Stop();
            foreach (var stage in _stages.Values)
            {
                stage.Preparation.Stop();
            }
        }

        internal void StopExecution()
        {
            Execution.Stop();
            // 在任何中断钩子运行前统一结束执行计时，避免把其他节点的清理耗时计入异步等待。
            foreach (var node in _nodes)
            {
                node.Execution.Stop();
            }
            foreach (var stage in _stages.Values)
            {
                stage.Execution.Stop();
            }
        }

        internal void StopInterruption()
        {
            Interruption.Stop();
            foreach (var stage in _stages.Values)
            {
                stage.Interruption.Stop();
            }
        }
    }
}
