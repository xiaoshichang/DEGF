using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Moba.Editor
{
    /// <summary>每次烘焙一个目录。只在报告里保存时间与来源，地图文件只包含确定性数据。</summary>
    [Serializable]
    internal sealed class LaneBakeReport
    {
        [Serializable]
        internal sealed class Artifact
        {
            public string path;
            public long bytes;
            public int count;
            public string sha256;
        }

        [Serializable]
        internal sealed class Step
        {
            public string id, name, status, error, reason;
            public double elapsedSeconds;
            public int radiusTicks = 0;
            public List<string> inputs = new();
            public List<Artifact> outputs = new();
            public List<string> warnings = new();
        }

        public string runId, scene, unity, started, ended, firstFailure, directory, publication;
        public string inputHash, parameters;
        public double elapsedSeconds;
        public int warningCount, errorCount;
        public bool succeeded;
        public List<Step> steps = new();

        internal const string Root = "Library/Moba/LaneBake";
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Step _current;
        private static readonly string[] Names =
        {
            "场景提取", "定点量化", "原始地形合并", "外围收缩", "障碍扩张", "可行走区求差",
            "约束三角剖分", "拓扑构建", "通行校验", "布景与预览", "编码与回读", "发布"
        };

        internal static LaneBakeReport Start(string source)
        {
            var now = DateTime.UtcNow;
            var report = new LaneBakeReport
            {
                runId = now.ToString("yyyyMMdd-HHmmss-fffffff"),
                scene = source,
                unity = Application.unityVersion,
                started = now.ToString("O"),
                publication = "Unchanged",
                parameters = $"ticksPerMeter={NavPointScale}, curveErrorMeters={LaneContour.CurveError}"
            };
            report.directory = Root + "/" + report.runId;
            Directory.CreateDirectory(report.directory);
            for (int i = 0; i < Names.Length; ++i)
            {
                report.steps.Add(new Step { id = $"B{i + 1:D2}", name = Names[i], status = "Skipped", reason = "Not scheduled" });
            }
            report.Save();
            return report;
        }

        private const int NavPointScale = Moba.Battle.NavPoint.Scale;

        internal void SetRadii(int[] radii)
        {
            if (radii.Length == 0)
            {
                throw new InvalidDataException("Missing hero radii.");
            }
            steps.RemoveRange(3, 6);
            int index = 3;
            foreach (int radius in radii)
            {
                for (int i = 4; i <= 9; ++i)
                {
                    steps.Insert(index++, new Step { id = $"B{i:D2}", name = Names[i - 1], radiusTicks = radius,
                        status = "Skipped", reason = "Not scheduled" });
                }
            }
        }

        private int _next;

        internal void Run(int number, Action action, params string[] inputs)
        {
            _current = steps[_next++];
            if (_current.id != $"B{number:D2}")
            {
                throw new InvalidOperationException($"Unexpected bake step {number}.");
            }
            foreach (string name in inputs)
            {
                var paths = steps.Where(s => s.radiusTicks == 0 || _current.radiusTicks == 0 || s.radiusTicks == _current.radiusTicks)
                    .SelectMany(s => s.outputs).Where(o => Path.GetFileName(o.path) == name)
                    .Select(o => o.path.Substring(directory.Length + 1));
                _current.inputs.AddRange(paths.DefaultIfEmpty(name));
            }
            _current.reason = null;
            var timer = Stopwatch.StartNew();
            try
            {
                action();
                _current.status = "Succeeded";
            }
            catch (Exception ex)
            {
                _current.status = "Failed";
                _current.error = ex.ToString();
                _current.reason = ex.Message;
                firstFailure = _current.id;
                errorCount++;
                foreach (var step in steps.Skip(_next))
                {
                    step.reason = $"Blocked by {firstFailure}";
                }
                throw;
            }
            finally
            {
                _current.elapsedSeconds = timer.Elapsed.TotalSeconds;
                Save();
            }
        }

        internal void Warn(string message)
        {
            _current.warnings.Add(message);
            warningCount++;
        }

        internal static string Digest(byte[] content)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(content)).Replace("-", "");
        }

        internal void Detail(string name, IEnumerable<string> content)
        {
            int count = 0;
            string folder = _current.radiusTicks == 0 ? directory : $"{directory}/r{_current.radiusTicks}";
            Directory.CreateDirectory(folder);
            string path = folder + "/" + name;
            try
            {
                using var file = File.CreateText(path);
                foreach (string line in content)
                {
                    file.WriteLine(line);
                    count++;
                }
            }
            finally
            {
                if (File.Exists(path))
                {
                    Record(path, count);
                }
            }
        }

        internal void Record(string path, int count = 1)
        {
            var bytes = File.ReadAllBytes(path);
            var output = new Artifact { path = path, count = count, bytes = bytes.LongLength, sha256 = Digest(bytes) };
            _current.outputs.Add(output);
            if (_current.id == "B01")
            {
                inputHash = Digest(System.Text.Encoding.UTF8.GetBytes(string.Concat(_current.outputs.Select(o => o.sha256))));
            }
        }

        internal void Finish()
        {
            elapsedSeconds = _clock.Elapsed.TotalSeconds;
            ended = DateTime.UtcNow.ToString("O");
            succeeded = (publication == "Published" || publication == "Preview") && errorCount == 0;
            Save();
            Debug.Log($"Lane Bake {publication} ({elapsedSeconds:F4}s) {directory}/report.json");
        }

        private void Save() => File.WriteAllText(directory + "/report.json", JsonUtility.ToJson(this, true));
    }

    internal sealed class LaneBakeReportView
    {
        private readonly LaneBakeReport _report;
        private Vector2 _scroll;
        private readonly HashSet<string> _open = new();

        internal LaneBakeReportView()
        {
            if (!Directory.Exists(LaneBakeReport.Root))
            {
                return;
            }
            var path = Directory.EnumerateDirectories(LaneBakeReport.Root)
                .OrderByDescending(p => p, StringComparer.Ordinal)
                .Select(dir => Path.Combine(dir, "report.json")).FirstOrDefault(File.Exists);
            if (path == null)
            {
                return;
            }
            _report = JsonUtility.FromJson<LaneBakeReport>(File.ReadAllText(path));
            foreach (var step in _report.steps.Where(s => s.status == "Failed"))
            {
                _open.Add(Key(step));
            }
        }

        private static void Locate(string message)
        {
            int index = message.IndexOf("/Regions[", StringComparison.Ordinal);
            if (index < 0)
            {
                return;
            }
            string path = message.Substring(index).Split(' ')[0];
            if (!GUILayout.Button("定位 " + path))
            {
                return;
            }
            Transform item = GameObject.Find("/Regions")?.transform;
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(message.Substring(index), @"\[(\d+)\]"))
            {
                if (match.Index < 10)
                {
                    continue;
                }
                int child = int.Parse(match.Groups[1].Value);
                if (!item || child >= item.childCount)
                {
                    break;
                }
                item = item.GetChild(child);
            }
            if (item)
            {
                Selection.activeGameObject = item.gameObject;
            }
        }

        private static string Key(LaneBakeReport.Step step) => step.radiusTicks == 0 ? step.id :
            $"{step.id}  R={step.radiusTicks / (decimal)Moba.Battle.NavPoint.Scale} m";

        internal void Draw()
        {
            if (_report == null)
            {
                EditorGUILayout.HelpBox("暂无报告。预览或烘焙后可在这里查看。", MessageType.Info);
                return;
            }
            var r = _report;
            string result = r.succeeded ? (r.publication == "Preview" ? "预览完成" : "已发布") : $"失败于 {r.firstFailure} · {r.publication}";
            GUILayout.Label($"{result}    {r.elapsedSeconds:F3} 秒    {r.warningCount} 个警告    {r.errorCount} 个错误", EditorStyles.boldLabel);
            if (GUILayout.Button("打开报告目录"))
            {
                EditorUtility.RevealInFinder(r.directory + "/report.json");
            }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var step in r.steps)
            {
                string key = Key(step);
                string status = step.status switch { "Succeeded" => "成功", "Failed" => "失败", _ => "跳过" };
                var title = $"{key}  {step.name}  {status}  {step.elapsedSeconds:F4} 秒";
                if (step.warnings.Count != 0)
                {
                    title += $"  {step.warnings.Count} 个警告";
                }
                if (!EditorGUILayout.Foldout(_open.Contains(key), title, true))
                {
                    _open.Remove(key);
                    continue;
                }
                _open.Add(key);
                if (!string.IsNullOrEmpty(step.reason))
                {
                    EditorGUILayout.HelpBox(step.reason, step.status == "Failed" ? MessageType.Error : MessageType.Info);
                    Locate(step.reason);
                }
                foreach (var warning in step.warnings)
                {
                    EditorGUILayout.HelpBox(warning, MessageType.Warning);
                }
                foreach (var input in step.inputs)
                {
                    string file = r.directory + "/" + input;
                    if (File.Exists(file))
                    {
                        if (GUILayout.Button("输入   " + input))
                        {
                            EditorUtility.OpenWithDefaultApp(file);
                        }
                    }
                    else
                    {
                        GUILayout.Label("输入   " + input);
                    }
                }
                foreach (var file in step.outputs)
                {
                    if (GUILayout.Button($"输出   {Path.GetFileName(file.path)}   ×{file.count}   {file.bytes} bytes"))
                    {
                        EditorUtility.RevealInFinder(file.path);
                    }
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
