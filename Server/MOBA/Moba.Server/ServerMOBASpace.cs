using DE.Server.Entities;
using FixedTick;

namespace Moba;

public partial class ServerMOBASpace : ServerSpace
{
    public ServerBattle? CurrentBattle { get; private set; }

    public ServerMOBASpace(SpaceInitializer initializer) : base(initializer)
    {
    }

    protected override bool CanEnterAvatar(ServerAvatar avatar) => avatar is ServerMOBAAvatar;

    /// <summary>离房时解除主控关系并清空待执行输入，断线但仍在房间时保留绑定。</summary>
    protected override void OnAvatarLeft(ServerAvatar avatar)
    {
        CurrentBattle?.Players.UnbindPlayer(avatar.Guid);
        CurrentBattle?.FrameStateSync.RemovePlayer(avatar.Guid);
        base.OnAvatarLeft(avatar);
    }

    /// <summary>房间就绪后显式开局，定时器创建成功后才发布本局实例。</summary>
    public ServerBattle StartBattle(Action<FixedFrameContext>? onFixedTick = null)
    {
        if (!IsInitialized)
        {
            throw new InvalidOperationException("A battle requires an initialized room.");
        }
        if (CurrentBattle != null)
        {
            throw new InvalidOperationException("A battle is already running.");
        }

        var battle = new ServerBattle();
        battle.Init(this, System.Guid.NewGuid(), onFixedTick, EndBattle);
        CurrentBattle = battle;
        return battle;
    }

    /// <summary>只停止本局的调度，保留房间成员和局外组件。</summary>
    public void EndBattle()
    {
        var battle = CurrentBattle;
        CurrentBattle = null;
        battle?.UnInit();
    }

    /// <summary>在成员和空间组件开始清理前终止仍在运行的战斗。</summary>
    protected override void PreUnInitialize()
    {
        EndBattle();
        base.PreUnInitialize();
    }
}
