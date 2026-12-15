using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;

namespace Demo.Client.GameplaySystems.SpaceScene.Loading
{
    /// <summary>业务切图 DAG；Kahn 拓扑排序，主线程推进所有依赖已完成的节点，不创建线程。</summary>
    public sealed class LoadingGraph
    {
        private readonly List<LoadingNode> _nodes = new List<LoadingNode>();
        private readonly List<LoadingNode> _ordered = new List<LoadingNode>();
        private readonly HashSet<string> _names = new HashSet<string>(StringComparer.Ordinal);
        private bool _ticking;
        private bool _preparing;
        private bool _started;
        private bool _interruptHooksHandled;

        public bool IsCompiled { get; private set; }
        public bool IsRunning { get; private set; }
        public bool IsCompleted { get; private set; }
        public bool IsInterrupted { get; private set; }
        public bool CleanupFailed { get; private set; }
        public LoadingGraphStatistics Statistics { get; } = new LoadingGraphStatistics();
        public IReadOnlyList<LoadingNode> TopologicalOrder => _ordered.AsReadOnly();
        public float Progress
        {
            get
            {
                int completed = 0;
                foreach (var node in _nodes)
                {
                    if (node.Completed)
                    {
                        completed++;
                    }
                }
                return _nodes.Count == 0 ? 0 : (float)completed / _nodes.Count;
            }
        }

        public LoadingNode Add(string name, Action start, Func<bool> isComplete = null,
            Action onPrepare = null, Action onInterrupt = null, LoadingStage stage = LoadingStage.Unspecified)
        {
            if (IsCompiled || string.IsNullOrWhiteSpace(name) || !_names.Add(name))
            {
                throw new InvalidOperationException("Loading nodes require unique names and must be added before graph compilation.");
            }
            var statistics = Statistics.AddNode(name, stage);
            var node = new LoadingNode(this, statistics, start, isComplete, onPrepare, onInterrupt);
            _nodes.Add(node);
            return node;
        }

        private void _Compile()
        {
            if (IsCompiled)
            {
                return;
            }
            Statistics.Compilation.Start();
            try
            {
                _CompileTopology();
            }
            finally
            {
                Statistics.Compilation.Stop();
            }
        }

        private void _CompileTopology()
        {
            var indegrees = new Dictionary<LoadingNode, int>();
            var dependents = new Dictionary<LoadingNode, List<LoadingNode>>();
            var ready = new Queue<LoadingNode>();
            _ordered.Clear();
            foreach (var node in _nodes)
            {
                indegrees.Add(node, node.Dependencies.Count);
                dependents.Add(node, new List<LoadingNode>());
                if (node.Dependencies.Count == 0)
                {
                    ready.Enqueue(node);
                }
            }
            foreach (var node in _nodes)
            {
                foreach (var dependency in node.Dependencies)
                {
                    dependents[dependency].Add(node);
                }
            }
            while (ready.Count > 0)
            {
                var node = ready.Dequeue();
                _ordered.Add(node);
                foreach (var dependent in dependents[node])
                {
                    if (--indegrees[dependent] == 0)
                    {
                        ready.Enqueue(dependent);
                    }
                }
            }
            if (_ordered.Count != _nodes.Count)
            {
                throw new InvalidOperationException("Loading graph contains a dependency cycle.");
            }
            IsCompiled = true;
        }

        public void Start()
        {
            if (_started || IsInterrupted)
            {
                DELogger.Error(nameof(LoadingGraph), "A loading graph can only start once and cannot restart after interruption.");
                return;
            }
            Statistics.Total.Start();
            try
            {
                _Compile();
                _started = true;
                IsRunning = true;
                _preparing = true;
                Statistics.Preparation.Start();
                // 准备只遵循声明顺序，不等待任何节点的依赖或完成条件。
                foreach (var node in _nodes)
                {
                    if (!IsRunning)
                    {
                        break;
                    }
                    node.OnPrepare();
                }
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(LoadingGraph), "Loading preparation failed: " + exception);
                if (IsCompiled)
                {
                    Interrupt();
                }
                else
                {
                    IsInterrupted = true;
                    Statistics.Interrupted = true;
                    Statistics.Total.Stop();
                }
            }
            finally
            {
                _preparing = false;
                Statistics.StopPreparation();
                _RunInterruptHooks();
            }
        }

        public void Tick(Func<bool> isCurrent)
        {
            if (!IsRunning || _ticking || _preparing)
            {
                return;
            }
            _ticking = true;
            Statistics.Execution.Start();
            try
            {
                foreach (var node in _ordered)
                {
                    if (!IsRunning || !isCurrent())
                    {
                        return;
                    }
                    if (node.Completed || !node.CanStart())
                    {
                        continue;
                    }
                    if (!node.Started)
                    {
                        node.Start();
                    }
                    if (!IsRunning || !isCurrent())
                    {
                        return;
                    }
                    node.Poll();
                    if (!IsRunning || !isCurrent())
                    {
                        return;
                    }
                }
                IsCompleted = _ordered.TrueForAll(node => node.Completed);
                if (IsCompleted)
                {
                    Statistics.Completed = true;
                    IsRunning = false;
                    Statistics.StopExecution();
                    Statistics.Total.Stop();
                }
            }
            catch (Exception exception)
            {
                // 调度边界记录错误并停止推进，不能在下一帧将出错节点视作正常完成。
                DELogger.Error(nameof(LoadingGraph), "Loading execution failed: " + exception);
                Interrupt();
            }
            finally
            {
                _ticking = false;
                _RunInterruptHooks();
            }
        }

        public void Interrupt()
        {
            if (IsInterrupted || IsCompleted)
            {
                return;
            }
            Statistics.Total.Start();
            try
            {
                _Compile();
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(LoadingGraph), "Loading interruption could not compile the graph: " + exception);
                IsInterrupted = true;
                Statistics.Interrupted = true;
                IsRunning = false;
                Statistics.Total.Stop();
                return;
            }
            IsInterrupted = true;
            Statistics.Interrupted = true;
            IsRunning = false;
            _RunInterruptHooks();
        }

        private void _RunInterruptHooks()
        {
            if (!IsInterrupted || !IsCompiled || _interruptHooksHandled || _ticking || _preparing)
            {
                return;
            }
            // 等当前节点回调退栈后再分发，避免在实体清理阶段中重入并抢先销毁其所属空间。
            _interruptHooksHandled = true;
            Statistics.StopPreparation();
            Statistics.StopExecution();
            Statistics.Interruption.Start();
            try
            {
                foreach (var node in _ordered)
                {
                    node.OnInterrupt();
                }
            }
            catch (Exception exception)
            {
                CleanupFailed = true;
                DELogger.Error(nameof(LoadingGraph), "Loading interruption cleanup failed: " + exception);
                return;
            }
            finally
            {
                Statistics.StopInterruption();
                Statistics.Total.Stop();
            }
        }
    }
}
