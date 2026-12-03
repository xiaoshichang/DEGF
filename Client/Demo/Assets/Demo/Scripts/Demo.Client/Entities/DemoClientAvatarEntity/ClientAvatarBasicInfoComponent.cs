using DE.Share.Entities;
using DE.Client.Entities;

namespace Assets.Scripts.Demo.Client.Entities
{
    public partial class ClientAvatarBasicInfoComponent : ClientEntityComponent
    {
        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private string __Name;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private int __CharacterID;

        /// <summary>初始化基础信息默认属性，随后由服务器快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __Name = string.Empty;
            __CharacterID = 0;
        }
    }
}
