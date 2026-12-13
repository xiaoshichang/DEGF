using Assets.Scripts.DE.Client.Core;
using DE.Client.Entities;
using System;
using UnityEngine.Scripting;

namespace Assets.Scripts.DE.Client.Framework
{
    /// <summary>一次客户端玩法世界，持有本人和当前逻辑空间，管理玩法系统及实体根节点容器。</summary>
    public abstract partial class GameInstance
    {
        /// <summary>由 Application 设置的当前玩法实例；完整清理后由 Application 撤销引用。</summary>
        public static GameInstance Instance;
        /// <summary>当前登录玩家的逻辑实体；由鉴权流程移交，实例负责结束其生命周期及所持空间。</summary>
        public ClientPlayerAvatarEntity PlayerAvatar { get; private set; }
        /// <summary>最新的逻辑空间；入场 RPC 中立即更新，不等待资源和表现加载。</summary>
        public ClientSpaceEntity CurrentSpaceEntity { get; private set; }
        /// <summary>完整逻辑入场或本人清理后通知最新空间；参数为 null 表示已无当前空间。</summary>
        public event Action<ClientSpaceEntity> CurrentSpaceChanged;
        /// <summary>逻辑入场完成后发布本次切换快照，玩法系统据此处理表现和旧空间资源。</summary>
        public event Action<ClientSpaceTransition> SpaceEntered;

        /// <summary>发布已完成的逻辑入场；订阅方只处理表现，不阻塞实体关系构建。</summary>
        /// <param name="transition">本人及旧新空间的切换快照，由本人入场流程构建。</param>
        internal void NotifySpaceEntered(ClientSpaceTransition transition)
        {
            SpaceEntered?.Invoke(transition);
        }

        /// <summary>立即切换逻辑空间引用；空间关系和快照恢复完成后再单独发出通知。</summary>
        /// <param name="space">本次入场已创建的目标空间。</param>
        internal void SetCurrentSpaceEntity(ClientSpaceEntity space)
        {
            CurrentSpaceEntity = space;
        }

        /// <summary>仅在整次逻辑入场完成后通知系统，表现工作不得阻塞实体关系的构建。</summary>
        internal void NotifyCurrentSpaceChanged()
        {
            CurrentSpaceChanged?.Invoke(CurrentSpaceEntity);
        }

        /// <summary>清理旧本人及其空间，再接管鉴权流程创建的本人实体。</summary>
        /// <param name="avatar">已经完成初始化并绑定客户端会话的本人实体，生命周期所有权移交本实例。</param>
        internal void SetPlayerAvatar(ClientPlayerAvatarEntity avatar)
        {
            ClearPlayerAvatar();
            PlayerAvatar = avatar;
        }

        /// <summary>先撤销本人和当前空间引用，再清理本人及其空间；允许未登录和部分初始化时调用。</summary>
        internal void ClearPlayerAvatar()
        {
            var avatar = PlayerAvatar;
            var previousSpace = CurrentSpaceEntity;
            PlayerAvatar = null;
            CurrentSpaceEntity = null;
            avatar?.UnInitializeEntity();
            // 实体清理回调可能建立新的本人或空间，不能把新世界作为空空间通知出去。
            if ((avatar != null || previousSpace != null) && PlayerAvatar == null && CurrentSpaceEntity == null)
            {
                NotifyCurrentSpaceChanged();
            }
        }

        /// <summary>由 Application 按初始化顺序调用一次，创建根节点并绑定实体工厂；派生实例随后注册系统。</summary>
        public virtual void Init()
        {
            _InitializeRoot();
            ClientEntityFactory.Initialize(EntityRoot.transform);
        }

        /// <summary>按注册顺序驱动运行中的玩法系统，退出期间的调用顺序由业务保证。</summary>
        public virtual void Update()
        {
            _UpdateGameSystems();
        }

        /// <summary>停止实体创建，逆序清理系统，再清理本人及空间，最后销毁根节点；业务保证调用顺序，异常直接外抛。</summary>
        public virtual void UnInit()
        {
            ClientEntityFactory.UnInitialize();
            _UninitGameSystems();
            ClearPlayerAvatar();
            CurrentSpaceChanged = null;
            SpaceEntered = null;
            _UninitRoot();
        }

        /// <summary>用于验证 GM 命令的参数解析和调用。</summary>
        /// <param name="a">待记录的整数参数。</param>
        /// <param name="b">待记录的浮点参数。</param>
        /// <param name="c">待记录的字符串参数。</param>
        [Preserve]
        [GMCommand("Test GM command")]
        public static void TestGM(int a, float b, string c)
        {
            DELogger.Info($"TestGM executed. a: {a}, b: {b}, c: {c}");
        }

        /// <summary>用于验证不含字符串参数的 GM 命令调用。</summary>
        /// <param name="a">待记录的整数参数。</param>
        /// <param name="b">待记录的浮点参数。</param>
        [Preserve]
        [GMCommand("Test GM command 2")]
        public static void TestGM2(int a, float b)
        {
            DELogger.Info($"TestGM2 executed. a: {a}, b: {b}");
        }
    }
}
