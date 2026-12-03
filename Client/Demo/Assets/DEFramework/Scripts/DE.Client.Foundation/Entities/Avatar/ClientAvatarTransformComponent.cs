using DE.Share.Entities;
using DE.Share.Foundation.Mathematics;
using System;

namespace DE.Client.Entities
{
    public partial class ClientAvatarTransformComponent : ClientEntityComponent
    {
        public event Action TransformChanged;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private Vector3 __Position;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private Quaternion __Rotation;

        /// <summary>初始化空间内的位置和旋转，默认属性随后可由快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __Position = default;
            __Rotation = Quaternion.Identity;
        }

        partial void OnAfterPositionChange(Vector3 value)
        {
            TransformChanged?.Invoke();
        }

        partial void OnAfterRotationChange(Quaternion value)
        {
            TransformChanged?.Invoke();
        }

        /// <summary>清理本地坐标变化订阅，再结束组件字段清理。</summary>
        protected override void PostUnInitialize()
        {
            TransformChanged = null;
            base.PostUnInitialize();
        }

    }
}
