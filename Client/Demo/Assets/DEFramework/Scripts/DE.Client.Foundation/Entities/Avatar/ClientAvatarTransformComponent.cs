using DE.Share.Entities;
using DE.Share.Foundation.Mathematics;
using System;

namespace DE.Client.Entities
{
    public partial class ClientAvatarTransformComponent : ClientEntityComponent
    {
        // 与 KBEngine Unity Demo 一致；该阻尼系数不是以度/秒计量的 TurnSpeed。
        private const float RotationDamping = 8f;

        public event Action TransformChanged;
        private bool _chasingTarget;

        /// <summary>本人表现相对数据姿态的位置上报阈值，单位为空间坐标距离。</summary>
        public float ReportPositionThreshold { get; set; } = 0.01f;

        /// <summary>本人表现相对数据姿态的旋转上报阈值，单位为度。</summary>
        public float ReportRotationThreshold { get; set; } = 1;

        /// <summary>观察者超过该位置偏差时直接对齐完整姿态，单位为空间坐标距离。</summary>
        public float SnapPositionThreshold { get; set; } = 5;

        /// <summary>服务端广播的移动速度，单位为空间坐标距离/秒。</summary>
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private float __MoveSpeed;

        /// <summary>服务端广播的本人转向速度，单位为度/秒；观察者旋转使用 Slerp 阻尼。</summary>
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private float __TurnSpeed;

        [EntityProperty( EntityPropertyFlag.AllClients | EntityPropertyFlag.SnapshotOnly)]
        private Vector3 __Position;

        [EntityProperty( EntityPropertyFlag.AllClients |  EntityPropertyFlag.SnapshotOnly)]
        private Quaternion __Rotation;

        /// <summary>初始化空间内的位置和旋转，默认属性随后可由快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __Position = default;
            __Rotation = Quaternion.Identity;
            __MoveSpeed = 5;
            __TurnSpeed = 720;
            _chasingTarget = false;
        }

        /// <summary>属性快照恢复后，将逻辑姿态应用到实体根节点，不依赖模型资源是否加载。</summary>
        protected override void Initialize()
        {
            base.Initialize();
            SynchronizeTransform();
        }

        public void SynchronizeTransform()
        {
            if (OwnerEntity?.Root == null)
            {
                return;
            }
            OwnerEntity.Root.transform.localPosition = new UnityEngine.Vector3(Position.X, Position.Y, Position.Z);
            OwnerEntity.Root.transform.localRotation = new UnityEngine.Quaternion(Rotation.X, Rotation.Y, Rotation.Z, Rotation.W);
            _chasingTarget = false;
            TransformChanged?.Invoke();
        }

        /// <summary>只比较本人表现与数据姿态；任一误差超过阈值才需要下一次定频上报。</summary>
        public bool NeedsMovementReport(UnityEngine.Vector3 position, UnityEngine.Quaternion rotation)
        {
            return ExceedsPoseThreshold(position, rotation, ReportPositionThreshold, ReportRotationThreshold);
        }

        /// <summary>发出本人报告后推进本地数据基准，不改变 Root、触发纠正或等待服务端回显。</summary>
        internal void RecordReportedMovement(Vector3 position, Quaternion rotation)
        {
            __Position = position;
            __Rotation = rotation;
        }

        private bool ExceedsPoseThreshold(
            UnityEngine.Vector3 position, UnityEngine.Quaternion rotation, float positionThreshold, float rotationThreshold)
        {
            var dataRotation = new UnityEngine.Quaternion(Rotation.X, Rotation.Y, Rotation.Z, Rotation.W);
            return ExceedsPositionThreshold(position, positionThreshold)
                || UnityEngine.Quaternion.Angle(rotation, dataRotation) > rotationThreshold;
        }

        private bool ExceedsPositionThreshold(UnityEngine.Vector3 position, float threshold)
        {
            var dataPosition = new UnityEngine.Vector3(Position.X, Position.Y, Position.Z);
            return (position - dataPosition).sqrMagnitude > threshold * threshold;
        }

        /// <summary>专用姿态消息直接更新逻辑属性；观察者平滑追赶，本人的强制纠正立即重置本地移动基线。</summary>
        internal void ApplyMovement(Vector3 position, Quaternion rotation, bool snap)
        {
            __Position = position;
            __Rotation = rotation;
            var root = OwnerEntity.Root.transform;
            if (snap || ExceedsPositionThreshold(root.localPosition, SnapPositionThreshold))
            {
                SynchronizeTransform();
                return;
            }
            _chasingTarget = true;
        }

        /// <summary>位置按广播线速度追赶，旋转按 KBE Slerp 阻尼接近目标；到达目标后停止，不进行外推。</summary>
        internal void UpdateMovement(float deltaTime)
        {
            if (OwnerEntity?.Root == null)
            {
                return;
            }
            var root = OwnerEntity.Root.transform;
            if (ExceedsPositionThreshold(root.localPosition, SnapPositionThreshold))
            {
                SynchronizeTransform();
                return;
            }
            if (!_chasingTarget)
            {
                return;
            }
            var position = new UnityEngine.Vector3(Position.X, Position.Y, Position.Z);
            var rotation = new UnityEngine.Quaternion(Rotation.X, Rotation.Y, Rotation.Z, Rotation.W);
            var nextPosition = UnityEngine.Vector3.MoveTowards(root.localPosition, position, MoveSpeed * deltaTime);
            var nextRotation = UnityEngine.Quaternion.Slerp(root.localRotation, rotation, RotationDamping * deltaTime);
            root.SetLocalPositionAndRotation(nextPosition, nextRotation);
            _chasingTarget = !nextPosition.Equals(position) || UnityEngine.Quaternion.Angle(nextRotation, rotation) > 0.001f;
        }

        partial void OnAfterPositionChange(Vector3 value)
        {
            SynchronizeTransform();
        }

        partial void OnAfterRotationChange(Quaternion value)
        {
            SynchronizeTransform();
        }

        /// <summary>清理本地坐标变化订阅，再结束组件字段清理。</summary>
        protected override void PostUnInitialize()
        {
            TransformChanged = null;
            _chasingTarget = false;
            base.PostUnInitialize();
        }

    }
}
