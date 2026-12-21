using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Editor.Build;
using UnityEditor;

namespace Assets.Scripts.DE.Client.Editor.Asset
{
    public static class AssetEditorMenu
    {
        private const string RootMenu = "DEGF/Asset/";
        private const string BuildWindowsMenu = RootMenu + "Build AssetBundle/Windows";
        private const string BuildIosMenu = RootMenu + "Build AssetBundle/iOS";
        private const string UseAssetDatabaseMenu = RootMenu + "Provider/Use AssetDatabase";
        private const string UseAssetBundleMenu = RootMenu + "Provider/Use AssetBundle";

        [MenuItem(BuildWindowsMenu)]
        public static void BuildWindowsAssetBundle()
        {
            AssetBundleBuilder.Build(BuildTarget.StandaloneWindows64, "Windows");
        }

        [MenuItem(RootMenu + "Build AssetBundle/Android")]
        public static void BuildAndroidAssetBundle()
        {
            AndroidBuild.Launch(nameof(ClientBuilder.BuildAndroidAssetBundle));
        }

        [MenuItem(BuildIosMenu)]
        public static void BuildIosAssetBundle()
        {
            AssetBundleBuilder.Build(BuildTarget.iOS, "iOS");
        }

        [MenuItem(UseAssetDatabaseMenu)]
        public static void UseAssetDatabaseProvider()
        {
            AssetModule.SetConfiguredProviderMode(AssetProviderMode.AssetDatabase);
            if (AssetModule.Instance != null)
            {
                AssetModule.Instance.SetProviderMode(AssetProviderMode.AssetDatabase);
            }

            _RefreshProviderMenuState();
        }

        [MenuItem(UseAssetBundleMenu)]
        public static void UseAssetBundleProvider()
        {
            AssetModule.SetConfiguredProviderMode(AssetProviderMode.AssetBundle);
            if (AssetModule.Instance != null)
            {
                AssetModule.Instance.SetProviderMode(AssetProviderMode.AssetBundle);
            }

            _RefreshProviderMenuState();
        }

        [MenuItem(UseAssetDatabaseMenu, true)]
        public static bool ValidateUseAssetDatabaseProvider()
        {
            _RefreshProviderMenuState();
            return true;
        }

        [MenuItem(UseAssetBundleMenu, true)]
        public static bool ValidateUseAssetBundleProvider()
        {
            _RefreshProviderMenuState();
            return true;
        }

        private static void _RefreshProviderMenuState()
        {
            var providerMode = AssetModule.GetConfiguredProviderMode();
            Menu.SetChecked(UseAssetDatabaseMenu, providerMode == AssetProviderMode.AssetDatabase);
            Menu.SetChecked(UseAssetBundleMenu, providerMode == AssetProviderMode.AssetBundle);
        }
    }
}
