using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Asset
{
    public enum AssetProviderMode
    {
        AssetDatabase = 0,
        AssetBundle = 1,
    }

    public abstract class AssetProvider
    {
        public abstract AssetProviderMode Mode { get; }

        public virtual void Init()
        {
        }

        public virtual void UnInit()
        {
        }

        public abstract void LoadAsync(AssetLoadHandle handle);

        public abstract void WaitForCompletion(AssetLoadHandle handle);

        public virtual void Release(AssetLoadHandle handle)
        {
        }
    }

    public static class AssetPathUtility
    {
        public const string AssetBundleName = "degf_client_assets";
        public const string AssetBundleRootDirectoryName = "Asb";
        private const string AssetDatabaseRootPrefix = "Assets/";
        private const string AssetBundleRootMarker = "/Asb/";

        public static string NormalizeLogicalAssetPath(string assetPath)
        {
            if (string.IsNullOrWhiteSpace(assetPath))
            {
                return string.Empty;
            }

            var normalizedPath = assetPath.Replace('\\', '/').Trim();
            if (normalizedPath.StartsWith("./", StringComparison.Ordinal))
            {
                normalizedPath = normalizedPath.Substring(2);
            }

            if (normalizedPath.StartsWith(AssetDatabaseRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                normalizedPath = normalizedPath.Substring(AssetDatabaseRootPrefix.Length);
            }

            return normalizedPath;
        }

        public static string ToAssetDatabasePath(string logicalAssetPath)
        {
            var normalizedLogicalPath = NormalizeLogicalAssetPath(logicalAssetPath);
            if (string.IsNullOrEmpty(normalizedLogicalPath))
            {
                return string.Empty;
            }

            return AssetDatabaseRootPrefix + normalizedLogicalPath;
        }

        public static bool IsBundleCandidatePath(string assetDatabasePath)
        {
            if (string.IsNullOrWhiteSpace(assetDatabasePath))
            {
                return false;
            }

            var normalizedPath = assetDatabasePath.Replace('\\', '/');
            if (!normalizedPath.StartsWith(AssetDatabaseRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return !normalizedPath.StartsWith("Assets/StreamingAssets/", StringComparison.OrdinalIgnoreCase)
                && normalizedPath.IndexOf(AssetBundleRootMarker, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        public static string PackagedRoot => Path.Combine(
            Application.platform == RuntimePlatform.Android ? Application.persistentDataPath : Application.streamingAssetsPath, "DEGF");

        public static string GetStreamingAssetBundleRootDirectory()
        {
            if (Application.isEditor)
            {
                var builds = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds");
                if (!Directory.Exists(builds))
                {
                    return null;
                }
                var platform = GetRuntimePlatformDirectoryName();
                // 跳过尚未生成资源包的构建，完整打包和单独构建资源都可供编辑器使用。
                return Directory.EnumerateDirectories(builds, $"{platform}-*-{Application.productName}-*")
                    .OrderByDescending(Directory.GetCreationTimeUtc)
                    .Select(directory => Path.Combine(directory, "output", "AssetBundles"))
                    .FirstOrDefault(root => File.Exists(Path.Combine(root, platform, AssetBundleName)));
            }
            var root = Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.WindowsPlayer
                ? PackagedRoot : Application.streamingAssetsPath;
            return Path.Combine(root, AssetBundleRootDirectoryName);
        }

        public static string GetStreamingAssetBundlePlatformDirectory()
        {
            var root = GetStreamingAssetBundleRootDirectory();
            return root == null ? null : Path.Combine(root, GetRuntimePlatformDirectoryName());
        }

        public static string GetStreamingAssetBundlePath()
        {
            var directory = GetStreamingAssetBundlePlatformDirectory();
            return directory == null ? null : Path.Combine(directory, AssetBundleName);
        }

        public static string GetRuntimePlatformDirectoryName()
        {
            switch (Application.platform)
            {
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.WindowsPlayer:
                    return "Windows";
                case RuntimePlatform.IPhonePlayer:
                    return "iOS";
                case RuntimePlatform.Android:
                    return "Android";
                default:
                    return "Windows";
            }
        }
    }
}
