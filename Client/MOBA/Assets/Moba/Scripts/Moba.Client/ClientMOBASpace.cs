using System;
using System.Collections.Generic;
using DE.Client.Entities;
using DE.Share.Entities;
using UnityEngine.Scripting;

namespace Moba.Client
{
    public interface IRoomMember
    {
        Guid Guid { get; }
        string PlayerName { get; }
        int SeatId { get; }
        int HeroId { get; }
        bool Ready { get; }
    }

    [Preserve]
    public partial class ClientMOBASpace : ClientSpace
    {
        [EntityProperty(EntityPropertyFlag.AllClients)]
        private string __RoomName = string.Empty;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private Guid __OwnerId;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private int __Capacity;

        [EntityProperty(EntityPropertyFlag.AllClients)]
        private Guid __BattleId;

        private readonly Queue<string> _chat = new Queue<string>();
        internal IEnumerable<string> Chat => _chat;
        internal event Action ChatChanged;

        internal void AddMessage(string sender, string text)
        {
            if (_chat.Count == 32)
            {
                _chat.Dequeue();
            }
            _chat.Enqueue(sender + "   " + text);
            ChatChanged?.Invoke();
        }
    }
}
