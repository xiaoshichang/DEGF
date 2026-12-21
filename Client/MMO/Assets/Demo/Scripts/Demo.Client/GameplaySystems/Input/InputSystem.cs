using System;
using Assets.Scripts.DE.Client.Asset;
using Assets.Scripts.DE.Client.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Demo.Client.GameplaySystems.Input
{
    /// <summary>Demo 玩法动作入口；随系统生命周期管理动作，应用级焦点、UI 限制和设备状态由 InputModule 处理。</summary>
    public sealed class InputSystem : GameplaySystem
    {
        /// <summary>由 Application 提前初始化的输入模块，本系统只使用其动作和鼠标捕获能力。</summary>
        private InputModule _inputModule;
        /// <summary>本系统持有的动作模板资源句柄，清理时在动作副本之后释放。</summary>
        private AssetLoadHandle _actionAssetHandle;
        /// <summary>本系统持有的运行时动作副本，初始化时启用，清理时释放，受应用输入许可约束。</summary>
        private PlayerInputActions _actions;

        /// <summary>动作的最终读取许可；UI 限制和焦点由输入模块统一处理，不依赖鉴权状态。</summary>
        public bool CanReadInput => _actions.CanReadInput;
        /// <summary>玩法允许输入且应用已捕获鼠标时，镜头才消费相对鼠标位移。</summary>
        public bool IsMouseLookEnabled => CanReadInput && _inputModule.IsMouseLookEnabled;

        /// <summary>Move 动作的二维移动方向，保留摇杆幅度；输入禁用时为零。</summary>
        public Vector2 Move => _actions.ReadVector2("Gameplay/Move");
        /// <summary>MouseLook 动作的本帧像素位移，消费时不乘 deltaTime。</summary>
        public Vector2 MouseLookDelta => _actions.ReadVector2("Gameplay/MouseLook");
        /// <summary>StickLook 动作的二维摇杆值，消费时乘每秒转速和 deltaTime。</summary>
        public Vector2 StickLook => _actions.ReadVector2("Gameplay/StickLook");
        /// <summary>Scroll 动作的原始滚轮增量，正 Y 表示向前滚动。</summary>
        public Vector2 ScrollDelta => _actions.ReadVector2("Gameplay/Scroll");
        /// <summary>LookHold 动作当前是否持续按下。</summary>
        public bool LookHeld => _actions.IsPressed("Gameplay/LookHold");
        /// <summary>LookHold 动作是否在本帧按下，用于镜头开始捕获鼠标。</summary>
        public bool LookPressedThisFrame => _actions.WasPressedThisFrame("Gameplay/LookHold");
        /// <summary>Cancel 动作是否在本帧按下，用于镜头结束鼠标捕获。</summary>
        public bool CancelPressedThisFrame => _actions.WasPressedThisFrame("Gameplay/Cancel");

        /// <summary>取得应用输入模块，加载动作模板并创建、启用副本；模板加载失败直接中止初始化。</summary>
        public override void Initialize()
        {
            base.Initialize();
            _inputModule = InputModule.Instance;
            _actionAssetHandle = AssetModule.Instance.LoadAssetAsync<InputActionAsset>("Demo/Asb/Input/DemoInputActions.inputactions");
            _actionAssetHandle.WaitForCompletion();
            if (!_actionAssetHandle.IsSuccess)
            {
                throw new InvalidOperationException("Demo input actions load failed: " + _actionAssetHandle.Error);
            }
            _actions = _inputModule.CreateActions(_actionAssetHandle.GetAsset<InputActionAsset>(), "Gameplay");
            _actions.BindGM("Debug/ToggleGM");
            _actions.SetEnabled(true);
        }

        /// <summary>设置玩法镜头的鼠标捕获；禁用时恢复应用捕获前的光标状态。</summary>
        /// <param name="enabled">true 请求捕获鼠标，仅在允许读取玩法输入时生效；false 立即释放捕获。</param>
        public void SetMouseLookEnabled(bool enabled)
        {
            _inputModule.SetMouseLookEnabled(enabled && CanReadInput);
        }

        /// <summary>释放鼠标捕获、动作和模板；允许资源加载失败后清理已经取得的部分资源。</summary>
        public override void UnInitialize()
        {
            _inputModule?.SetMouseLookEnabled(false);
            _actions?.Dispose();
            _actions = null;
            _actionAssetHandle?.Release();
            _actionAssetHandle = null;
            _inputModule = null;
            base.UnInitialize();
        }
    }
}
