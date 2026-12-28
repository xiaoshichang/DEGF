using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Moba.Share.Data;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace Moba.Client
{
    /// <summary>采集本局摇杆、技能和镜头操作，失焦或指针设备断开时收回持续输入。</summary>
    internal sealed class BattleInputController
    {
        private readonly ClientBattle _battle;
        private readonly PlayerInputActions _actions;
        private readonly InputAction _follow;
        private readonly InputAction _drag;
        private readonly InputAction _zoom;
        private readonly List<RaycastResult> _hits = new();
        private PointerEventData _mouse;
        private BattlePresentationCamera ViewCamera => _battle.Presentation.Camera;

        internal bool CanControl => _actions.CanReadInput && ViewCamera.CameraReady;
        internal bool MovementStopped => _battle.Input.Dead || _battle.FrameStateSync.IsStopped;
        internal float StickStartRadius => _battle.Input.StickThresholds.StartRadius;
        internal event Action Cancelled;
        internal BattleAbilityInputController Abilities { get; private set; }

        internal void BindAbilities(BattleConfig config, RectTransform[] plates)
        {
            Abilities = new BattleAbilityInputController(_battle, config, plates);
        }

        internal void UnbindAbilities()
        {
            Abilities?.Cancel();
            Abilities = null;
        }

        internal BattleInputController(ClientBattle battle, MobaInputSystem input)
        {
            _battle = battle;
            _actions = input.Actions;
            _follow = input.Follow;
            _drag = input.Pan;
            _zoom = input.Zoom;
            _actions.Cancelled += Cancel;
            InputSystem.onDeviceChange += OnDeviceChange;
            _actions.SetEnabled(true);
        }

        internal void MoveStick(Vector2 delta)
        {
            var previous = _battle.Input.StickDirection;
            var thresholds = _battle.Input.StickThresholds;
            float threshold = previous == Vector2.zero ? thresholds.StartRadius : thresholds.ReleaseRadius;
            if (delta.sqrMagnitude < threshold * threshold)
            {
                _battle.Input.ReleaseStick();
                return;
            }
            var direction = WorldDirection(delta);
            // 和上次接受的方向比较，缓慢连续画圈也能累积到转向阈值。
            if (previous == Vector2.zero || Vector2.Angle(previous, direction) >= thresholds.TurnDegrees)
            {
                _battle.Input.StickDirection = direction;
            }
        }

        internal static Vector2 WorldDirection(Vector2 delta)
        {
            var camera = CameraModule.Instance.OutputCamera.transform;
            var right = new Vector2(camera.right.x, camera.right.z).normalized;
            var forward = new Vector2(camera.forward.x, camera.forward.z).normalized;
            return (right * delta.x + forward * delta.y).normalized;
        }

        internal void ReleaseStick() => _battle.Input.ReleaseStick();

        internal void BeginGesture() => ViewCamera.StopDrag();

        internal void ObserveMap(Vector3 point) => ViewCamera.Observe(point);

        internal void EndObserve(bool smooth) => ViewCamera.Follow(smooth);

        /// <summary>在本轮逻辑帧采样前读取镜头动作，触摸和左键手势优先。</summary>
        internal void Update()
        {
            if (!CanControl)
            {
                return;
            }
            var mouse = Mouse.current;
            if (mouse?.leftButton.isPressed == true || Touchscreen.current?.primaryTouch.press.isPressed == true)
            {
                ViewCamera.StopDrag();
                return;
            }
            if (_follow.WasPressedThisFrame())
            {
                ViewCamera.Follow();
            }
            if (mouse == null)
            {
                ViewCamera.StopDrag();
                return;
            }
            bool startDrag = _drag.WasPressedThisFrame();
            float scroll = _zoom.ReadValue<float>();
            var position = mouse.position.ReadValue();
            if ((startDrag || scroll != 0) && OverUI(position))
            {
                return;
            }
            ViewCamera.PanAndZoom(position, startDrag, _drag.IsPressed(), scroll);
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

        internal void Cancel()
        {
            ViewCamera.StopDrag();
            Abilities?.Cancel();
            _battle.Input.CancelHeldAbility();
            // 由持有触点的手势层统一松开摇杆或结束观察，与正常抬手走同一条路径。
            Cancelled?.Invoke();
        }

        private void OnDeviceChange(InputDevice device, InputDeviceChange change)
        {
            if (device is Pointer && change is InputDeviceChange.Removed or InputDeviceChange.Disconnected)
            {
                Cancel();
            }
        }

        /// <summary>在释放镜头和指令队列之前停用本局动作。</summary>
        internal void UnInit()
        {
            InputSystem.onDeviceChange -= OnDeviceChange;
            _actions.SetEnabled(false);
            UnbindAbilities();
            _actions.Cancelled -= Cancel;
        }
    }
}
