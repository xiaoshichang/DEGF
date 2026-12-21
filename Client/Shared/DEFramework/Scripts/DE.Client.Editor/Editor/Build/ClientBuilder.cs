using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Editor.Asset;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Editor.Build
{
    public static class ClientBuilder
    {
#if UNITY_EDITOR_WIN && UNITY_ANDROID
        // 旧版原地打包可能让主工程停留在 Android。待编辑器完成加载或退出 Play 后再切回。
        [InitializeOnLoadMethod]
        private static void InitializeWindowsTarget()
        {
            if (!Application.isBatchMode)
                EditorApplication.update += RestoreWindowsTarget;
        }

        private static void RestoreWindowsTarget()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;
            EditorApplication.update -= RestoreWindowsTarget;
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                Debug.LogError("Unable to switch the editor to Windows x64.");
        }
#endif

        [MenuItem("DEGF/Build/Build Android Debug")]
        public static void BuildAndroidDebug() => Build(BuildTarget.Android, true);

        [MenuItem("DEGF/Build/Build Android Release")]
        public static void BuildAndroidRelease() => Build(BuildTarget.Android, false);

        [MenuItem("DEGF/Build/Build Windows Debug")]
        public static void BuildWindowsDebug() => Build(BuildTarget.StandaloneWindows64, true);

        [MenuItem("DEGF/Build/Build Windows Release")]
        public static void BuildWindowsRelease() => Build(BuildTarget.StandaloneWindows64, false);

        public static void BuildAndroidAssetBundle() => AssetBundleBuilder.Build(BuildTarget.Android, "Android");

        private static void Build(BuildTarget target, bool development)
        {
            bool android = target == BuildTarget.Android;
            if (android && !Application.isBatchMode)
            {
                AndroidBuild.Launch(development ? nameof(BuildAndroidDebug) : nameof(BuildAndroidRelease));
                return;
            }
            var graph = new BuildGraph(android ? "Android" : "Windows", development ? "Debug" : "Release");
            var data = Path.GetFullPath(Path.Combine(graph.ProjectDirectory, "..", "..", "Data", graph.project));
            var staging = Path.Combine(graph.OutputDirectory, "StreamingAssets");
            var output = Path.Combine(graph.OutputDirectory, Application.productName + (android ? ".apk" : ".exe"));
            var files = new Dictionary<string, string>();
            var options = new BuildPlayerOptions
            {
                target = target,
                locationPathName = output,
                options = BuildOptions.StrictMode | (development ? BuildOptions.Development | BuildOptions.AllowDebugging : BuildOptions.None)
            };

            var prepare = graph.PreparePlatform(target);

            var scenes = graph.Add("收集场景", step =>
            {
                step.inputs.Add("ProjectSettings/EditorBuildSettings.asset");
                options.scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                if (options.scenes.Length == 0)
                {
                    throw new BuildFailedException("No enabled scenes in Build Settings.");
                }
                step.outputs.AddRange(options.scenes);
            }, prepare);

            var tables = graph.Add("复制配置", step =>
            {
                void CopyFiles(string folder, string pattern)
                {
                    var source = Path.Combine(data, folder);
                    step.inputs.Add(source);
                    foreach (var file in Directory.EnumerateFiles(source, pattern, SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                    {
                        if (Path.GetFileName(file).StartsWith("~$", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        var path = Path.GetRelativePath(data, file).Replace('\\', '/');
                        step.inputs.Add(file);
                        var destination = Path.Combine(staging, path);
                        Directory.CreateDirectory(Path.GetDirectoryName(destination));
                        File.Copy(file, destination, true);
                        files.Add(path, destination);
                        step.outputs.Add(destination);
                    }
                }
                CopyFiles("Excel", "*.xlsx");
                if (step.outputs.Count == 0)
                {
                    throw new BuildFailedException("No Excel files in " + Path.Combine(data, "Excel"));
                }
                if (Directory.Exists(Path.Combine(data, "Json")))
                {
                    CopyFiles("Json", "*.json");
                }
            }, prepare);

            var bundle = AssetBundleBuilder.AddSteps(graph, target, prepare);

            var payload = graph.Add("生成随包清单", step =>
            {
                var bundleDirectory = graph.BundleDirectory;
                var path = Path.Combine(bundleDirectory, AssetPathUtility.AssetBundleName);
                files.Add($"Asb/{graph.platform}/{AssetPathUtility.AssetBundleName}", path);
                options.assetBundleManifestPath = Path.Combine(bundleDirectory, graph.platform + ".manifest");
                var index = Path.Combine(staging, "files.txt");
                step.inputs.AddRange(files.Values);
                File.WriteAllLines(index, files.Keys);
                files.Add("files.txt", index);
                step.outputs.Add(index);
                step.outputs.AddRange(files.Keys.Select(p => "StreamingAssets/DEGF/" + p));
            }, tables, bundle);

            var player = graph.Add("构建客户端", step =>
            {
                step.inputs.AddRange(options.scenes);
                step.inputs.Add(options.assetBundleManifestPath);
                step.inputs.AddRange(payload.outputs);
                step.inputs.AddRange(new[] { options.options.ToString(), android ? "IL2CPP · ARMv7 + ARM64" : "Mono · x64", output });
                BuildPlayer(options, files, step);
            }, scenes, payload);

            graph.Add("核对产物", step =>
            {
                step.inputs.Add(output);
                var file = new FileInfo(output);
                if (file.Length == 0)
                {
                    throw new BuildFailedException("Empty player: " + output);
                }
                step.outputs.Add($"{output} ({file.Length:N0} bytes)");
                using var apk = android ? ZipFile.OpenRead(output) : null;
                if (android)
                {
                    foreach (var abi in new[] { "armeabi-v7a", "arm64-v8a" })
                    {
                        foreach (var library in new[] { "libmain.so", "libunity.so", "libil2cpp.so" })
                        {
                            var path = $"lib/{abi}/{library}";
                            if (!(apk.GetEntry(path)?.Length > 0))
                            {
                                throw new BuildFailedException("Missing or empty Android library: " + path);
                            }
                            step.outputs.Add(path);
                        }
                    }
                }
                var data = Path.Combine(file.DirectoryName, Path.GetFileNameWithoutExtension(output) + "_Data", "StreamingAssets", "DEGF");
                foreach (var pair in files)
                {
                    step.inputs.Add(pair.Value);
                    var packaged = android ? "assets/DEGF/" + pair.Key : Path.Combine(data, pair.Key);
                    var size = android ? apk.GetEntry(packaged)?.Length : new FileInfo(packaged).Length;
                    if (size != new FileInfo(pair.Value).Length)
                    {
                        throw new BuildFailedException("Missing or incomplete streaming asset: " + packaged);
                    }
                    step.outputs.Add(packaged);
                }
            }, player);
            graph.Run();
        }

        private static void BuildPlayer(BuildPlayerOptions options, Dictionary<string, string> files, BuildStep step)
        {
            bool android = options.target == BuildTarget.Android;
            var named = android ? NamedBuildTarget.Android : NamedBuildTarget.Standalone;
            var backend = PlayerSettings.GetScriptingBackend(named);
            var http = PlayerSettings.insecureHttpOption;
            var arch = PlayerSettings.Android.targetArchitectures;
            bool aab = EditorUserBuildSettings.buildAppBundle;
            bool export = EditorUserBuildSettings.exportAsGoogleAndroidProject;
            try
            {
                var required = android ? ScriptingImplementation.IL2CPP : ScriptingImplementation.Mono2x;
                if (backend != required)
                {
                    PlayerSettings.SetScriptingBackend(named, required);
                }
                PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
                if (android)
                {
                    PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARMv7 | AndroidArchitecture.ARM64;
                    EditorUserBuildSettings.buildAppBundle = false;
                    EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
                }

                ClientStreamingAssets.Files = files;
                var report = BuildPipeline.BuildPlayer(options);
                var summary = report.summary;
                step.outputs.Add($"{summary.result} · {summary.totalSize:N0} bytes · {summary.totalWarnings} warnings · {summary.totalErrors} errors");
                if (summary.result != BuildResult.Succeeded)
                {
                    var errors = report.steps.SelectMany(s => s.messages)
                        .Where(m => m.type == LogType.Error || m.type == LogType.Exception || m.type == LogType.Assert)
                        .Select(m => m.content).Distinct();
                    throw new BuildFailedException(summary.result + "\n" + string.Join("\n", errors));
                }
                step.outputs.Add(summary.outputPath);
            }
            finally
            {
                ClientStreamingAssets.Files = null;
                if (android)
                {
                    EditorUserBuildSettings.exportAsGoogleAndroidProject = export;
                    EditorUserBuildSettings.buildAppBundle = aab;
                    PlayerSettings.Android.targetArchitectures = arch;
                }
                PlayerSettings.insecureHttpOption = http;
                if (PlayerSettings.GetScriptingBackend(named) != backend)
                {
                    PlayerSettings.SetScriptingBackend(named, backend);
                }
            }
        }
    }

    // 仅向本次 Player 构建添加文件，避免污染 Assets 和混入其他平台的构建缓存。
    internal sealed class ClientStreamingAssets : BuildPlayerProcessor
    {
        internal static Dictionary<string, string> Files;

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            if (Files == null)
            {
                return;
            }
            foreach (var file in Files)
            {
                context.AddAdditionalPathToStreamingAssets(file.Value, "DEGF/" + file.Key);
            }
        }
    }
}
