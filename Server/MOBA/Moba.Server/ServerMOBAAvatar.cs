using DE.Server.Entities;
using DE.Share.Entities;

namespace Moba;

public partial class ServerMOBAAvatar : ServerAvatar
{
    [EntityProperty(EntityPropertyFlag.AllClients | EntityPropertyFlag.Persistent)]
    private string __Name = string.Empty;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private int __SeatId;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private int __HeroId;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private bool __Ready;

    /// <summary>新角色默认使用完整 GUID，保留存档或跨 Game 迁移恢复的名字。</summary>
    protected override void PostInitialize()
    {
        base.PostInitialize();
        if (string.IsNullOrEmpty(Name))
        {
            Name = Guid.ToString("N");
        }
    }

    /// <summary>结束会话前取消尚未完成的目录请求，避免回调访问已释放的 Avatar。</summary>
    protected override void PreUnInitialize()
    {
        CancelRoomRequest();
        base.PreUnInitialize();
    }

    protected override void OnClientDetached(AvatarClientDetachReason reason)
    {
        base.OnClientDetached(reason);
        CancelRoomRequest();
        if (reason == AvatarClientDetachReason.Disconnected && SpaceCmpt.CurrentSpace is ServerMOBASpace { CurrentBattle: null })
        {
            SpaceCmpt.LeaveSpace();
        }
    }

    /// <summary>在退出冻结属性之前离房并清空临时选择。</summary>
    protected override void OnBeforeLogout()
    {
        base.OnBeforeLogout();
        CancelRoomRequest();
        if (SpaceCmpt.CurrentSpace != null && !SpaceCmpt.LeaveSpace())
        {
            throw new InvalidOperationException("Failed to leave the room before logout.");
        }
    }
}
