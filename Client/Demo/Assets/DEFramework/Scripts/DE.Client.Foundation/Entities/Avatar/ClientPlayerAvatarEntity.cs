using System.Collections.Generic;

namespace DE.Client.Entities
{
    /// <summary>当前登录玩家的逻辑实体；只处理服务器映射状态，不持有加载或表现组件。</summary>
    public partial class ClientPlayerAvatarEntity : ClientAvatarEntity
    {
        private readonly HashSet<ClientSpaceEntity> _spaces = new HashSet<ClientSpaceEntity>();
        private bool _resettingSpace;
        private bool _clientSessionBound;
        private bool _clientWorldInitialized;
        public ulong ClientSessionId { get; private set; }
        public long SpaceEntrySequence { get; private set; }
        public bool IsSpaceEntryComplete { get; private set; }

        /// <summary>本人创建完成后绑定本次客户端会话；同一实体不跨客户端会话复用。</summary>
        internal void BindClientSession(ulong clientSessionId)
        {
            if (_clientSessionBound || _resettingSpace)
            {
                throw new System.InvalidOperationException("The PlayerAvatar client session is already bound or has ended.");
            }
            ClientSessionId = clientSessionId;
            _clientSessionBound = true;
        }

        /// <summary>由业务切图流程销毁已离开的空间；本人已转入新空间，不随旧空间销毁。</summary>
        public void DestroyRetiredSpace(ClientSpaceEntity space)
        {
            if (space == null)
            {
                return;
            }
            if (ReferenceEquals(SpaceCmpt.Space, space))
            {
                throw new System.InvalidOperationException("Cannot destroy the player's current logical space.");
            }
            _spaces.Remove(space);
            space.UnInitializeEntity();
        }

        /// <summary>停止空间逻辑处理，解除本人关系并清理旧空间及其观察者，不处理表现资源。</summary>
        protected override void PreUnInitialize()
        {
            _resettingSpace = true;
            _clientSessionBound = false;
            IsSpaceEntryComplete = false;
            SpaceEntrySequence++;
            SpaceCmpt?.LeaveSpace();
            foreach (var space in new List<ClientSpaceEntity>(_spaces))
            {
                space.UnInitializeEntity();
            }
            _spaces.Clear();
            base.PreUnInitialize();
        }
    }
}
