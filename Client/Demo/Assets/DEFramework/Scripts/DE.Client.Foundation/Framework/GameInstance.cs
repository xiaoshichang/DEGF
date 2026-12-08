

using Assets.Scripts.DE.Client.Core;
using DE.Client.Entities;
using System;
using UnityEngine.Scripting;

namespace Assets.Scripts.DE.Client.Framework
{
    public abstract partial class GameInstance
    {
        public static GameInstance Instance;
        public ClientPlayerAvatarEntity PlayerAvatar { get; private set; }
        /// <summary>最新的逻辑空间；入场 RPC 中立即更新，不等待资源和表现加载。</summary>
        public ClientSpaceEntity CurrentSpaceEntity { get; private set; }
        public event Action<ClientSpaceEntity> CurrentSpaceChanged;
        public event Action<ClientSpaceTransition> SpaceEntered;

        internal void NotifySpaceEntered(ClientSpaceTransition transition)
        {
            SpaceEntered?.Invoke(transition);
        }

        internal void SetCurrentSpaceEntity(ClientSpaceEntity space)
        {
            CurrentSpaceEntity = space;
        }

        /// <summary>仅在整次逻辑入场完成后通知系统，表现工作不得阻塞实体关系的构建。</summary>
        internal void NotifyCurrentSpaceChanged()
        {
            CurrentSpaceChanged?.Invoke(CurrentSpaceEntity);
        }

        internal void SetPlayerAvatar(ClientPlayerAvatarEntity avatar)
        {
            ClearPlayerAvatar();
            PlayerAvatar = avatar;
        }

        internal void ClearPlayerAvatar()
        {
            var avatar = PlayerAvatar;
            var previousSpace = CurrentSpaceEntity;
            PlayerAvatar = null;
            CurrentSpaceEntity = null;
            avatar?.UnInitializeEntity();
            if ((avatar != null || previousSpace != null) && PlayerAvatar == null && CurrentSpaceEntity == null)
            {
                NotifyCurrentSpaceChanged();
            }
        }
        public virtual void Init()
        {
            _Uninitializing = false;
            _InitializeRoot();
            ClientEntityFactory.Initialize(EntityRoot.transform);
        }

        public virtual void Update()
        {
            _UpdateGameSystems();
            _UpdateAvatarMovement();
        }

        public virtual void UnInit()
        {
            if (_Uninitializing)
            {
                return;
            }
            _Uninitializing = true;
            ClientEntityFactory.UnInitialize();
            ClearPlayerAvatar();
            _UninitGameSystems();
            CurrentSpaceChanged = null;
            SpaceEntered = null;
            _UninitRoot();
        }


        [Preserve]
        [GMCommand("Test GM command")]
        public static void TestGM(int a, float b, string c)
        {
            DELogger.Info($"TestGM executed. a: {a}, b: {b}, c: {c}");
        }

        [Preserve]
        [GMCommand("Test GM command 2")]
        public static void TestGM2(int a, float b)
        {
            DELogger.Info($"TestGM2 executed. a: {a}, b: {b}");
        }
    }
}
