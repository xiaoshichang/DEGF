using DE.Share.DataFramework;

namespace Demo.Share.Data
{
    [DataTable("CharacterData", KeyColumn = "CharacterID", Load = DataLoadPolicy.Full, Cache = DataCachePolicy.KeepAlive)]
    public sealed partial class CharacterDataRow : DataRow
    {
        // CharacterID 映射到继承的 Id，不重复保存一份主键。
        public string PrefabPath { get; private set; }

        public string IconPath { get; private set; }
    }
}
