using DE.Share.DataFramework;

namespace Moba.Share.Data
{
    [DataTable("HeroData", KeyColumn = "HeroID", Load = DataLoadPolicy.Full, Cache = DataCachePolicy.KeepAlive)]
    public sealed partial class HeroDataRow : DataRow
    {
        public string Name { get; private set; }
        public string PrefabPath { get; private set; }
        public string IconPath { get; private set; }
        public double CollisionRadius { get; private set; }
    }
}
