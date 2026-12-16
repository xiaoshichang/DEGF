using Assets.Scripts.DE.Client.Framework;
using DE.Client.Entities;
using Demo.Client.GameplaySystems.Camera;
using Demo.Client.GameplaySystems.Input;
using Demo.Client.GameplaySystems.SpaceScene;
using UnityEngine;
using DE.Share.Network;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>本人本地移动：相对镜头的键盘／摇杆输入，角色面向移动方向；保留摇杆幅度。</summary>
    public sealed class ClientPlayerAvatarMovementComponent : ClientEntityComponent
    {
        private const float GroundStickSpeed = 2f;

        private ClientPlayerAvatarWithMovement _player;
        private GameInstance _gameInstance;
        private InputSystem _input;
        private CameraSystem _camera;
        private SpaceSceneSystem _scene;
        private CharacterController _controller;
        private LayerMask _movementLayers;
        private Collider[] _entryObstacles;
        private float _verticalSpeed;
        private Quaternion _targetRotation;
        private float _reportElapsed;

        public override bool ParticipatesInPropertyTree => false;

        /// <summary>在本人实体根节点创建控制器，绑定输入、镜头和场景，订阅入场与姿态纠正。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            _player = (ClientPlayerAvatarWithMovement)OwnerEntity;
            _gameInstance = GameInstance.Instance;
            _input = _gameInstance.GetGameSystem<InputSystem>();
            _camera = _gameInstance.GetGameSystem<CameraSystem>();
            _scene = _gameInstance.GetGameSystem<SpaceSceneSystem>();
            _player.Root.layer = LayerMask.NameToLayer("Character");
            _movementLayers = LayerMask.GetMask("SceneCollider", "AirwallCollider");
            _controller = _player.Root.AddComponent<CharacterController>();
            _controller.enabled = false;
            _controller.height = 2f;
            _controller.radius = 0.4f;
            _controller.skinWidth = 0.04f;
            // 落地时胶囊底部与地面保留 skinWidth，让实体原点对齐脚下地面。
            _controller.center = Vector3.up * (_controller.height * 0.5f + _controller.skinWidth);
            _controller.stepOffset = 0.3f;
            _controller.slopeLimit = 45f;
            _controller.minMoveDistance = 0;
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
            // 服务器已直接写入 Root。下次启用时控制器从新姿态开始，不延续旧空间的下落速度。
            _RestoreCollisions(true);
            _controller.enabled = false;
            _verticalSpeed = 0;
            _targetRotation = _player.Root.transform.localRotation;
            _reportElapsed = 0;
        }

        /// <summary>当前空间可见后才推进物理。UI 锁定输入时仍需处理重力和地面接触。</summary>
        public void UpdateMovement(float deltaTime)
        {
            var space = _player.SpaceCmpt.Space;
            if (!_player.IsSpaceEntryComplete || space == null || !ReferenceEquals(_scene?.LoadedSpaceEntity, space) || !_player.ModelCmpt.IsLoaded)
            {
                if (_controller.enabled)
                {
                    _ResetPose();
                }
                return;
            }
            if (deltaTime <= 0)
            {
                return;
            }
            if (!_controller.enabled)
            {
                _EnableController();
            }
            var root = _player.Root.transform;
            var velocity = _input?.CanReadInput == true ? _GetMoveVelocity(root, deltaTime) : Vector3.zero;
            _verticalSpeed = _controller.isGrounded ? -GroundStickSpeed : _verticalSpeed + Physics.gravity.y * deltaTime;
            velocity.y = _verticalSpeed;
            var flags = _controller.Move(velocity * deltaTime);
            if ((flags & CollisionFlags.Below) != 0)
            {
                _verticalSpeed = 0;
            }
            _RestoreCollisions(false);
            _ReportMovement(deltaTime, root.localPosition, root.localRotation);
        }

        // 切图沿用服务器坐标，原地图的空地可能在新地图的建筑内部。
        // 只允许走出入场时已包住角色的物件，避免控制器一次推出数米后反复触发服务器纠正。
        private void _EnableController()
        {
            Physics.SyncTransforms();
            var probe = _controller.transform.position + Vector3.up * (_controller.stepOffset + _controller.radius);
            var obstacles = Physics.OverlapSphere(probe, _controller.skinWidth, _movementLayers, QueryTriggerInteraction.Ignore);
            _controller.enabled = true;
            if (obstacles.Length == 0)
            {
                return;
            }
            _entryObstacles = obstacles;
            for (int i = 0; i < obstacles.Length; i++)
            {
                var obstacle = obstacles[i];
                // 非凸地面网格不能整片忽略，也不支持恢复碰撞时的 ClosestPoint 查询。
                if (obstacle is MeshCollider { convex: false })
                {
                    obstacles[i] = null;
                    continue;
                }
                Physics.IgnoreCollision(_controller, obstacle);
            }
        }

        private void _RestoreCollisions(bool reset)
        {
            if (_entryObstacles == null)
            {
                return;
            }
            var probe = _controller.transform.position + Vector3.up * (_controller.stepOffset + _controller.radius);
            bool remaining = false;
            for (int i = 0; i < _entryObstacles.Length; i++)
            {
                var obstacle = _entryObstacles[i];
                if (obstacle == null || !obstacle.gameObject.activeInHierarchy)
                {
                    continue;
                }
                if (!reset && Vector3.Distance(probe, obstacle.ClosestPoint(probe)) < _controller.radius + _controller.skinWidth)
                {
                    remaining = true;
                    continue;
                }
                Physics.IgnoreCollision(_controller, obstacle, false);
                _entryObstacles[i] = null;
            }
            if (!remaining)
            {
                _entryObstacles = null;
            }
        }

        private void _ReportMovement(float deltaTime, Vector3 position, Quaternion rotation)
        {
            _reportElapsed = Mathf.Min(_reportElapsed + deltaTime, AvatarMovementProtocol.ReportIntervalSeconds);
            if (_reportElapsed < AvatarMovementProtocol.ReportIntervalSeconds || !_player.TransformCmpt.NeedsMovementReport(position, rotation))
            {
                return;
            }
            var state = new AvatarMovementState(_player.SpaceCmpt.Space.Guid, System.Guid.Empty,
                new global::DE.Share.Foundation.Mathematics.Vector3(position.x, position.y, position.z),
                new global::DE.Share.Foundation.Mathematics.Quaternion(rotation.x, rotation.y, rotation.z, rotation.w));
            if (AuthModule.Instance?.SendAvatarMovement(state) == true)
            {
                _reportElapsed = 0;
            }
        }

        /// <summary>按本帧镜头控制角移动，与轨道共用水平朝向，避免读取上一帧输出镜头形成延迟反馈。</summary>
        private Vector3 _GetMoveVelocity(Transform root, float deltaTime)
        {
            var camera = _camera?.ActiveItem?.Camera;
            if (camera == null)
            {
                return Vector3.zero;
            }
            var forward = Quaternion.Euler(0, camera.Settings.Yaw, 0) * Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            var move = _input.Move;
            var direction = right * move.x + forward * move.y;
            var transformCmpt = _player.TransformCmpt;
            if (direction.sqrMagnitude > 0)
            {
                _targetRotation = Quaternion.Inverse(root.parent.rotation) * Quaternion.LookRotation(direction, Vector3.up);
            }
            root.localRotation = Quaternion.RotateTowards(root.localRotation, _targetRotation, transformCmpt.TurnSpeed * deltaTime);
            return Vector3.ClampMagnitude(direction, 1) * transformCmpt.MoveSpeed;
        }

        /// <summary>停用控制器并解除逻辑入场和姿态通知。</summary>
        protected override void PreUnInitialize()
        {
            if (_controller != null)
            {
                _RestoreCollisions(true);
                _controller.enabled = false;
            }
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

        /// <summary>解除本人和系统依赖，控制器随实体 Root 一并销毁。</summary>
        protected override void UnInitialize()
        {
            _player = null;
            _gameInstance = null;
            _input = null;
            _camera = null;
            _scene = null;
            _controller = null;
            _reportElapsed = 0;
            base.UnInitialize();
        }
    }
}
