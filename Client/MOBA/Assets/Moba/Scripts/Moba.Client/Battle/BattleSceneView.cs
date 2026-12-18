using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.DataFramework;
using FixedNumerics;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace Moba.Client
{
    /// <summary>客户端持有地图、英雄视图与镜头。逻辑 XY 平面对应 Unity XZ 平面。</summary>
    internal sealed class BattleSceneView
    {
        // 单路沿世界 +X 从蓝方通向红方。双方共用左下到右上的视角。
        internal const float CameraYaw = 45f;
        private const int HalfWidth = 80;
        private const int HalfHeight = 18;
        private const string MapFolder = "Moba/Asb/Map/";
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);
        private readonly List<AssetLoadHandle> _handles = new();
        private readonly List<RaycastResult> _hits = new();
        private PointerEventData _mouse;
        private readonly (Transform Root, Animator Model)[] _views = new (Transform, Animator)[BattleSeat.Capacity];
        private GameObject _root;
        private ClientBattle _owner;
        private CameraRig _camera;
        private Transform _local;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private int _localSlot;
#endif
        private Transform _focus;
        private Transform _marker;
        private float _markerLife;
        private bool _follow = true;
        private bool _dragging;
        private Vector3 _dragStart;

        internal Vector3 LocalPosition => _local.position;
        internal bool CameraReady => CameraModule.Instance.IsReady(_camera);
        internal bool TouchActive { get; set; }

        internal void Observe(Vector3 point)
        {
            _follow = false;
            _focus.position = new Vector3(Mathf.Clamp(point.x, -HalfWidth, HalfWidth), 0,
                Mathf.Clamp(point.z, -HalfHeight, HalfHeight));
        }

        internal void Follow()
        {
            _dragging = false;
            _follow = true;
            _focus.position = _local.position;
        }

        internal static BattleNavigationMap LoadMap()
        {
            var handle = AssetModule.Instance.LoadAssetAsync<TextAsset>(MapFolder + "Lane.bytes");
            try
            {
                var data = handle.WaitForCompletion<TextAsset>();
                if (data == null)
                {
                    throw new InvalidDataException($"Cannot load navigation map. {handle.Error}");
                }
                using var stream = new MemoryStream(data.bytes, false);
                return BattleNavigationMap.Read(stream);
            }
            finally
            {
                handle.Release();
            }
        }

        private T Load<T>(string path) where T : Object
        {
            var handle = AssetModule.Instance.LoadAssetAsync<T>(path);
            _handles.Add(handle);
            var asset = handle.WaitForCompletion<T>();
            if (asset == null)
            {
                throw new InvalidOperationException($"Cannot load {path}. {handle.Error}");
            }
            return asset;
        }

        /// <summary>英雄视图仅绑定逻辑根节点，模型动画不能覆盖逻辑姿态。</summary>
        internal void Init(ClientBattle owner, BattleEntityId localId)
        {
            _owner = owner;
            _root = Object.Instantiate(Load<GameObject>(MapFolder + "Lane.prefab"));
            var blue = Load<Material>(MapFolder + "Dawn.mat");
            var red = Load<Material>(MapFolder + "Dusk.mat");
            var gold = Load<Material>(MapFolder + "Brass.mat");
            var table = DataRuntime.GetTable<HeroDataTable>();
            var models = new Dictionary<int, GameObject>();
            foreach (BattleHero hero in owner.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                int id = hero.Seat.HeroId;
                if (!models.TryGetValue(id, out var prefab))
                {
                    prefab = Load<GameObject>(table.GetRow(DataTableKey.FromInt32(id)).PrefabPath);
                    models.Add(id, prefab);
                }
                var root = new GameObject($"Hero {hero.Id.Value}").transform;
                root.SetParent(_root.transform, false);
                var model = Object.Instantiate(prefab, root, false);
                model.transform.localScale *= 1.12f;
                var animator = model.GetComponent<Animator>();
                animator.applyRootMotion = false;
                _views[hero.Seat.SeatId - 1] = (root, animator);
                var pose = BattleHeroPose.ToPose(hero.Transform.Position, hero.Transform.Direction);
                root.SetLocalPositionAndRotation(pose.position, pose.rotation);
                Ring(root, hero.Seat.TeamId == 1 ? blue : red, .59f, .055f);
                if (hero.Id == localId)
                {
                    _local = root;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                    _localSlot = hero.Seat.SeatId - 1;
#endif
                    Ring(root, gold, .73f, .08f);
                }
            }
            _marker = Ring(_root.transform, gold, .65f, .09f);
            _marker.gameObject.SetActive(false);
            _focus = new GameObject("Camera focus").transform;
            _focus.SetParent(_root.transform, false);
            _focus.position = _local.position;
            var settings = CameraSettings.Default;
            settings.Yaw = CameraYaw;
            settings.Pitch = 55;
            settings.Distance = 21;
            settings.MinDistance = 14;
            settings.MaxDistance = 28;
            settings.FieldOfView = 38;
            settings.TargetOffset = Vector3.zero;
            settings.PositionDamping = Vector3.zero;
            settings.RotationDamping = Vector2.zero;
            _camera = CameraModule.Instance.CreateCamera("Battle", settings);
            _camera.SetTargets(_focus, _focus);
            CameraModule.Instance.ActivateCamera(_camera, BlendParam.Cut);
        }

        private static Transform Ring(Transform parent, Material material, float radius, float width)
        {
            var ring = new GameObject("Indicator").AddComponent<LineRenderer>();
            ring.transform.SetParent(parent, false);
            ring.sharedMaterial = material;
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.generateLightingData = true;
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.widthMultiplier = width;
            ring.positionCount = 40;
            for (int i = 0; i < ring.positionCount; ++i)
            {
                float angle = 2 * Mathf.PI * i / ring.positionCount;
                ring.SetPosition(i, new Vector3(radius * Mathf.Cos(angle), .045f, radius * Mathf.Sin(angle)));
            }
            return ring.transform;
        }

        /// <summary>模型和动画使用同一个播放时刻，镜头在所有英雄更新后跟随。</summary>
        internal void ApplyPose(int slot, Pose pose, bool moving)
        {
            var view = _views[slot];
            view.Root.SetLocalPositionAndRotation(pose.position, pose.rotation);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (slot == _localSlot && _owner.MovementTrace.Recording)
            {
                _owner.MovementTrace.Capture(_owner, slot, pose.position);
            }
#endif
            view.Model.SetFloat(Speed, moving ? 1 : 0);
        }

        /// <summary>每个渲染帧只采集一次点击。指令立即发送，在目标预测步执行本地寻路。</summary>
        internal void Render()
        {
            if (_follow)
            {
                _focus.position = _local.position;
            }
            if (_markerLife > 0)
            {
                _markerLife -= Time.unscaledDeltaTime;
                _marker.localScale = Vector3.one * (.35f + _markerLife * 2);
                _marker.gameObject.SetActive(_markerLife > 0);
            }
            // GM 控制台使用 uGUI 输入框。输入命令中的空格和 S 不能触发镜头跟随或停止移动。
            var selected = EventSystem.current?.currentSelectedGameObject;
            bool click = Input.GetMouseButtonDown(1);
            string blocked = !InputModule.Instance.CanReadInput ? "Disabled"
                : !CameraReady ? "Camera"
                : TouchActive || Input.GetMouseButton(0) || Input.touchCount > 0 ? "Touch"
                : selected != null && selected.activeInHierarchy && selected.TryGetComponent<UnityEngine.UI.InputField>(out var field)
                    && field.isFocused ? "Typing" : null;
            if (blocked != null)
            {
                RecordClick(click, blocked);
                _dragging = false;
                return;
            }
            if (Input.GetKeyDown(KeyCode.Space))
            {
                Follow();
            }
            if (Input.GetKeyDown(KeyCode.S))
            {
                _owner.Input.SendCommand(BattleMovementCodec.Stop, ReadOnlySpan<byte>.Empty, out _);
            }
            bool startDrag = Input.GetMouseButtonDown(2);
            _dragging &= Input.GetMouseButton(2);
            if (!click && !startDrag && !_dragging && Input.mouseScrollDelta.y == 0)
            {
                return;
            }
            // 右键按下时 EventSystem 可能还没更新悬停对象，按本帧位置判定。
            if ((click || startDrag || Input.mouseScrollDelta.y != 0) && OverUI())
            {
                RecordClick(click, "UI");
                return;
            }
            if (Input.mouseScrollDelta.y != 0)
            {
                _camera.Zoom(-Input.mouseScrollDelta.y * 1.5f);
            }
            var ray = CameraModule.Instance.OutputCamera.ScreenPointToRay(Input.mousePosition);
            if (!Ground.Raycast(ray, out float distance))
            {
                RecordClick(click, "No ground");
                return;
            }
            var point = ray.GetPoint(distance);
            if (startDrag)
            {
                _dragging = true;
                _dragStart = point;
                _follow = false;
            }
            if (_dragging)
            {
                Observe(_focus.position + _dragStart - point);
            }
            if (click)
            {
                const int limit = BattleNavigationMap.HalfExtent;
                var target = new FixedVector2((FixedPoint)Mathf.Clamp(point.x, -limit, limit), (FixedPoint)Mathf.Clamp(point.z, -limit, limit));
                bool sent = _owner.Input.SendCommand(BattleMovementCodec.Move, BattleMovementCodec.WriteTarget(target), out _);
                RecordClick(click, sent ? "Sent" : "Rejected");
                if (sent)
                {
                    _marker.position = point;
                    _markerLife = .35f;
                    _marker.gameObject.SetActive(true);
                }
            }
        }

        private bool OverUI()
        {
            var events = EventSystem.current;
            _mouse ??= new PointerEventData(events);
            _mouse.position = Input.mousePosition;
            events.RaycastAll(_mouse, _hits);
            bool blocked = _hits.Count > 0;
            _hits.Clear();
            return blocked;
        }

        // 只保留最近一次右键的结果，方便在关闭 GM 后区分输入被拦截和发送后未确认。
        [System.Diagnostics.Conditional("UNITY_EDITOR"), System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
        private void RecordClick(bool click, string result)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            if (click)
            {
                _owner.Input.LastMoveClick = result;
            }
#endif
        }

        /// <summary>先释放视图引用和镜头，再销毁场景并归还资源句柄。兼容加载中断。</summary>
        internal void UnInit()
        {
            Array.Clear(_views, 0, _views.Length);
            if (_camera != null)
            {
                CameraModule.Instance.DestroyCamera(_camera);
                _camera = null;
            }
            if (_root != null)
            {
                _root.SetActive(false);
                Object.Destroy(_root);
            }
            foreach (var handle in _handles)
            {
                handle.Release();
            }
            _handles.Clear();
            _owner = null;
        }
    }
}
