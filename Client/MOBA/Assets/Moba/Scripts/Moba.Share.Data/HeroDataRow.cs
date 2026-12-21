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
        public string Title { get; private set; }
        public string Role { get; private set; }
        public int MaxHealth { get; private set; }
        public int MaxMana { get; private set; }
        public int AttackDamage { get; private set; }
        public int AbilityPower { get; private set; }
        public int Armor { get; private set; }
        public int MagicResist { get; private set; }
        public double MoveSpeed { get; private set; }
        public double AttackRange { get; private set; }
        public int AttackIntervalFrames { get; private set; }
        public int AttackWindupFrames { get; private set; }
    }
}
