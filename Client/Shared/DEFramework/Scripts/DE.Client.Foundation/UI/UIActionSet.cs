using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Assets.Scripts.DE.Client.UI
{
    /// <summary>独占界面随显隐登记和移除，只借用当前会话的动作。</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(CanvasGroup))]
    public sealed class UIActionSet : MonoBehaviour
    {
        private readonly List<(InputAction Action, Action<InputAction.CallbackContext> Handler)> _bindings = new();
        private InputModule _input;
        private CanvasGroup _group;
        public bool IsActive { get; private set; }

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
        }
    }
}
