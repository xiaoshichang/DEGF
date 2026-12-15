using System.Collections.Generic;
using DE.Client.Entities;
using UnityEngine;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>驱动当前逻辑空间、观察者和本人各自的 Update，不承担具体实体或组件的玩法逻辑。</summary>
    public sealed class EntityUpdateSystem : GameplaySystem
    {
        private readonly List<ClientEntity> _entities = new List<ClientEntity>();

        /// <summary>在输入、镜头和场景系统之后建立本帧快照；新增成员下帧更新，移除或销毁立即生效。</summary>
        public override void Update()
        {
            base.Update();
            var space = GameInstance.CurrentSpaceEntity;
            var player = GameInstance.PlayerAvatar;
            _entities.Clear();
            if (space?.IsInitialized == true)
            {
                _entities.Add(space);
                foreach (var entity in space.Entities.Values)
                {
                    if (!ReferenceEquals(entity, player))
                    {
                        _entities.Add(entity);
                    }
                }
            }
            if (player != null)
            {
                _entities.Add(player);
            }
            float deltaTime = Time.deltaTime;
            for (int index = 0; State == GameSystemState.Running && index < _entities.Count; index++)
            {
                if (!ReferenceEquals(GameInstance.CurrentSpaceEntity, space))
                {
                    break;
                }
                var entity = _entities[index];
                if (!ReferenceEquals(entity, space) && !ReferenceEquals(entity, player)
                    && (!space.Entities.TryGetValue(entity.Guid, out var member) || !ReferenceEquals(member, entity)))
                {
                    continue;
                }
                if (ReferenceEquals(entity, player) && !ReferenceEquals(GameInstance.PlayerAvatar, player))
                {
                    continue;
                }
                entity.UpdateEntity(deltaTime);
            }
            _entities.Clear();
        }

        /// <summary>清空当前帧引用快照；实体生命周期仍由其持有者负责清理。</summary>
        public override void UnInitialize()
        {
            _entities.Clear();
            base.UnInitialize();
        }
    }
}
