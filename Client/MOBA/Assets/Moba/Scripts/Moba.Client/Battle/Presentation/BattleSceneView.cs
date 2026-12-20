using System;
using System.Collections.Generic;
using System.IO;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.DataFramework;
using Moba.Battle;
using Moba.Share.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using Object = UnityEngine.Object;

namespace Moba.Client
{
    /// <summary>客户端持有地图、英雄视图与镜头。逻辑 XY 平面对应 Unity XZ 平面。</summary>
    internal sealed class BattleSceneView
    {
        // 单路沿世界 +X 从蓝方通向红方。双方共用左下到右上的视角。
        internal const float CameraYaw = 45f;
        private const float ReturnDuration = 0.15f;
        private const int HalfWidth = 80;
        private const int HalfHeight = 18;
        private const string MapFolder = "Moba/Asb/Map/";
        private static readonly int Speed = Animator.StringToHash("Speed");
        private static readonly Plane Ground = new Plane(Vector3.up, Vector3.zero);
        private readonly List<AssetLoadHandle> _handles = new();
        private readonly List<RaycastResult> _hits = new();
        private PointerEventData _mouse;
        private readonly (Transform Root, Animator Model, Sprite Icon, double RunUntil)[] _views =
            new (Transform, Animator, Sprite, double)[BattleSeat.Capacity];
        private GameObject _root;
        private CameraRig _camera;
        private Transform _local;
        internal int LocalSlot { get; private set; }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal Vector3 LocalForward => _local.forward;
        internal Vector3 CameraFocus => _focus.position;
#endif
        private Transform _focus;
        private bool _follow = true;
        private Vector3 _returnFrom;
        private double _returnEnd;
        private bool _dragging;
        private Vector3 _dragStart;

        internal Vector3 LocalPosition => _local.position;
        internal Vector3 HeroPosition(int slot) => _views[slot].Root.position;
        internal Sprite HeroIcon(int slot) => _views[slot].Icon;
        internal bool CameraReady => CameraModule.Instance.IsReady(_camera);
        internal bool TouchActive { get; set; }

        internal void Observe(Vector3 point)
        {
            _follow = false;
            _returnEnd = 0;
            _focus.position = new Vector3(Mathf.Clamp(point.x, -HalfWidth, HalfWidth), 0,
                Mathf.Clamp(point.z, -HalfHeight, HalfHeight));
        }

        internal void Follow(bool smooth = false)
        {
            _dragging = false;
            _follow = true;
            _returnFrom = _focus.position;
            _returnEnd = smooth ? Time.unscaledTimeAsDouble + ReturnDuration : 0;
            if (!smooth)
            {
                _focus.position = _local.position;
            }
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
            _root = Object.Instantiate(Load<GameObject>(MapFolder + "Lane.prefab"));
            var blue = Load<Material>(MapFolder + "Dawn.mat");
            var red = Load<Material>(MapFolder + "Dusk.mat");
            var gold = Load<Material>(MapFolder + "Brass.mat");
            var shadow = Application.platform == RuntimePlatform.Android
                ? Load<Material>(MapFolder + "HeroShadow.mat") : null;
            var quad = shadow != null ? Resources.GetBuiltinResource<Mesh>("Quad.fbx") : null;
            var table = DataRuntime.GetTable<HeroDataTable>();
            var assets = new Dictionary<int, (GameObject Prefab, Sprite Icon)>();
            foreach (BattleHero hero in owner.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                int id = hero.Seat.HeroId;
                if (!assets.TryGetValue(id, out var heroAssets))
                {
                    var row = table.GetRow(DataTableKey.FromInt32(id));
                    heroAssets = (Load<GameObject>(row.PrefabPath), Load<Sprite>(row.IconPath));
                    assets.Add(id, heroAssets);
                }
                var root = new GameObject($"Hero {hero.Id.Value}").transform;
                root.SetParent(_root.transform, false);
                var model = Object.Instantiate(heroAssets.Prefab, root, false);
                model.transform.localScale *= 1.12f;
                var animator = model.GetComponent<Animator>();
                animator.applyRootMotion = false;
                _views[hero.Seat.SeatId - 1] = (root, animator, heroAssets.Icon, 0);
                var pose = BattleHeroPose.ToPose(hero.Transform.Position, hero.Transform.Direction);
                root.SetLocalPositionAndRotation(pose.position, pose.rotation);
                if (shadow != null)
                {
                    AddShadow(root, quad, shadow);
                }
                Ring(root, hero.Seat.TeamId == 1 ? blue : red, .59f, .055f);
                if (hero.Id == localId)
                {
                    _local = root;
                    LocalSlot = hero.Seat.SeatId - 1;
                    Ring(root, gold, .73f, .08f);
                }
            }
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

        private static void AddShadow(Transform parent, Mesh quad, Material material)
        {
            // 贴近战场平面，位于阵营圈下方，跟随逻辑根节点而非模型动画。
            var shadow = new GameObject("Hero Shadow");
            shadow.transform.SetParent(parent, false);
            shadow.transform.SetLocalPositionAndRotation(new Vector3(0, .015f, 0), Quaternion.Euler(90, 0, 0));
            shadow.transform.localScale = new Vector3(1.12f, .98f, 1);
            shadow.AddComponent<MeshFilter>().sharedMesh = quad;
            var renderer = shadow.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private static void Ring(Transform parent, Material material, float radius, float width)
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
        }

        /// <summary>从上次显示的朝向转向采样目标，每个渲染帧仅推进一次，预测重放不消耗转角。</summary>
        internal void ApplyPose(int slot, Pose pose, bool? moving, float maxTurnDegrees)
        {
            ref var view = ref _views[slot];
            var rotation = Quaternion.RotateTowards(view.Root.localRotation, pose.rotation, maxTurnDegrees);
            view.Root.SetLocalPositionAndRotation(pose.position, rotation);
            // 只在缺少远端样本时短暂延续跑步。已知的松手、顶墙和卡角立即切回待机。
            double now = Time.unscaledTimeAsDouble;
            if (moving.HasValue)
            {
                view.RunUntil = moving.Value ? now + 1.0 / BattleInstance.FrameRate : 0;
            }
            view.Model.SetFloat(Speed, now < view.RunUntil ? 1 : 0);
        }

        /// <summary>更新跟随镜头，保留中键拖动、滚轮缩放和空格回跟。</summary>
        internal void Render()
        {
            if (_follow)
            {
                // 回跟目标每帧取校正后的本人位置，结束后直接跟随，不给正常走位叠加阻尼。
                float remaining = (float)(_returnEnd - Time.unscaledTimeAsDouble);
                _focus.position = remaining > 0
                    ? Vector3.Lerp(_returnFrom, _local.position, Mathf.SmoothStep(0, 1, 1 - remaining / ReturnDuration))
                    : _local.position;
            }
            var selected = EventSystem.current?.currentSelectedGameObject;
            var mouse = Mouse.current;
            if (!InputModule.Instance.CanReadInput || !CameraReady || TouchActive || mouse?.leftButton.isPressed == true
                || Touchscreen.current?.primaryTouch.press.isPressed == true
                || selected != null && selected.activeInHierarchy &&
                    (selected.TryGetComponent<UnityEngine.UI.InputField>(out var field) && field.isFocused
                    || selected.TryGetComponent<TMPro.TMP_InputField>(out var tmp) && tmp.isFocused))
            {
                _dragging = false;
                return;
            }
            if (Keyboard.current?.spaceKey.wasPressedThisFrame == true)
            {
                Follow();
            }
            if (mouse == null)
            {
                _dragging = false;
                return;
            }
            bool startDrag = mouse.middleButton.wasPressedThisFrame;
            _dragging &= mouse.middleButton.isPressed;
            float scroll = mouse.scroll.y.ReadValue();
            if (!startDrag && !_dragging && scroll == 0)
            {
                return;
            }
            var position = mouse.position.ReadValue();
            if ((startDrag || scroll != 0) && OverUI(position))
            {
                return;
            }
            if (scroll != 0)
            {
                _camera.Zoom(-scroll * 1.5f);
            }
            var ray = CameraModule.Instance.OutputCamera.ScreenPointToRay(position);
            if (!Ground.Raycast(ray, out float distance))
            {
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
        }

        private bool OverUI(Vector2 position)
        {
            var events = EventSystem.current;
            _mouse ??= new PointerEventData(events);
            _mouse.position = position;
            events.RaycastAll(_mouse, _hits);
            bool blocked = _hits.Count > 0;
            _hits.Clear();
            return blocked;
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
        }
    }
}
