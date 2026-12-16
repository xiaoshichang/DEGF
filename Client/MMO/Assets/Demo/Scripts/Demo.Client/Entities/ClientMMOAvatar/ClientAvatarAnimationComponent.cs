using DE.Client.Entities;
using DE.Share.Network;
using UnityEngine;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>根据实体根节点的实际水平位移驱动本人和观察者的移动动画。</summary>
    public sealed class ClientAvatarAnimationComponent : ClientEntityComponent
    {
        private static readonly int SpeedId = Animator.StringToHash("Speed");
        // 四个角色的 Idle / Run 转换均使用此阈值。
        private const float RunThreshold = 0.1f;
        private const float SpeedDamping = 0.1f;
        private const float ObserverStopDelay = AvatarMovementProtocol.BroadcastIntervalMilliseconds / 1000f;

        private ClientAvatarTransformComponent _transform;
        private GameObject _modelRoot;
        private Animator _animator;
        private Vector3 _lastPosition;
        private float _remainingHold;

        public override bool ParticipatesInPropertyTree => false;

        /// <summary>记录起始姿态，订阅入场快照和位置纠正，避免把瞬移当作跑步。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            _transform = OwnerEntity.GetComponent<ClientAvatarTransformComponent>();
            _transform.TransformChanged += _ResetPose;
            _ResetPose();
        }

        private void _ResetPose()
        {
            _lastPosition = OwnerEntity.Root.transform.localPosition;
            _remainingHold = 0;
        }

        /// <summary>在本人移动或观察者插值完成后采样；模型替换时重新查找预制体上的 Animator。</summary>
        public void UpdateAnimation(float deltaTime)
        {
            var position = OwnerEntity.Root.transform.localPosition;
            var displacement = position - _lastPosition;
            _lastPosition = position;
            displacement.y = 0;

            var modelRoot = OwnerEntity.ModelCmpt.Root;
            if (!ReferenceEquals(_modelRoot, modelRoot))
            {
                _modelRoot = modelRoot;
                _animator = modelRoot != null ? modelRoot.GetComponentInChildren<Animator>(true) : null;
                _remainingHold = 0;
            }
            if (_animator == null || !_animator.isActiveAndEnabled || deltaTime <= 0)
            {
                return;
            }

            float speed = displacement.magnitude / deltaTime;
            if (speed > RunThreshold)
            {
                _remainingHold = OwnerEntity is ClientPlayerAvatar ? 0 : ObserverStopDelay;
                _animator.SetFloat(SpeedId, speed, SpeedDamping, deltaTime);
                return;
            }

            // 观察者可能在下一次广播前短暂追到目标位置，期间保持最近一次移动速度。
            _remainingHold = Mathf.Max(0, _remainingHold - deltaTime);
            if (_remainingHold == 0)
            {
                _animator.SetFloat(SpeedId, 0f);
            }
        }

        /// <summary>在坐标组件清理前解除姿态订阅。</summary>
        protected override void PreUnInitialize()
        {
            if (_transform != null)
            {
                _transform.TransformChanged -= _ResetPose;
                _transform = null;
            }
            base.PreUnInitialize();
        }

        /// <summary>释放对模型和动画器的引用，模型实例仍由 ModelCmpt 管理。</summary>
        protected override void UnInitialize()
        {
            _animator = null;
            _modelRoot = null;
            base.UnInitialize();
        }
    }
}
