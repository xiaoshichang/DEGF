using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>一个界面的动作与绑定。跟随界面显隐切换输入，失去输入时通知界面释放持续操作。</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasGroup))]
    public sealed class UIActionSet : MonoBehaviour
    {
        private readonly List<InputAction> _actions = new();
        private readonly List<(InputAction Action, Action<InputAction.CallbackContext> Handler)> _bindings = new();
        private InputModule _input;
        private CanvasGroup _group;
        public bool IsActive { get; private set; }
        public event Action Cancelled;

        private void Awake()
        {
            _group = GetComponent<CanvasGroup>();
            _group.interactable = _group.blocksRaycasts = false;
            _input = InputModule.Instance;
        }

        private void OnEnable() => _input.Push(this);

        private void OnDisable()
        {
            SetActive(false);
            _input.Remove(this);
        }

        private void OnDestroy()
        {
            foreach (var action in _actions)
            {
                action.Dispose();
            }
        }

        /// <summary>只在当前界面有控制权时订阅快捷键。文本编辑由输入框处理。</summary>
        public void Bind(InputAction action, Button button, UnityAction execute)
        {
            button.onClick.AddListener(execute);
            void OnPerformed(InputAction.CallbackContext context)
            {
                if (!_input.IsEditingText && button.isActiveAndEnabled && button.IsInteractable())
                {
                    execute();
                }
            }
            _bindings.Add((action, OnPerformed));
            if (IsActive)
            {
                action.performed += OnPerformed;
                action.Enable();
            }
        }

        public InputAction Bind(string name, string path, InputActionType type = InputActionType.Button)
        {
            var action = new InputAction(name, type, path);
            _actions.Add(action);
            if (IsActive)
            {
                action.Enable();
            }
            return action;
        }

        /// <summary>触屏按钮和快捷键共用操作及按钮可用条件。</summary>
        public void Bind(string name, Button button, UnityAction execute, string shortcut = null)
        {
            button.onClick.AddListener(execute);
            if (shortcut != null)
            {
                Bind(name, shortcut).performed += _ =>
                {
                    if (!_input.IsEditingText && button.isActiveAndEnabled && button.IsInteractable())
                    {
                        execute();
                    }
                };
            }
        }

        internal void SetActive(bool active)
        {
            if (IsActive == active)
            {
                return;
            }
            IsActive = active;
            _group.interactable = _group.blocksRaycasts = active;
            foreach (var (action, handler) in _bindings)
            {
                if (active)
                {
                    action.performed += handler;
                    action.Enable();
                }
                else
                {
                    action.performed -= handler;
                    action.Disable();
                }
            }
            foreach (var action in _actions)
            {
                if (active)
                    action.Enable();
                else
                    action.Disable();
            }
            if (!active)
            {
                Cancelled?.Invoke();
            }
        }
    }
}
