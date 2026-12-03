using DE.Share.Entities;
using System;
using System.Collections.Generic;

namespace DE.Client.Entities
{
    public partial class ClientSpaceEntity : ClientEntity
    {
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private int __SpaceNo;

        private readonly Dictionary<Guid, ClientEntity> _entities = new Dictionary<Guid, ClientEntity>();
        public IReadOnlyDictionary<Guid, ClientEntity> Entities => _entities;
        public event Action<ClientEntity> EntityAdded;
        public event Action<ClientEntity> EntityRemoved;

        internal void Add(ClientEntity entity)
        {
            if (entity is ClientPlayerAvatarEntity)
            {
                throw new InvalidOperationException("The local PlayerAvatar must enter through its Space component.");
            }
            if (_entities.TryGetValue(entity.Guid, out var previous) && previous is ClientPlayerAvatarEntity)
            {
                entity.UnInitializeEntity();
                throw new InvalidOperationException("An observer snapshot cannot replace the local PlayerAvatar.");
            }
            Remove(entity.Guid);
            if (!IsInitialized)
            {
                entity.UnInitializeEntity();
                return;
            }
            if (entity is ClientAvatarEntity avatar)
            {
                avatar.SpaceCmpt.EnterSpace(this);
                return;
            }
            AddMember(entity);
        }

        internal void AddMember(ClientEntity entity, bool notify = true)
        {
            _entities.Add(entity.Guid, entity);
            if (notify)
            {
                NotifyMemberAdded(entity);
            }
        }

        internal void NotifyMemberAdded(ClientEntity entity)
        {
            InvokeSafely(EntityAdded, entity);
        }

        internal void RemoveMember(ClientEntity entity)
        {
            if (_entities.TryGetValue(entity.Guid, out var member) && ReferenceEquals(member, entity))
            {
                _entities.Remove(entity.Guid);
                InvokeSafely(item => item.OnRemovedFromSpace(), entity);
                InvokeSafely(EntityRemoved, entity);
            }
        }

        /// <summary>移除成员并结束其生命周期；本人只解除空间关系，保留逻辑实体。</summary>
        public void Remove(Guid entityId)
        {
            if (_entities.TryGetValue(entityId, out var entity))
            {
                if (entity is ClientAvatarEntity avatar)
                {
                    avatar.SpaceCmpt.LeaveSpace();
                }
                else
                {
                    RemoveMember(entity);
                }
                if (!(entity is ClientPlayerAvatarEntity))
                {
                    entity.UnInitializeEntity();
                }
            }
        }

        /// <summary>移除并清理可见实体，解除空间事件订阅，然后清理组件。</summary>
        protected override void UnInitialize()
        {
            foreach (var id in new List<Guid>(_entities.Keys))
            {
                Remove(id);
            }
            InvokeSafely(item => item.OnRemovedFromSpace(), this);
            EntityAdded = null;
            EntityRemoved = null;
            base.UnInitialize();
        }

        internal static void InvokeSafely<T>(Action<T> callback, T argument)
        {
            if (callback == null)
            {
                return;
            }
            foreach (Action<T> handler in callback.GetInvocationList())
            {
                try
                {
                    handler(argument);
                }
                catch (Exception error)
                {
                    UnityEngine.Debug.LogException(error);
                }
            }
        }
    }

}
