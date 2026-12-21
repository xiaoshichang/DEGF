using System;
using System.Diagnostics;
using System.IO;

namespace Assets.Scripts.DE.Client.Editor.Build
{
    // 菜单和 BAT 共用启动入口，只有独立工程的 Unity 进程使用 Android 目标。
    internal static class AndroidBuild
    {
        internal const string SourceVariable = "DEGF_ANDROID_SOURCE";
        private const string Entry = "Assets.Scripts.DE.Client.Editor.Build.ClientBuilder.";

#if UNITY_EDITOR
        internal static void Launch(string method)
        {
            string project = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
            int result = Run(UnityEditor.EditorApplication.applicationPath, project, method);
            if (result != 0)
                throw new UnityEditor.Build.BuildFailedException($"Android build exited with code {result}.");
        }
#else
        // dotnet run --file 直接编译此文件，不需要在主工程中启动第二个 Unity。
        private static int Main(string[] args) => Run(args[0], Path.GetFullPath(args[1]), args[2]);
#endif

        private static int Run(string unity, string project, string method)
        {
            var source = new DirectoryInfo(project);
            string workspace = Path.Combine(source.Parent!.FullName, ".local", "Android", source.Name);
            Directory.CreateDirectory(workspace);
            using var buildLock = File.Open(Path.Combine(workspace, "build.lock"), FileMode.OpenOrCreate,
                FileAccess.Write, FileShare.None);
            foreach (string name in new[] { "Assets", "Packages", "ProjectSettings" })
                CopyDirectory(Path.Combine(source.FullName, name), Path.Combine(workspace, name));

            string log = Path.Combine(workspace, "Unity.log");
            var start = new ProcessStartInfo
            {
                FileName = unity,
                Arguments = $"-batchmode -quit -projectPath \"{workspace}\" -buildTarget android " +
                    $"-executeMethod {Entry}{method} -logFile \"{log}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            start.EnvironmentVariables[SourceVariable] = source.FullName;
#if UNITY_EDITOR
            UnityEngine.Debug.Log("Android build log: " + log);
#else
            Console.WriteLine("Android build log: " + log);
#endif
            using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start Unity.");
            process.WaitForExit();
            return process.ExitCode;
        }

        // 展开共享源码链接。只在独立工程的三个输入目录里清理过期条目，保留 Android 导入缓存。
        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(destination))
                if (!File.Exists(Path.Combine(source, Path.GetFileName(file))))
                    File.Delete(file);
            foreach (string dir in Directory.GetDirectories(destination))
                if (!Directory.Exists(Path.Combine(source, Path.GetFileName(dir))))
                    Directory.Delete(dir, true);
            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            foreach (string dir in Directory.GetDirectories(source))
                CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }
    }
}
