using DE.Share.Rpc;
using Moba.Battle;

namespace Moba;

public partial class ServerMOBAAvatar
{
    /// <summary>Gate 与 Game 已校验客户端路由和会话。执行者只能从当前 Avatar 的主控关系取得。</summary>
    [ServerRpc]
    public void SubmitBattleInput(Guid battleId, byte[] payload)
    {
        if (!BattleMessageLimits.IsValidInput(payload) || !SessionCmpt.IsClientReady
            || SpaceCmpt.CurrentSpace is not ServerMOBASpace { CurrentBattle: { } battle }
            || !battle.TryGetControlledEntityId(battleId, this, out var entityId))
        {
            return;
        }

        battle.ReceiveInput(Guid, SessionCmpt.ClientSessionId, entityId, payload);
    }

    internal bool SendBattleState(Guid battleId, byte[] payload)
    {
        return CallClient("ReceiveBattleState", battleId, payload);
    }
}
