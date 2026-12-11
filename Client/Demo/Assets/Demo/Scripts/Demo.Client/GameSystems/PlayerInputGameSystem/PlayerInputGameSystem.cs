using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using Assets.Scripts.DE.Client.UI;
using UnityEngine;

namespace Demo.Client.GameSystems.PlayerInput
{
    public enum PlayerInputKeyState
    {
        Held,
        Down,
        Up,
    }

    /// <summary>玩法输入入口；状态查询和按键回调均通过 UIManager 读取，遵守统一输入许可。</summary>
    public sealed class PlayerInputGameSystem : GameSystem
    {
        private sealed class KeyCallback : IDisposable
        {
            private PlayerInputGameSystem _owner;
            private Action _callback;
            public readonly KeyCode Key;
            public readonly PlayerInputKeyState KeyState;

            public KeyCallback(PlayerInputGameSystem owner, KeyCode key, PlayerInputKeyState keyState, Action callback)
            {
                _owner = owner;
                Key = key;
                KeyState = keyState;
                _callback = callback;
            }

            public void Invoke() => _callback?.Invoke();

            public void Dispose()
            {
                _owner?._callbacks.Remove(this);
                _owner = null;
                _callback = null;
            }
        }

        private readonly List<KeyCallback> _callbacks = new List<KeyCallback>();
        private readonly List<KeyCallback> _dispatchCallbacks = new List<KeyCallback>();
        private UIManager _uiManager;

        public bool CanReadInput => State == GameSystemState.Running && GameInstance?.IsSessionEnding == false
            && AuthSystem.Instance?.IsAuthenticated == true && _uiManager?.CanReadPlayerInput == true;
        public bool IsMouseLookEnabled => CanReadInput && _uiManager.IsPlayerMouseLookEnabled;

        /// <summary>绑定先于 GameInstance 初始化的 UIManager，不在业务层直接访问引擎 Input。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _uiManager = UIManager.Instance ?? throw new InvalidOperationException("UIManager must initialize before PlayerInputGameSystem.");
        }

        public bool GetKey(KeyCode key) => CanReadInput && _uiManager.GetPlayerKey(key);
        public bool GetKeyDown(KeyCode key) => CanReadInput && _uiManager.GetPlayerKeyDown(key);
        public bool GetKeyUp(KeyCode key) => CanReadInput && _uiManager.GetPlayerKeyUp(key);

        public bool TryGetMousePosition(out Vector2 position)
        {
            position = default;
            return CanReadInput && _uiManager.TryGetPlayerMousePosition(out position);
        }

        public bool TryGetMouseDelta(out Vector2 delta)
        {
            delta = default;
            return CanReadInput && _uiManager.TryGetPlayerMouseDelta(out delta);
        }

        public bool TryGetMouseScrollDelta(out Vector2 delta)
        {
            delta = default;
            return CanReadInput && _uiManager.TryGetPlayerMouseScrollDelta(out delta);
        }

        public void SetMouseLookEnabled(bool enabled)
        {
            _uiManager?.SetPlayerMouseLookEnabled(enabled && CanReadInput);
        }

        /// <summary>返回注销句柄，持有者应在生命周期清理时 Dispose；Held 每帧触发，Down / Up 仅在变化帧触发。</summary>
        public IDisposable RegisterKeyCallback(KeyCode key, PlayerInputKeyState keyState, Action callback)
        {
            if (State != GameSystemState.Running)
            {
                throw new InvalidOperationException("Key callbacks require a running PlayerInputGameSystem.");
            }
            if (callback == null)
            {
                throw new ArgumentNullException(nameof(callback));
            }
            if (keyState != PlayerInputKeyState.Held && keyState != PlayerInputKeyState.Down && keyState != PlayerInputKeyState.Up)
            {
                throw new ArgumentOutOfRangeException(nameof(keyState));
            }
            var registration = new KeyCallback(this, key, keyState, callback);
            _callbacks.Add(registration);
            return registration;
        }

        /// <summary>按注册顺序分发本帧回调；回调中新注册的项下帧生效，注销、禁用输入或系统停止立即生效。</summary>
        public override void Update()
        {
            base.Update();
            if (!CanReadInput)
            {
                SetMouseLookEnabled(false);
            }
            _dispatchCallbacks.Clear();
            _dispatchCallbacks.AddRange(_callbacks);
            for (int index = 0; CanReadInput && index < _dispatchCallbacks.Count; index++)
            {
                var registration = _dispatchCallbacks[index];
                bool triggered = registration.KeyState == PlayerInputKeyState.Held ? GetKey(registration.Key)
                    : registration.KeyState == PlayerInputKeyState.Down ? GetKeyDown(registration.Key) : GetKeyUp(registration.Key);
                if (triggered)
                {
                    registration.Invoke();
                }
            }
            _dispatchCallbacks.Clear();
        }

        /// <summary>注销全部按键回调并释放 UI 依赖，已返回的句柄仍可安全重复 Dispose。</summary>
        public override void UnInitialize()
        {
            while (_callbacks.Count > 0)
            {
                _callbacks[_callbacks.Count - 1].Dispose();
            }
            _dispatchCallbacks.Clear();
            SetMouseLookEnabled(false);
            _uiManager = null;
            base.UnInitialize();
        }
    }
}
