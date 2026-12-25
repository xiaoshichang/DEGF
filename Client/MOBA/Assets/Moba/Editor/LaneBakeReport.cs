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
                report.steps.Add(new Step { id = $"B{i + 1:D2}", name = Names[i], status = "Skipped", reason = "Not scheduled" });
            report.Save();
            return report;
        }

        private const int NavPointScale = Moba.Battle.NavPoint.Scale;

        internal void Run(int number, Action action, params string[] inputs)
        {
            _current = steps[number - 1];
            if (number >= 4 && number <= 9) _current.radiusTicks = LanePolygons.Radius;
            _current.inputs.AddRange(inputs);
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
                foreach (var step in steps.Skip(number)) step.reason = $"Blocked by {firstFailure}";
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
            string path = directory + "/" + name;
            using (var file = File.CreateText(path))
            {
                foreach (string line in content)
                {
                    file.WriteLine(line);
                    count++;
                }
            }
            Record(path, count);
        }

        internal void Record(string path, int count = 1)
        {
            var bytes = File.ReadAllBytes(path);
            var output = new Artifact { path = path, count = count, bytes = bytes.LongLength, sha256 = Digest(bytes) };
            _current.outputs.Add(output);
            if (_current.id == "B01") inputHash = output.sha256;
        }

        internal void Finish()
        {
            elapsedSeconds = _clock.Elapsed.TotalSeconds;
            ended = DateTime.UtcNow.ToString("O");
            succeeded = (publication == "Published" || publication == "Preview") && errorCount == 0;
            Save();
            Debug.Log($"Lane Bake {publication} ({elapsedSeconds:F4}s) {directory}/report.json");
            if (!Application.isBatchMode) LaneBakeWindow.ShowReport(this);
        }

        private void Save() => File.WriteAllText(directory + "/report.json", JsonUtility.ToJson(this, true));
    }

    internal sealed class LaneBakeWindow : EditorWindow
    {
        private LaneBakeReport _report;
        private Vector2 _scroll;
        private readonly HashSet<string> _open = new();

        [MenuItem("MOBA/Lane/Latest Bake Report")]
        private static void Latest()
        {
            if (!Directory.Exists(LaneBakeReport.Root)) throw new FileNotFoundException("Bake Lane first.");
            string path = Directory.GetFiles(LaneBakeReport.Root, "report.json", SearchOption.AllDirectories)
                .OrderByDescending(p => p, StringComparer.Ordinal).First();
            ShowReport(JsonUtility.FromJson<LaneBakeReport>(File.ReadAllText(path)));
        }

        internal static void ShowReport(LaneBakeReport report)
        {
            var window = GetWindow<LaneBakeWindow>("Lane Bake");
            window._report = report;
            window._open.Clear();
            window._open.Add(report.firstFailure);
            window.Repaint();
        }

        private static void Locate(string message)
        {
            int index = message.IndexOf("/Regions[", StringComparison.Ordinal);
            if (index < 0) return;
            string path = message.Substring(index).Split(' ')[0];
            if (!GUILayout.Button("Locate " + path)) return;
            Transform item = GameObject.Find("/Regions")?.transform;
            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(message.Substring(index), @"\[(\d+)\]"))
            {
                if (match.Index < 10) continue;
                int child = int.Parse(match.Groups[1].Value);
                if (!item || child >= item.childCount) break;
                item = item.GetChild(child);
            }
            if (item) Selection.activeGameObject = item.gameObject;
        }

        private void OnGUI()
        {
            if (_report == null)
            {
                if (GUILayout.Button("Latest Bake Report")) Latest();
                return;
            }
            var r = _report;
            GUILayout.Label($"{r.runId}  {r.publication}  {r.elapsedSeconds:F4}s  warnings {r.warningCount}  errors {r.errorCount}");
            if (GUILayout.Button("Open report folder")) EditorUtility.RevealInFinder(r.directory + "/report.json");
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            foreach (var step in r.steps)
            {
                var title = $"{step.id}  {step.name}  {step.status}  {step.elapsedSeconds:F5}s  ({step.warnings.Count} warnings)";
                if (!EditorGUILayout.Foldout(_open.Contains(step.id), title, true))
                {
                    _open.Remove(step.id);
                    continue;
                }
                _open.Add(step.id);
                if (!string.IsNullOrEmpty(step.reason))
                {
                    EditorGUILayout.HelpBox(step.reason, MessageType.Info);
                    Locate(step.reason);
                }
                foreach (var warning in step.warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
                foreach (var input in step.inputs)
                {
                    string file = r.directory + "/" + input;
                    if (File.Exists(file))
                    {
                        if (GUILayout.Button("Input   " + input)) EditorUtility.OpenWithDefaultApp(file);
                    }
                    else GUILayout.Label("Input   " + input);
                }
                foreach (var file in step.outputs)
                {
                    if (GUILayout.Button($"Output   {Path.GetFileName(file.path)}   ×{file.count}   {file.bytes} bytes"))
                        EditorUtility.RevealInFinder(file.path);
                }
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
