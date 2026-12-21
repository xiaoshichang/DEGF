using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Assets.Scripts.DE.Client.Editor.Build
{
    [Serializable]
    internal sealed class BuildStep
    {
        public string name;
        public string[] deps;
        public string state = "pending";
        public double ms;
        public List<string> inputs = new();
        public List<string> outputs = new();
        public string error;
        [NonSerialized] public Action<BuildStep> Execute;
    }

    [Serializable]
    internal sealed class BuildGraph
    {
        public string project;
        public string ProjectDirectory { get; }
        public string platform;
        public string mode;
        public string started;
        public string log;
        public double ms;
        public List<BuildStep> steps = new();
        public string OutputDirectory { get; }
        public string BundleDirectory => Path.Combine(OutputDirectory, "AssetBundles", platform);
        private readonly string _logDirectory;

        public BuildGraph(string platform, string mode)
        {
            ProjectDirectory = Environment.GetEnvironmentVariable(AndroidBuild.SourceVariable)
                ?? Directory.GetParent(Application.dataPath).FullName;
            project = new DirectoryInfo(ProjectDirectory).Name;
            this.platform = platform;
            this.mode = mode;
            var start = DateTimeOffset.Now;
            started = start.ToString("yyyy-MM-dd HH:mm:ss zzz");
            var build = Path.Combine(ProjectDirectory, "Builds",
                $"{platform}-{mode}-{Application.productName}-{start:yyyyMMdd-HHmmss-ffffff}");
            _logDirectory = Path.Combine(build, "log");
            OutputDirectory = Path.Combine(build, "output");
        }

        public BuildStep PreparePlatform(BuildTarget target)
        {
            return Add("准备平台", step =>
            {
                step.inputs.AddRange(new[] { Application.dataPath, EditorApplication.applicationPath, Application.unityVersion, target.ToString(), mode });
                var group = BuildPipeline.GetBuildTargetGroup(target);
                if (!BuildPipeline.IsBuildTargetSupported(group, target))
                {
                    throw new BuildFailedException("Missing Unity build support: " + target);
                }
                if (EditorUserBuildSettings.activeBuildTarget != target &&
                    (target == BuildTarget.Android || Application.isBatchMode || !EditorUserBuildSettings.SwitchActiveBuildTarget(group, target)))
                {
                    throw new BuildFailedException("Cannot activate build target: " + target);
                }
                step.outputs.Add(EditorUserBuildSettings.activeBuildTarget.ToString());
            });
        }

        // 只允许引用本图中已经声明的节点，声明顺序天然是拓扑序。
        public BuildStep Add(string name, Action<BuildStep> execute, params BuildStep[] dependencies)
        {
            if (steps.Any(s => s.name == name) || dependencies.Any(d => !steps.Contains(d)))
            {
                throw new ArgumentException("Invalid build dependency or duplicate step: " + name);
            }

            var step = new BuildStep { name = name, deps = dependencies.Select(d => d.name).ToArray(), Execute = execute };
            steps.Add(step);
            return step;
        }

        public void Run()
        {
            var clock = Stopwatch.StartNew();
            Directory.CreateDirectory(_logDirectory);
            Directory.CreateDirectory(OutputDirectory);
            var path = Path.Combine(_logDirectory, "BuildReport.html");
            var template = File.ReadAllText(Path.Combine(Application.dataPath, "DEFramework/Scripts/DE.Client.Editor/Editor/Build/BuildReport.html"));
            log = Application.isBatchMode ? Application.consoleLogPath : null;
            void WriteReport()
            {
                ms = clock.Elapsed.TotalMilliseconds;
                var json = JsonUtility.ToJson(this).Replace("<", "\\u003c");
                File.WriteAllText(path, template.Replace("__DEGF_DATA__", json));
            }

            BuildStep failed = null;
            try
            {
                foreach (var step in steps)
                {
                    var blocked = step.deps.Where(name => steps.First(s => s.name == name).state != "ok").ToArray();
                    if (failed != null || blocked.Length > 0)
                    {
                        step.state = "skipped";
                        step.error = blocked.Length > 0 ? "依赖未完成：" + string.Join("、", blocked) : "构建已因 " + failed.name + " 失败而停止";
                        continue;
                    }

                    step.state = "running";
                    // Unity 进程异常退出时保留最后进入的节点和此前已完成的步骤。
                    WriteReport();
                    var timer = Stopwatch.StartNew();
                    var errors = new List<string>();
                    void RecordError(string message, string stack, LogType type)
                    {
                        if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                        {
                            errors.Add(message);
                        }
                    }
                    Application.logMessageReceived += RecordError;
                    try
                    {
                        step.Execute(step);
                        step.state = "ok";
                    }
                    catch (Exception exception)
                    {
                        step.state = "failed";
                        step.error = exception.ToString();
                        foreach (var message in errors.Distinct())
                        {
                            if (!step.error.Contains(message))
                            {
                                step.error += "\n" + message;
                            }
                        }
                        failed = step;
                    }
                    finally
                    {
                        Application.logMessageReceived -= RecordError;
                        step.ms = timer.Elapsed.TotalMilliseconds;
                    }
                }
            }
            finally
            {
                if (Application.isBatchMode)
                {
                    log = Path.Combine(_logDirectory, "Unity.log");
                }
                WriteReport();
                Debug.Log("DEGF build report: " + path);
                if (Application.isBatchMode)
                {
                    using var source = File.Open(Application.consoleLogPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var destination = File.Create(log);
                    source.CopyTo(destination);
                }
            }
            if (failed != null)
            {
                throw new BuildFailedException(failed.name + "\n" + failed.error);
            }
        }
    }
}
