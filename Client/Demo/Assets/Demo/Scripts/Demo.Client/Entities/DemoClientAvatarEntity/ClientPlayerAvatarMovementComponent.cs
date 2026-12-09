using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameSystems.Camera;
using Demo.Client.GameSystems.PlayerInput;
using UnityEngine;
using DE.Share.Network;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>本人本地移动：相对镜头的 WASD，角色面向移动方向；不处理镜头输入或写入服务器同步属性。</summary>
    public sealed class ClientPlayerAvatarMovementComponent : ClientEntityComponent
    {
        private ClientPlayerAvatarEntity _player;
        private GameInstance _gameInstance;
        private PlayerInputGameSystem _input;
        private CameraGameSystem _camera;
        private Vector3 _position;
        private Quaternion _rotation;
        private Quaternion _targetRotation;
        private float _reportElapsed;
        private bool _wasMoving;
        private bool _wasRotating;
        private bool _immediateReportPending;

        public override bool ParticipatesInPropertyTree => false;

        /// <summary>准备本地表现字段，初始化和逻辑入场完成时从 Root 获取姿态。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            _position = default;
            _rotation = Quaternion.identity;
            _targetRotation = Quaternion.identity;
            _reportElapsed = 0;
            _wasMoving = false;
            _wasRotating = false;
            _immediateReportPending = false;
        }

        /// <summary>绑定本人、输入和镜头系统，订阅入场及服务器强制纠正以重置本地姿态。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            _player = (ClientPlayerAvatarEntity)OwnerEntity;
            _gameInstance = GameInstance.Instance;
            _input = _gameInstance.GetGameSystem<PlayerInputGameSystem>();
            _camera = _gameInstance.GetGameSystem<CameraGameSystem>();
            _gameInstance.SpaceEntered += _OnSpaceEntered;
            _player.TransformCmpt.TransformChanged += _ResetPose;
            _ResetPose();
        }

        private void _OnSpaceEntered(ClientSpaceTransition transition)
        {
            _ResetPose();
        }

        private void _ResetPose()
        {
            var root = _player.Root.transform;
            _position = root.localPosition;
            _rotation = root.localRotation;
            _targetRotation = _rotation;
            _reportElapsed = 0;
            _wasMoving = false;
            _wasRotating = false;
            _immediateReportPending = false;
        }

        /// <summary>由 DemoGameInstance 在系统更新后推进，输入许可决定是否执行移动。</summary>
        public void UpdateMovement(float deltaTime)
        {
            var root = _player.Root.transform;
            var previousPosition = _position;
            var previousRotation = _rotation;
            if (_input?.CanReadInput == true)
            {
                _UpdatePosition(root.parent, deltaTime);
            }
            root.SetLocalPositionAndRotation(_position, _rotation);
            bool moving = !_position.Equals(previousPosition);
            bool rotating = !_rotation.Equals(previousRotation);
            if ((moving && !_wasMoving) || (rotating && !_wasRotating))
            {
                _immediateReportPending = true;
            }
            _wasMoving = moving;
            _wasRotating = rotating;
            _ReportMovement(deltaTime);
        }

        private void _ReportMovement(float deltaTime)
        {
            _reportElapsed = Mathf.Min(_reportElapsed + deltaTime, AvatarMovementProtocol.ReportIntervalSeconds);
            if (!_player.IsSpaceEntryComplete || _player.SpaceCmpt.Space == null)
            {
                return;
            }
            // 起步和起转均跳过计时及普通姿态阈值；发送失败时保留请求，成功后恢复普通节奏。
            if (!_immediateReportPending && (_reportElapsed < AvatarMovementProtocol.ReportIntervalSeconds
                || !_player.TransformCmpt.NeedsMovementReport(_position, _rotation)))
            {
                return;
            }
            var state = new AvatarMovementState(_player.SpaceCmpt.Space.Guid, System.Guid.Empty,
                new global::DE.Share.Foundation.Mathematics.Vector3(_position.x, _position.y, _position.z),
                new global::DE.Share.Foundation.Mathematics.Quaternion(_rotation.x, _rotation.y, _rotation.z, _rotation.w));
            if (AuthSystem.Instance?.SendAvatarMovement(state) == true)
            {
                _reportElapsed = 0;
                _immediateReportPending = false;
            }
        }

        /// <summary>按本帧镜头控制角移动，与轨道共用水平朝向，避免读取上一帧输出镜头形成延迟反馈。</summary>
        private void _UpdatePosition(Transform parent, float deltaTime)
        {
            var camera = _camera?.PlayerCamera;
            if (camera == null)
            {
                return;
            }
            var forward = Quaternion.Euler(0, camera.Settings.Yaw, 0) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            float x = (_input.GetKey(KeyCode.D) ? 1 : 0) - (_input.GetKey(KeyCode.A) ? 1 : 0);
            float z = (_input.GetKey(KeyCode.W) ? 1 : 0) - (_input.GetKey(KeyCode.S) ? 1 : 0);
            var direction = right * x + forward * z;
            var transformCmpt = _player.TransformCmpt;
            var displacement = parent.InverseTransformDirection(Vector3.ClampMagnitude(direction, 1)) * (transformCmpt.MoveSpeed * deltaTime);
            _position += displacement;
            if (direction.sqrMagnitude > 0)
            {
                _targetRotation = Quaternion.Inverse(parent.rotation) * Quaternion.LookRotation(direction, Vector3.up);
            }
            _rotation = Quaternion.RotateTowards(_rotation, _targetRotation, transformCmpt.TurnSpeed * deltaTime);
        }

        /// <summary>停止逻辑入场通知，避免清理期间再次重置本地姿态。</summary>
        protected override void PreUnInitialize()
        {
            if (_gameInstance != null)
            {
                _gameInstance.SpaceEntered -= _OnSpaceEntered;
            }
            if (_player != null)
            {
                _player.TransformCmpt.TransformChanged -= _ResetPose;
            }
            base.PreUnInitialize();
        }

        /// <summary>解除本人和系统依赖；组件随后由实体统一解除挂载。</summary>
        protected override void UnInitialize()
        {
            _player = null;
            _gameInstance = null;
            _input = null;
            _camera = null;
            _reportElapsed = 0;
            _wasMoving = false;
            _wasRotating = false;
            _immediateReportPending = false;
            base.UnInitialize();
        }
    }
}
