using System;
using DE.Share.Entities;

namespace DE.Server.Entities
{
    public partial class ServerAvatarEntity
    {
        /// <summary>退出受理后禁止新业务和迁移；它不改变 Real/Ghost/Teleporting 迁移角色。</summary>
        public bool IsLoggingOut { get; private set; }

        // Also included in migration: an old timed-out DB write must never overwrite a later logout's save.
        [EntityProperty(EntityPropertyFlag.ServerOnly | EntityPropertyFlag.Persistent)]
        private Guid __PersistenceToken;

        internal void PrepareLogout(Guid logoutId)
        {
            IsLoggingOut = true;
            SpaceCmpt.CancelSpaceRequest();
            OnBeforeLogout();
            PersistenceToken = logoutId;
            FreezePropertyWrites();
        }

        /// <summary>
        /// 保存前停止业务定时器、异步活动并完成结算；回调返回后不再允许修改属性。
        /// 后续空间离场和生命周期清理只解除运行时关系，不产生需要追加保存的业务状态。
        /// </summary>
        protected virtual void OnBeforeLogout()
        {
        }
    }
}
