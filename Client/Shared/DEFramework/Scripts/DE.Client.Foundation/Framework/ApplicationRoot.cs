using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Client.UI;
using DE.Client.Entities;
using DE.Share.DataFramework;
using DE.Share.DataFramework.DataProvider;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using UnityEngine.Networking;

namespace Assets.Scripts.DE.Client.Framework
{


    public class ApplicationRoot : MonoBehaviour
    {
        [SerializeField, Tooltip("配置表目录；相对路径以 Application.dataPath 为基准，也支持绝对路径。")]
        private string _DataRoot = "StreamingAssets/Excel";

        [SerializeField]
        private string _LoginUrl = "http://127.0.0.1:4100/api/auth";

        private bool _DataRuntimeInitialized;

        public static void RegisterGameplay(Assembly assembly, Func<GameInstance> factory)
        {
            if (assembly == null)
            {
                throw new ArgumentNullException(nameof(assembly));
            }

            if (factory == null)
            {
                throw new ArgumentNullException(nameof(factory));
            }

            if (_GameInstanceFactory != null)
            {
                throw new InvalidOperationException("Gameplay is already registered.");
            }

            _RegisteredGameplayAssembly = assembly;
            _GameInstanceFactory = factory;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetGameplayRegistration()
        {
            _RegisteredGameplayAssembly = null;
            _GameInstanceFactory = null;
            ClientEntityFactory.Reset();
        }

        private void _CollectAssemblies()
        {
            if (_RegisteredGameplayAssembly == null || _GameInstanceFactory == null)
            {
                throw new InvalidOperationException(
                    "Gameplay has not been registered. Call ApplicationRoot.RegisterGameplay before Awake.");
            }

            _Assemblies.Clear();
            _Assemblies.Add(typeof(ApplicationRoot).Assembly);

            if (!_Assemblies.Contains(_RegisteredGameplayAssembly))
            {
                _Assemblies.Add(_RegisteredGameplayAssembly);
            }

            DELogger.Info("ApplicationRoot", $"{_Assemblies.Count} assemblies collected.");
        }

        private void _InitLogger()
        {
            var clientID = Application.productName + DateTime.Now.ToString("_yyyyMMdd_HHmmss");
            DELogger.Init(clientID, null);
            DELogger.Info($"DELogger initialized, log dir: {DELogger.LogDirectory}, log file: {DELogger.FileName}");
        }

        private void _UninitLogger()
        {
            if (!DELogger.IsInitialized())
            {
                return;
            }

            DELogger.Uninit();
        }

        private void _InitGameInstance()
        {
            _GameInstance = _GameInstanceFactory();
            if (_GameInstance == null)
            {
                throw new InvalidOperationException("GameInstance factory returned null.");
            }

            GameInstance.Instance = _GameInstance;
            _GameInstance.Init();
        }

        private void _InitCameraModule()
        {
            _CameraModule = new CameraModule();
            _CameraModule.Init(Camera.main);
            CameraModule.Instance = _CameraModule;
        }

        /// <summary>UI 就绪后初始化应用级输入，供后续玩法系统申请动作实例。</summary>
        private void _InitInputModule()
        {
            _InputModule = new InputModule();
            _InputModule.Init(_UIModule);
            InputModule.Instance = _InputModule;
        }

        /// <summary>玩法系统清理后释放应用输入资源，随后才能关闭 UIModule。</summary>
        private void _UninitInputModule()
        {
            _InputModule?.UnInit();
            _InputModule = null;
            InputModule.Instance = null;
        }

        private void _UninitCameraModule()
        {
            _CameraModule?.UnInit();
            _CameraModule = null;
            CameraModule.Instance = null;
        }

        private void _InitDataRuntime()
        {
            DataRuntime.Initialize(() => new ExcelDataProvider());
            _DataRuntimeInitialized = true;
            var directory = Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.WindowsPlayer
                ? Path.Combine(AssetPathUtility.PackagedRoot, "Excel")
                : Path.Combine(Application.dataPath, _DataRoot);
            DataRuntime.SetRootDirectory(Path.GetFullPath(directory));
        }

        private void _UninitDataRuntime()
        {
            if (!_DataRuntimeInitialized)
            {
                return;
            }
            DataRuntime.Shutdown();
            _DataRuntimeInitialized = false;
        }

        private void _InitNetworkModule()
        {
            _NetworkModule = new NetworkModule();
            _NetworkModule.Init();
            NetworkModule.Instance = _NetworkModule;
        }

        private void _InitAuthModule()
        {
            ClientEntityFactory.DiscoverEntityTypes(_RegisteredGameplayAssembly);
            _AuthModule = new AuthModule { LoginUrl = _LoginUrl };
            _AuthModule.Init();
            _AuthModule.ReturnToLoginRequested += _ReturnToLogin;
            AuthModule.Instance = _AuthModule;
        }

        private void _UninitGameInstance()
        {
            _GameInstance?.UnInit();
            _GameInstance = null;
            GameInstance.Instance = null;
        }

        private void _UninitNetworkModule()
        {
            if (_NetworkModule == null)
            {
                return;
            }

            _NetworkModule.UnInit();
            _NetworkModule = null;
            NetworkModule.Instance = null;
        }

        private void _UninitAuthModule()
        {
            if (_AuthModule == null)
            {
                return;
            }

            _AuthModule.ReturnToLoginRequested -= _ReturnToLogin;
            _AuthModule.UnInit();
            _AuthModule = null;
            AuthModule.Instance = null;
            ClientEntityFactory.Reset();
        }

        private void _InitUIModule()
        {
            _UIModule = new UIModule();
            _UIModule.Init();
            UIModule.Instance = _UIModule;
        }

        private void _UninitUIModule()
        {
            _UIModule?.UnInit();
            _UIModule = null;
            UIModule.Instance = null;
        }

        private void _InitAssetModule()
        {
            _AssetModule = new AssetModule();
            _AssetModule.Init();
            AssetModule.Instance = _AssetModule;
        }

        private void _UninitAssetModule()
        {
            _AssetModule?.UnInit();
            _AssetModule = null;
            AssetModule.Instance = null;
        }

        private void _InitGMModule()
        {
            _GMModule = new GMModule();
            _GMModule.Init(_Assemblies);
            GMModule.Instance = _GMModule;
        }

        private void _UninitGMModule()
        {
            _GMModule?.UnInit();
            _GMModule = null;
        }

        void Awake()
        {
            _InitLogger();
            DELogger.Info("ApplicationRoot Awake");

            _CollectAssemblies();
            if (Application.platform == RuntimePlatform.Android)
            {
                StartCoroutine(_ExtractAndroidFiles());
                return;
            }
            _InitModules();
        }

        // APK 内的 StreamingAssets 是 URL。先释放本次构建清单中的文件，再启动同步读取文件的模块。
        private IEnumerator _ExtractAndroidFiles()
        {
            var source = Application.streamingAssetsPath + "/DEGF/";
            using var index = UnityWebRequest.Get(source + "files.txt");
            yield return index.SendWebRequest();
            if (index.result != UnityWebRequest.Result.Success)
            {
                DELogger.Error(nameof(ApplicationRoot), index.url + ": " + index.error);
                yield break;
            }
            foreach (var path in index.downloadHandler.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var destination = Path.Combine(AssetPathUtility.PackagedRoot, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                using var request = new UnityWebRequest(source + path, UnityWebRequest.kHttpVerbGET);
                request.downloadHandler = new DownloadHandlerFile(destination) { removeFileOnAbort = true };
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    DELogger.Error(nameof(ApplicationRoot), request.url + ": " + request.error);
                    yield break;
                }
            }
            _InitModules();
        }

        private void _InitModules()
        {
            _InitDataRuntime();
            QualityModule.Instance = QualityModule.Create();
            _InitAssetModule();
            _InitUIModule();
            _InitInputModule();
            _InitNetworkModule();
            _InitAuthModule();
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _InitGMModule();
#endif
            _InitCameraModule();
            _InitGameInstance();
        }

        // Use this for initialization
        void Start()
        {
        }

        // Update is called once per frame
        void Update()
        {
            _NetworkModule?.TickIncoming();
            try
            {
                _AuthModule?.Tick();
            }
            catch (Exception exception)
            {
                // 业务流程失败后停止应用更新，避免推进部分清理或部分初始化的世界。
                enabled = false;
                DELogger.Error(nameof(ApplicationRoot), "Auth update failed: " + exception);
                return;
            }
            _InputModule?.Update();
            _GameInstance?.Update();
            _NetworkModule?.TickOutgoing();
        }

        /// <summary>业务在网络回调退栈后通知返回登录；应用只执行世界清理和重建，不维护流程状态。</summary>
        private void _ReturnToLogin()
        {
            _UninitGameInstance();
            _UIModule.ClearPanels();
            _AuthModule.CompleteReturnToLogin();
            _InitGameInstance();
        }

        private void LateUpdate()
        {
            _CameraModule?.LateUpdate();
        }

        /// <summary>退出应用或 Play 时，在 Unity 销毁各资源根节点前按依赖顺序清理应用。</summary>
        private void OnApplicationQuit()
        {
            _UninitApplication();
        }

        /// <summary>场景对象被独立销毁时同样释放持有资源；正常释放后的模块引用已置空。</summary>
        private void OnDestroy()
        {
            _UninitApplication();
        }

        private void _UninitApplication()
        {
            try
            {
                _UninitGameInstance();
                _UninitCameraModule();
                _UninitGMModule();
                _UninitAuthModule();
                _UninitNetworkModule();
                _UninitInputModule();
                _UninitUIModule();
                _UninitAssetModule();
                QualityModule.Instance = null;
                _UninitDataRuntime();
                _UninitLogger();
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(ApplicationRoot), "Application cleanup failed: " + exception);
                return;
            }
        }


        private static Assembly _RegisteredGameplayAssembly;
        private static Func<GameInstance> _GameInstanceFactory;
        private List<Assembly> _Assemblies = new List<Assembly>();
        private UIModule _UIModule;
        private AssetModule _AssetModule;
        private NetworkModule _NetworkModule;
        private AuthModule _AuthModule;
        private GameInstance _GameInstance;
        private GMModule _GMModule;
        private CameraModule _CameraModule;
        private InputModule _InputModule;
    }
}
