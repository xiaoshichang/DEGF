using System;
using System.Collections.Generic;

namespace DE.Server.Entities
{
    public partial class ServerSpace
    {
        /// <summary>成员、容量及生命周期校验通过后，派生空间可以追加准入条件。</summary>
        protected internal virtual bool CanEnterAvatar(ServerAvatar avatar) => true;

        /// <summary>本人通过完整入场快照获得成员列表，已有成员只接收新增通知。</summary>
        protected internal virtual bool OnAvatarEntered(ServerAvatar avatar)
        {
            foreach (var observer in GetObservers(avatar))
            {
                NotifyEntityAppeared(observer, avatar);
            }
            return true;
        }

        /// <summary>成员关系解除后通知剩余成员。</summary>
        protected internal virtual void OnAvatarLeft(ServerAvatar avatar)
        {
            foreach (var observer in AvatarManageCmpt.Avatars.Values)
            {
                NotifyEntityDisappeared(observer, avatar.Guid);
            }
        }

        /// <summary>完成入场快照或离场回调后发布成员变化，此时允许回收空空间。</summary>
        protected internal virtual void OnMembershipChanged()
        {
        }

        /// <summary>入场和会话重建时，查询观察者可见的其他实体。</summary>
        public virtual IEnumerable<ServerEntity> GetVisibleEntities(ServerAvatar observer) => OtherMembers(observer);

        /// <summary>查询可接收目标公开属性的其他成员。</summary>
        public virtual IEnumerable<ServerAvatar> GetObservers(ServerEntity target) => OtherMembers(target);

        private IEnumerable<ServerAvatar> OtherMembers(ServerEntity entity)
        {
            foreach (var member in AvatarManageCmpt.Avatars.Values)
            {
                if (member.Guid != entity.Guid)
                {
                    yield return member;
                }
            }
        }

        private bool CanReceiveVisibilityChanges(ServerAvatar observer)
        {
            return observer.IsInitialized && observer.SessionCmpt.IsClientReady && observer.SpaceCmpt.IsSpaceEntryNotified
                && ReferenceEquals(observer.SpaceCmpt.CurrentSpace, this);
        }

        internal void NotifyEntityAppeared(ServerAvatar observer, ServerEntity target)
        {
            if (CanReceiveVisibilityChanges(observer) && target.IsInitialized)
            {
                observer.CallClient("NotifySpaceEntityAppeared", Guid, target.GetType().Name,
                    EntitySerializer.SerializeSnapshot(target, EntitySerializationProfile.Observer));
            }
        }

        internal void NotifyEntityDisappeared(ServerAvatar observer, Guid targetId)
        {
            if (CanReceiveVisibilityChanges(observer))
            {
                observer.CallClient("NotifySpaceEntityDisappeared", Guid, targetId);
            }
        }
    }
}
