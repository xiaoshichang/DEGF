using DE.Share.DataFramework;

namespace DE.Share.Data
{
    [DataTable("SpaceData", Load = DataLoadPolicy.Full, Cache = DataCachePolicy.KeepAlive)]
    public sealed partial class SpaceDataRow : DataRow
    {
        public string Name { get; private set; }

        public int MaxPlayers { get; private set; }

        public int PersistentCount { get; private set; }

        /// <summary>客户端静态场景 Prefab 的逻辑资源路径，相对于 Assets，包含 .prefab 扩展名。</summary>
        public string ScenePrefabPath { get; private set; }
    }
}
