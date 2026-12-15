using System;
using System.Collections.Generic;

namespace Demo.Client.GameplaySystems.SpaceScene.Loading
{
    /// <summary>主线程任务：准备无视依赖，正式执行等待依赖，中断钩子负责必要收尾。</summary>
    public sealed class LoadingNode
    {
        private readonly List<LoadingNode> _dependencies = new List<LoadingNode>();
        private readonly Action _start;
        private readonly Func<bool> _isComplete;
        private readonly Action _onPrepare;
        private readonly Action _onInterrupt;

        internal LoadingNode(LoadingGraph graph, LoadingNodeStatistics statistics,
            Action start, Func<bool> isComplete, Action onPrepare, Action onInterrupt)
        {
            Graph = graph;
            Statistics = statistics;
            _start = start;
            _isComplete = isComplete;
            _onPrepare = onPrepare;
            _onInterrupt = onInterrupt;
        }

        internal LoadingGraph Graph { get; }
        public string Name => Statistics.Name;
        public LoadingStage Stage => Statistics.Stage;
        public LoadingNodeStatistics Statistics { get; }
        public IReadOnlyList<LoadingNode> Dependencies => _dependencies.AsReadOnly();
        public bool Started { get; private set; }
        public bool Completed { get; private set; }
        public bool Prepared { get; private set; }
        public bool Interrupted { get; private set; }

        /// <summary>图启动时按声明顺序调用一次，不检查依赖；仅准备资源，不提前执行有顺序约束的副作用。</summary>
        public void OnPrepare()
        {
            if (Prepared || Interrupted)
            {
                return;
            }
            Prepared = true;
            Statistics.Preparation.Start();
            Statistics.StageStatistics.Preparation.Start();
            try
            {
                _onPrepare?.Invoke();
            }
            finally
            {
                Statistics.Preparation.Stop();
                Statistics.StageStatistics.RecordPrepared();
            }
        }

        /// <summary>包括未准备、未执行及已完成节点；按拓扑顺序执行一次，完成必要清理并释放准备资源。</summary>
        public void OnInterrupt()
        {
            if (Interrupted)
            {
                return;
            }
            Interrupted = true;
            Statistics.Interrupted = true;
            Statistics.Execution.Stop();
            Statistics.Interruption.Start();
            Statistics.StageStatistics.Interruption.Start();
            try
            {
                _onInterrupt?.Invoke();
            }
            finally
            {
                Statistics.Interruption.Stop();
                Statistics.StageStatistics.RecordInterrupted();
            }
        }

        public LoadingNode DependsOn(params LoadingNode[] dependencies)
        {
            if (Graph.IsCompiled)
            {
                throw new InvalidOperationException("Cannot modify a compiled loading graph.");
            }
            foreach (var dependency in dependencies)
            {
                if (dependency == null || !ReferenceEquals(dependency.Graph, Graph))
                {
                    throw new ArgumentException("Loading dependencies must belong to the same graph.");
                }
                if (!_dependencies.Contains(dependency))
                {
                    _dependencies.Add(dependency);
                }
            }
            return this;
        }

        internal bool CanStart()
        {
            foreach (var dependency in _dependencies)
            {
                if (!dependency.Completed)
                {
                    return false;
                }
            }
            return true;
        }

        internal void Start()
        {
            Started = true;
            Statistics.Execution.Start();
            Statistics.StageStatistics.Execution.Start();
            _start?.Invoke();
        }

        internal void Poll()
        {
            bool completed = _isComplete == null || _isComplete();
            if (completed && Graph.IsRunning && !Interrupted && !Completed)
            {
                Completed = true;
                Statistics.Completed = true;
                Statistics.Execution.Stop();
                Statistics.StageStatistics.RecordCompleted();
            }
        }
    }
}
