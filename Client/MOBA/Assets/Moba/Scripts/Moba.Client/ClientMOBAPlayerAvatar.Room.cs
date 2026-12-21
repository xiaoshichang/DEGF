using System;
using System.Linq;
using Assets.Scripts.DE.Client.Framework;
using DE.Share.DataFramework;
using DE.Share.Rpc;
using Moba.Share.Data;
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

        internal bool RequestRoomList() => CallServer("RequestRoomList");
        internal bool CreateRoom(string name) => CallServer("CreateRoom", name);
        internal bool JoinRoom(Guid roomId) => CallServer("JoinRoom", roomId);
        internal bool Rename(string name) => CallServer("Rename", name);

        // 只向已完成入场的当前房间发请求，房间标识和协议参数由本人统一填写。
        private bool InRoom => ((MobaGameInstance)GameInstance.Instance).RoomPlayer == this;

        internal bool ToggleReady() => InRoom && CallServer("SetReady", SpaceCmpt.Space.Guid, Ready ? 0 : 1);
        internal bool ChooseSeat(int seatId) => InRoom && CallServer("ChooseSeat", SpaceCmpt.Space.Guid, seatId);
        internal bool SelectHero(int heroId) => InRoom && CallServer("SelectHero", SpaceCmpt.Space.Guid, heroId);
        internal bool RequestStartBattle() => InRoom && CallServer("RequestStartBattle", SpaceCmpt.Space.Guid);
        internal bool LeaveRoom() => InRoom && CallServer("LeaveRoom", SpaceCmpt.Space.Guid);
        internal bool SendRoomChat(string message) => InRoom && CallServer("SendRoomChat", SpaceCmpt.Space.Guid, message);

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
                if (!BattleInitDataCodec.TryDecode(battleId, data, out var initData)
                    || !initData.Heroes.Any(hero => hero.Seat.AvatarId == Guid))
                {
                    RoomError = "Invalid match data or missing player slot.";
                    return;
                }
                var rows = DataRuntime.GetTable<HeroDataTable>().GetRows();
                if (initData.Heroes.Any(hero => !rows.Any(row => row.Id.AsInt32() == hero.Seat.HeroId)))
                {
                    RoomError = "A hero in this match is missing from the local hero table.";
                    return;
                }
                // 房间在开局后冻结阵容，按 AvatarId 取已同步的名字，战斗 UI 不持有房间实体。
                var names = new string[BattleSeat.Capacity];
                foreach (var hero in initData.Heroes)
                {
                    var seat = hero.Seat;
                    if (seat.IsAI)
                    {
                        names[seat.SeatId - 1] = $"AI-{seat.SeatId:00}";
                    }
                    else if (SpaceCmpt.Space.Entities.TryGetValue(seat.AvatarId, out var entity) && entity is IRoomMember member)
                    {
                        names[seat.SeatId - 1] = member.Name;
                    }
                    else
                    {
                        RoomError = "A player in this match is missing from the room.";
                        return;
                    }
                }
                game.StartBattle(initData, names);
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
