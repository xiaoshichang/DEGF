using DE.Share.Rpc;
using Moba.Battle;

namespace Moba;

public partial class ServerMOBAAvatar
{
#if DEBUG
    // 只允许本人触发固定的调试序列，客户端不能指定实体、字段或写入值。
    [ServerRpc]
    public void RequestBattlePropertyCheck(Guid battleId, int requestId)
    {
        if (requestId <= 0 || !SessionCmpt.IsClientReady
            || SpaceCmpt.CurrentSpace is not ServerMOBASpace { CurrentBattle: { } battle }
            || !battle.Players.TryGetControlledEntityId(battleId, this, out var id)
            || !battle.Battle.GetSystem<BattleEntitySystem>().TryGetEntity(id, out var entity) || entity is not BattleHero hero)
        {
            return;
        }

        ulong first = battle.FrameStateSync.BeginPropertyCheck(this, hero, battle.CurrentFrameID);
        CallClient("ReceiveBattlePropertyCheck", battleId, requestId, first);
    }
#endif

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
