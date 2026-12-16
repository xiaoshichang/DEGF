using System.Collections.Generic;
using DE.Server.NativeBridge;
using DE.Share.Entities;

namespace DE.Server.Entities
{
    /// <summary>由 AOI 决定实体可见性，并独立调度移动广播。</summary>
    public abstract partial class ServerSpaceWithMovement : ServerSpace
    {
        protected ServerSpaceWithMovement(SpaceInitializer initializer) : base(initializer)
        {
        }

        [EntityComponent]
        public ServerSpaceAOIComponent AOISpace { get; private set; }

        /// <summary>为支持移动的空间装配可见性组件。</summary>
        protected override void PreInitialize()
        {
            base.PreInitialize();
            AOISpace = AddComponent(CreateAOIComponent());
        }

        protected virtual ServerSpaceAOIComponent CreateAOIComponent() => new ServerSpaceAOIComponent();

        /// <summary>成员属性同步就绪后启动移动广播。</summary>
        protected override void PostInitialize()
        {
            base.PostInitialize();
            StartMovementSynchronization();
        }

        /// <summary>在属性同步及空间组件清理前停止移动广播。</summary>
        protected override void PreUnInitialize()
        {
            StopMovementSynchronization();
            base.PreUnInitialize();
        }

        protected internal override bool CanEnterAvatar(ServerAvatar avatar)
        {
            return avatar is ServerAvatarWithMovement movingAvatar && movingAvatar.AOIAgentCmpt.Agent is { Space: null }
                && !AOISpace.Contains(avatar.Guid);
        }

        protected internal override bool OnAvatarEntered(ServerAvatar avatar)
        {
            return AOISpace.AddAOIAgent((ServerAvatarWithMovement)avatar);
        }

        protected internal override void OnAvatarLeft(ServerAvatar avatar)
        {
            AOISpace.RemoveAOIAgent(avatar);
        }

        public override IEnumerable<ServerEntity> GetVisibleEntities(ServerAvatar observer)
        {
            var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
            foreach (var agent in AOISpace.GetVisibleAgents(observer.Guid))
            {
                yield return runtime.Entities[agent.Id];
            }
        }

        public override IEnumerable<ServerAvatar> GetObservers(ServerEntity target)
        {
            foreach (var observer in AOISpace.Space.Agents[target.Guid].Observers)
            {
                if (AvatarManageCmpt.Avatars.TryGetValue(observer.Id, out var avatar))
                {
                    yield return avatar;
                }
            }
        }
    }
}
