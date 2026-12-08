using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameSystems.Camera;
using Demo.Client.GameSystems.PlayerInput;
using UnityEngine;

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

        public override bool ParticipatesInPropertyTree => false;
        public float MoveSpeed { get; set; } = 5;

        /// <summary>准备本地表现字段，初始化和逻辑入场完成时从 Root 获取姿态。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            _position = default;
            _rotation = Quaternion.identity;
        }

        /// <summary>绑定本人、输入和镜头系统，并订阅逻辑入场通知以重置本地姿态。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            _player = (ClientPlayerAvatarEntity)OwnerEntity;
            _gameInstance = GameInstance.Instance;
            _input = _gameInstance.GetGameSystem<PlayerInputGameSystem>();
            _camera = _gameInstance.GetGameSystem<CameraGameSystem>();
            _gameInstance.SpaceEntered += _OnSpaceEntered;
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
        }

        /// <summary>由 DemoGameInstance 在系统更新后推进，输入许可决定是否执行移动。</summary>
        public void UpdateMovement(float deltaTime)
        {
            var root = _player.Root.transform;
            if (_input?.CanReadInput == true)
            {
                _UpdatePosition(root.parent, deltaTime);
            }
            // 属性包可刷新 Root 坐标，本地移动仍保留独立的表现姿态。
            root.SetLocalPositionAndRotation(_position, _rotation);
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
            var displacement = Vector3.ClampMagnitude(direction, 1) * (MoveSpeed * deltaTime);
            _position += parent.InverseTransformVector(displacement);
            if (displacement.sqrMagnitude > 0)
            {
                _rotation = Quaternion.Inverse(parent.rotation) * Quaternion.LookRotation(direction, Vector3.up);
            }
        }

        /// <summary>停止逻辑入场通知，避免清理期间再次重置本地姿态。</summary>
        protected override void PreUnInitialize()
        {
            if (_gameInstance != null)
            {
                _gameInstance.SpaceEntered -= _OnSpaceEntered;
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
            base.UnInitialize();
        }
    }
}
