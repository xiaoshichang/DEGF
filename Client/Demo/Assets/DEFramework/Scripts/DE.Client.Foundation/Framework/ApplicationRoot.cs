using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Core;
using Assets.Scripts.DE.Client.Network;
using Assets.Scripts.DE.Client.UI;
using DE.Client.Entities;
using DE.Share.DataFramework;
using DE.Share.DataFramework.DataProvider;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{


    public class ApplicationRoot : MonoBehaviour
    {
        [SerializeField, Tooltip("配置表目录；相对路径以 Application.dataPath 为基准，也支持绝对路径。")]
        private string _DataRoot = "../../../Data/Excel";

        private bool _DataRuntimeInitialized;
        private bool _ShuttingDown;
        private bool _ReturnToLoginPending;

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

        private void _InitCameraSystem()
        {
            _CameraSystem = new CameraSystem();
            _CameraSystem.Init(Camera.main);
            CameraSystem.Instance = _CameraSystem;
        }

        private void _UninitCameraSystem()
        {
            _CameraSystem?.UnInit();
            _CameraSystem = null;
            CameraSystem.Instance = null;
        }

        private void _InitDataRuntime()
        {
            DataRuntime.Initialize(() => new ExcelDataProvider());
            _DataRuntimeInitialized = true;
            DataRuntime.SetRootDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, _DataRoot)));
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

        private void _InitNetworkManager()
        {
            _NetworkManager = new NetworkManager();
            _NetworkManager.Init();
            NetworkManager.Instance = _NetworkManager;
        }

        private void _InitAuthSystem()
        {
            ClientEntityFactory.DiscoverEntityTypes(_RegisteredGameplayAssembly);
            _AuthSystem = new AuthSystem();
            _AuthSystem.Init();
            _AuthSystem.ReturnToLoginRequested += _QueueReturnToLogin;
            AuthSystem.Instance = _AuthSystem;
        }

        private void _UninitGameInstance()
        {
            _GameInstance?.UnInit();
            _GameInstance = null;
            GameInstance.Instance = null;
        }

        private void _UninitNetworkManager()
        {
            if (_NetworkManager == null)
            {
                return;
            }

            _NetworkManager.UnInit();
            _NetworkManager = null;
            NetworkManager.Instance = null;
        }

        private void _UninitAuthSystem()
        {
            if (_AuthSystem == null)
            {
                return;
            }

            _AuthSystem.UnInit();
            _AuthSystem = null;
            AuthSystem.Instance = null;
            ClientEntityFactory.Reset();
        }

        private void _InitUIManager()
        {
            _UIManager = new UIManager();
            _UIManager.Init();
            UIManager.Instance = _UIManager;
        }

        private void _UninitUIManager()
        {
            _UIManager?.UnInit();
            _UIManager = null;
            UIManager.Instance = null;
        }

        private void _InitAssetManager()
        {
            _AssetManager = new AssetManager();
            _AssetManager.Init();
            AssetManager.Instance = _AssetManager;
        }

        private void _UninitAssetManager()
        {
            _AssetManager?.UnInit();
            _AssetManager = null;
            AssetManager.Instance = null;
        }

        private void _InitGMSystem()
        {
            _GMSystem = new GMSystem();
            _GMSystem.Init(_Assemblies);
            GMSystem.Instance = _GMSystem;
        }

        private void _UninitGMSystem()
        {
            _GMSystem?.UnInit();
            _GMSystem = null;
        }

        void Awake()
        {
            _ShuttingDown = false;
            _InitLogger();
            DELogger.Info("ApplicationRoot Awake");

            _CollectAssemblies();
            _InitDataRuntime();
            _InitAssetManager();
            _InitUIManager();
            _InitNetworkManager();
            _InitAuthSystem();
            _InitGMSystem();
            _InitCameraSystem();
            _InitGameInstance();
        }

        // Use this for initialization
        void Start()
        {
        }

        // Update is called once per frame
        void Update()
        {
            _NetworkManager?.TickIncoming();
            _AuthSystem?.Tick();
            if (_ReturnToLoginPending && !_ShuttingDown)
            {
                _ReturnToLoginPending = false;
                try
                {
                    _UninitGameInstance();
                    _UIManager.ClearPanels();
                    _AuthSystem.CompleteReturnToLogin();
                    _InitGameInstance();
                }
                catch (Exception exception)
                {
                    // 保留失败阶段的状态，不再更新部分清理或部分初始化的世界，也不自动重试。
                    enabled = false;
                    DELogger.Error(nameof(ApplicationRoot), "Return to login failed: " + exception);
                    return;
                }
            }
            if (_GameInstance?.IsSessionEnding == false)
            {
                _GameInstance.Update();
            }
            _NetworkManager?.TickOutgoing();
        }

        private void _QueueReturnToLogin()
        {
            _ReturnToLoginPending = true;
        }

        private void LateUpdate()
        {
            _CameraSystem?.LateUpdate();
        }

        /// <summary>退出应用或 Play 时，在 Unity 销毁各资源根节点前按依赖顺序清理应用。</summary>
        private void OnApplicationQuit()
        {
            _UninitApplication();
        }

        /// <summary>场景对象被独立销毁时同样清理；退出流程已执行则不重复清理。</summary>
        private void OnDestroy()
        {
            _UninitApplication();
        }

        private void _UninitApplication()
        {
            if (_ShuttingDown)
            {
                return;
            }
            _ShuttingDown = true;
            try
            {
                _UninitGameInstance();
                _UninitCameraSystem();
                _UninitGMSystem();
                _UninitAuthSystem();
                _UninitNetworkManager();
                _UninitUIManager();
                _UninitAssetManager();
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
        private UIManager _UIManager;
        private AssetManager _AssetManager;
        private NetworkManager _NetworkManager;
        private AuthSystem _AuthSystem;
        private GameInstance _GameInstance;
        private GMSystem _GMSystem;
        private CameraSystem _CameraSystem;
    }
}
