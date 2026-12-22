using System;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;

namespace Moba.Client
{
    public partial class ClientMOBAPlayerAvatar
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [ClientRpc]
        public void ReceiveBattlePropertyCheck(Guid battleId, int requestId, ulong firstFrame)
        {
            if (GameInstance.Instance is MobaGameInstance game && ReferenceEquals(game.RoomPlayer, this)
                && game.CurrentBattle is { } battle && battle.BattleId == battleId)
            {
                battle.PropertyCheck.Accept(requestId, firstFrame);
            }
        }
#endif

        internal bool SendBattleInput(Guid battleId, byte[] payload)
        {
            return CallServer("SubmitBattleInput", battleId, payload);
        }

        /// <summary>初始状态可能先于本人的主控绑定到达，只按当前房间及对局接收。</summary>
        [ClientRpc]
        public void ReceiveBattleState(Guid battleId, byte[] payload)
        {
            if (GameInstance.Instance is MobaGameInstance game && ReferenceEquals(game.RoomPlayer, this)
                && game.CurrentBattle is { } battle && battle.BattleId == battleId)
            {
                battle.FrameStateSync.Receive(payload);
            }
        }
    }
}
