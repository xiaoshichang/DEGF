using DE.Share.Entities;
using DE.Share.Foundation.Mathematics;
using DE.Share.Network;
using DE.Server.NativeBridge;
using System;
using System.Diagnostics;

namespace DE.Server.Entities
{
    public partial class ServerAvatarTransformComponent : ServerEntityComponent
    {
        private bool _applyingClientMovement;
        private bool _movementChanged;
        private bool _correctOwner;
        private long _lastMovementTime;
        private double _movementBudget;

        /// <summary>移动速度，单位为空间坐标距离/秒；广播给本人和观察者，并随迁移快照恢复。</summary>
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private float __MoveSpeed;

        /// <summary>转向速度，单位为度/秒；广播给本人和观察者，并随迁移快照恢复。</summary>
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private float __TurnSpeed;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent | EntityPropertyFlag.SnapshotOnly)]
        private Vector3 __Position;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent | EntityPropertyFlag.SnapshotOnly)]
        private Quaternion __Rotation;

        /// <summary>初始化位置和旋转默认值，不依赖其他组件；默认属性随后可由快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __Position = default;
            __Rotation = Quaternion.Identity;
            __MoveSpeed = 5;
            __TurnSpeed = 720;
            _applyingClientMovement = false;
            _movementChanged = false;
            _correctOwner = false;
            ResetMovementValidation();
        }

        partial void OnAfterPositionChange(Vector3 value)
        {
            ((ServerAvatarWithMovement)OwnerEntity).AOIAgentCmpt.Move(value);
            OnPoseChanged();
        }

        partial void OnAfterRotationChange(Quaternion value)
        {
            OnPoseChanged();
        }

        partial void OnBeforeMoveSpeedChange(float value)
        {
            ValidateSpeed(value, nameof(MoveSpeed));
        }

        partial void OnBeforeTurnSpeedChange(float value)
        {
            ValidateSpeed(value, nameof(TurnSpeed));
        }

        private static void ValidateSpeed(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0)
            {
                throw new ArgumentOutOfRangeException(name, "Avatar movement speeds must be finite and nonnegative.");
            }
        }

        private void OnPoseChanged()
        {
            _movementChanged = true;
            if (!_applyingClientMovement)
            {
                _correctOwner = true;
                ResetMovementValidation();
            }
        }

        internal void ResetMovementValidation()
        {
            _lastMovementTime = Stopwatch.GetTimestamp();
            _movementBudget = Math.Max(0, MoveSpeed) * 0.3;
        }

        internal bool TryApplyClientMovement(AvatarMovementState state)
        {
            long now = Stopwatch.GetTimestamp();
            double elapsed = Math.Max(0, (double)(now - _lastMovementTime) / Stopwatch.Frequency);
            _lastMovementTime = now;
            if (float.IsNaN(MoveSpeed) || float.IsInfinity(MoveSpeed) || MoveSpeed < 0)
            {
                return false;
            }
            // 时间只由服务器提供；最多积累 300ms 的距离预算，避免高频发包反复取得容差。
            _movementBudget = Math.Min(MoveSpeed * 0.3, _movementBudget + MoveSpeed * elapsed);
            double x = (double)state.Position.X - Position.X;
            double y = (double)state.Position.Y - Position.Y;
            double z = (double)state.Position.Z - Position.Z;
            double distance = Math.Sqrt(x * x + y * y + z * z);
            if (distance > _movementBudget)
            {
                return false;
            }
            _movementBudget -= distance;
            _applyingClientMovement = true;
            try
            {
                // 先设置旋转，位置回调更新 AOI 时生成的快照才能包含完整的新姿态。
                Rotation = state.Rotation;
                Position = state.Position;
            }
            finally
            {
                _applyingClientMovement = false;
            }
            return true;
        }

        internal void SynchronizeMovement(GameServerRuntimeState runtime)
        {
            if (!_movementChanged)
            {
                return;
            }
            var avatar = (ServerAvatarWithMovement)OwnerEntity;
            _movementChanged = false;
            bool correctOwner = _correctOwner;
            _correctOwner = false;
            runtime.BroadcastAvatarMovement(avatar);
            if (correctOwner)
            {
                runtime.CorrectAvatarMovement(avatar);
            }
        }
    }
}
