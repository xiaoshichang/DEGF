using DE.Share.Entities;
using DE.Share.Foundation.Mathematics;

namespace DE.Client.Entities
{
    public partial class ClientAvatarTransformComponent : ClientEntityComponent
    {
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

    }
}
