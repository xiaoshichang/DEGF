using DE.Client.Entities;
using DE.Share.DataFramework;
using Demo.Share.Data;

namespace Assets.Scripts.Demo.Client.Entities
{
    /// <summary>Npc 的本地模型选择规则；当前使用 Merchant 配置，不增加服务器同步属性。</summary>
    public sealed class ClientNpcBasicInfoComponent : ClientEntityComponent
    {
        public override bool ParticipatesInPropertyTree => false;

        /// <summary>只提供当前 Npc 的模型路径，由上层流程发起加载。</summary>
        public string PrefabPath => DataRuntime.GetTable<CharacterDataTable>()
            .GetRow(DataTableKey.FromInt32(CharacterIds.Merchant)).PrefabPath;
    }
}
