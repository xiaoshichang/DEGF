using DE.Share.Rpc;

namespace Moba;

public partial class ServerMOBAAvatar
{
    /// <summary>Gate 与 Game 已校验客户端路由和会话。执行者只能从当前 Avatar 的主控关系取得。</summary>
    [ServerRpc]
    public void SubmitBattleInput(Guid battleId, byte[] payload)
    {
        if (!SessionCmpt.IsClientReady
            || SpaceCmpt.CurrentSpace is not ServerMOBASpace { CurrentBattle: { } battle }
            || !battle.Players.TryGetControlledEntityId(battleId, this, out _))
        {
            return;
        }

        battle.ReceiveInput(this, payload);
    }

    internal bool SendBattleState(Guid battleId, byte[] payload)
    {
        return CallClient("ReceiveBattleState", battleId, payload);
    }
}
