using System;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.Rpc;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>仅包含玩家可见的目录摘要。加入时只回传房间 ID。</summary>
    internal sealed class RoomSummary
    {
        public readonly Guid Id;
        public readonly string Name;
        public readonly Guid OwnerId;
        public readonly string OwnerName;
        public readonly int Count;
        public readonly int Capacity;
        public readonly Guid BattleId;

        public RoomSummary(byte[] data)
        {
            var reader = new RpcBinaryReader(data);
            Id = reader.ReadGuid();
            Name = reader.ReadString();
            OwnerId = reader.ReadGuid();
            OwnerName = reader.ReadString();
            Count = reader.ReadInt32();
            Capacity = reader.ReadInt32();
            BattleId = reader.ReadGuid();
        }
    }

    public partial class ClientMOBAPlayerAvatar
    {
        internal RoomSummary[] Rooms { get; private set; } = Array.Empty<RoomSummary>();
        internal string RoomError { get; set; } = string.Empty;

        [ClientRpc]
        public void ReceiveRoomList(byte[][] summaries)
        {
            if (SpaceCmpt.Space == null)
            {
                Rooms = Array.ConvertAll(summaries, data => new RoomSummary(data));
            }
        }

        [ClientRpc]
        public void ReceiveRoomError(string message)
        {
            RoomError = message;
        }

        [ClientRpc]
        public void ReceiveRoomChat(Guid roomId, string sender, string text)
        {
            if (SpaceCmpt.Space is ClientMOBASpace room && room.Guid == roomId)
            {
                room.AddMessage(sender, text);
            }
        }

        [ClientRpc]
        public void OnBattleStarted(Guid roomId, Guid battleId, byte[] data)
        {
            if (GameInstance.Instance is MobaGameInstance game && game.RoomPlayer == this
                && SpaceCmpt.Space.Guid == roomId && game.CurrentBattle == null)
            {
                var reader = new RpcBinaryReader(data);
                var lineup = new BattleSeat[BattleSeat.Capacity];
                for (int i = 0; i < lineup.Length; i++)
                {
                    lineup[i] = new BattleSeat(i + 1, reader.ReadGuid(), reader.ReadInt32());
                }
                game.StartBattle(battleId, lineup, null);
            }
        }

        [ClientRpc]
        public void OnBattleEnded(Guid roomId, Guid battleId)
        {
            if (GameInstance.Instance is MobaGameInstance game && game.RoomPlayer == this
                && SpaceCmpt.Space.Guid == roomId && game.CurrentBattle?.BattleId == battleId)
            {
                game.EndBattle();
            }
        }
    }
}
