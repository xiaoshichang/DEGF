using DE.Share.Entities;
using DE.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;

namespace Assets.Scripts.Demo.Client.Entities
{
    public partial class ClientAvatarBasicInfoComponent : ClientEntityComponent
    {
        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private string __Name;

        [EntityProperty(EntityPropertyFlag.ClientServer | EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
        private int __CharacterID;

        /// <summary>当前角色的模型路径；由上层流程决定何时加载。</summary>
        public string PrefabPath => DataRuntime.GetTable<CharacterDataTable>()
            .GetRow(DataTableKey.FromInt32(CharacterID)).PrefabPath;

        /// <summary>初始化基础信息默认属性，随后由服务器快照覆盖。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            __Name = string.Empty;
            __CharacterID = 0;
        }

    }
}
