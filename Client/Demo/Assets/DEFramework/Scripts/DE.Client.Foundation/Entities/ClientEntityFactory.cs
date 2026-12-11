using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Assets.Scripts.DE.Client.Core;
using UnityEngine;

namespace DE.Client.Entities
{
    /// <summary>从业务程序集发现实体类型，并将服务器类型名映射到普通客户端实体。</summary>
    public static class ClientEntityFactory
    {
        private static Transform _EntityRoot;

        private static readonly Dictionary<string, Type> EntityTypes = new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            { "ServerAvatarEntity", typeof(ClientAvatarEntity) },
            { "ServerSpaceEntity", typeof(ClientSpaceEntity) },
            { "ServerNpcEntity", typeof(ClientNpcEntity) },
        };

        public static Type AvatarType { get; private set; } = typeof(ClientAvatarEntity);
        public static Type PlayerAvatarType { get; private set; } = typeof(ClientPlayerAvatarEntity);
        public static Type SpaceType { get; private set; } = typeof(ClientSpaceEntity);
        public static Type NpcType { get; private set; } = typeof(ClientNpcEntity);

        /// <summary>启动时扫描一次业务程序集；普通 Avatar 与本人分别从各自框架基类发现。</summary>
        internal static void DiscoverEntityTypes(Assembly gameplayAssembly)
        {
            if (gameplayAssembly == null)
            {
                throw new ArgumentNullException(nameof(gameplayAssembly));
            }

            Reset();
            var entityTypes = gameplayAssembly.GetTypes()
                .Where(type => typeof(ClientEntity).IsAssignableFrom(type) && !type.IsAbstract && !type.ContainsGenericParameters)
                .OrderBy(type => type.FullName, StringComparer.Ordinal)
                .ToArray();
            AvatarType = FindGameplayType(typeof(ClientAvatarEntity), entityTypes
                .Where(type => !typeof(ClientPlayerAvatarEntity).IsAssignableFrom(type)).ToArray());
            PlayerAvatarType = FindGameplayType(typeof(ClientPlayerAvatarEntity), entityTypes);
            SpaceType = FindGameplayType(typeof(ClientSpaceEntity), entityTypes);
            NpcType = FindGameplayType(typeof(ClientNpcEntity), entityTypes);

            ValidateConstructor(PlayerAvatarType);
            foreach (var entityType in entityTypes)
            {
                // 本人类型只能由登录流程创建，服务器 Avatar 的观察者映射始终使用普通 Avatar。
                if (typeof(ClientPlayerAvatarEntity).IsAssignableFrom(entityType))
                {
                    continue;
                }
                ValidateConstructor(entityType);
                string serverTypeName = entityType.Name.Replace("Client", "Server");
                if (EntityTypes.ContainsKey(serverTypeName))
                {
                    throw new InvalidOperationException("Duplicate client entity mapping for server type: " + serverTypeName);
                }
                EntityTypes.Add(serverTypeName, entityType);
            }
        }

        /// <summary>绑定实体根节点容器；后续创建的实体自行管理其根节点生命周期。</summary>
        internal static void Initialize(Transform entityRoot)
        {
            if (entityRoot == null)
            {
                throw new ArgumentNullException(nameof(entityRoot));
            }
            _EntityRoot = entityRoot;
        }

        internal static void UnInitialize()
        {
            _EntityRoot = null;
        }

        internal static void Reset()
        {
            UnInitialize();
            AvatarType = typeof(ClientAvatarEntity);
            PlayerAvatarType = typeof(ClientPlayerAvatarEntity);
            SpaceType = typeof(ClientSpaceEntity);
            NpcType = typeof(ClientNpcEntity);
            EntityTypes.Clear();
            EntityTypes.Add("ServerAvatarEntity", AvatarType);
            EntityTypes.Add("ServerSpaceEntity", SpaceType);
            EntityTypes.Add("ServerNpcEntity", NpcType);
        }

        /// <summary>创建观察者实体；类型或初始化失败时记录错误并返回 null。</summary>
        public static ClientEntity Create(string serverTypeName, byte[] data)
        {
            if (serverTypeName == null || !EntityTypes.TryGetValue(serverTypeName, out var entityType))
            {
                DELogger.Error(nameof(ClientEntityFactory), "Unregistered server entity type: " + serverTypeName);
                return null;
            }
            return CreateEntity(entityType, data, EntitySerializationProfile.Observer);
        }

        /// <summary>创建本人实体；初始化失败时记录错误并返回 null。</summary>
        public static ClientPlayerAvatarEntity CreatePlayerAvatar(byte[] data, Guid entityId)
        {
            return (ClientPlayerAvatarEntity)CreateEntity(PlayerAvatarType, data, EntitySerializationProfile.Owner, entityId);
        }

        private static ClientEntity CreateEntity(Type entityType, byte[] data, EntitySerializationProfile profile, Guid? entityId = null)
        {
            if (_EntityRoot == null)
            {
                DELogger.Error(nameof(ClientEntityFactory), "ClientEntityFactory requires an initialized entity root.");
                return null;
            }
            ClientEntity entity = null;
            try
            {
                entity = (ClientEntity)Activator.CreateInstance(entityType);
                entity.InitializeEntity(_EntityRoot, data, profile, entityId);
                return entity;
            }
            catch (Exception exception)
            {
                DELogger.Error(nameof(ClientEntityFactory), "Entity initialization failed: " + exception);
                // 工厂负责回收部分初始化的组件和已创建的根节点，不留下孤立实体。
                try
                {
                    entity?.UnInitializeEntity();
                }
                catch (Exception cleanupException)
                {
                    DELogger.Error(nameof(ClientEntityFactory), "Partial entity cleanup failed: " + cleanupException);
                }
                return null;
            }
        }

        private static Type FindGameplayType(Type baseType, IReadOnlyCollection<Type> entityTypes)
        {
            var candidates = entityTypes.Where(type => type != baseType && baseType.IsAssignableFrom(type)).ToArray();
            var roots = candidates.Where(type => !candidates.Any(other => other != type && other.IsAssignableFrom(type))).ToArray();
            if (roots.Length == 0)
            {
                return baseType;
            }
            if (roots.Length != 1)
            {
                throw new InvalidOperationException("Expected one gameplay entity type derived from " + baseType.FullName
                    + ", but found: " + string.Join(", ", roots.Select(type => type.FullName)));
            }
            return roots[0];
        }

        private static void ValidateConstructor(Type entityType)
        {
            if (entityType.GetConstructor(Type.EmptyTypes) == null)
            {
                throw new InvalidOperationException("Client entity must have a public parameterless constructor: " + entityType.FullName);
            }
        }
    }
}
