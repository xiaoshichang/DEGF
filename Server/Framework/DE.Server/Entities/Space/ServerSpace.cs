using DE.Share.Entities;
using System;

namespace DE.Server.Entities
{
    public struct SpaceInitializer
    {
        public int SpaceNo;
        public int MaxPlayers;
    }
    
    public partial class ServerSpace : ServerEntity
    {
        public override bool AutoSyncProperty => true;

        public ServerSpace(SpaceInitializer initializer)
        {
            _initializer = initializer;
        }

        [EntityComponent]
        public ServerSpaceAvatarManageComponent AvatarManageCmpt { get; private set; }

        /// <summary>使用创建时传入的空间编号和容量，动态空间的编号为零。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            SpaceNo = _initializer.SpaceNo;
            AvatarManageCmpt = AddComponent(new ServerSpaceAvatarManageComponent());
        }

        public ServerSpace(object entityDocument) : base(entityDocument)
        {
            throw new NotSupportedException();
        }
    
        public override bool IsAllowImmigrate()
        {
            return false;
        }

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private int __SpaceNo;

        public int MaxPlayers => _initializer.MaxPlayers;
        private readonly SpaceInitializer _initializer;
    }
}
