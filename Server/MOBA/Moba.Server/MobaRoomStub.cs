using DE.Server.Entities;
using DE.Share.Rpc;

namespace Moba;

/// <summary>集群房间目录。地址只用于服务端寻址，列表不预留席位。</summary>
public partial class MobaRoomStub : ServerStubEntity
{
    private sealed record Room(EntityMailBox Address, byte[] Summary);
    private readonly Dictionary<Guid, Room> _rooms = new();

    public override void InitStub()
    {
        OnReady();
    }

    [ServerRpc]
    public void ListRooms(EntityMailBox player, ulong sessionId)
    {
        var summaries = _rooms.Values.Select(room => room.Summary).ToArray();
        ServerMailboxCaller.Call(player, nameof(ServerMOBAAvatar.OnRoomList), sessionId, summaries);
    }

    /// <summary>空 ID 表示建房。只分配 ID，创建者所在 Game 完成入场后才登记。</summary>
    [ServerRpc]
    public void ResolveRoom(EntityMailBox player, Guid requestId, Guid roomId)
    {
        var address = roomId == Guid.Empty
            ? new EntityMailBox(Guid.NewGuid(), player.BindingGame)
            : _rooms.TryGetValue(roomId, out var room) ? room.Address : default;
        ServerMailboxCaller.Call(player, nameof(ServerMOBAAvatar.OnRoomResolved), requestId, address);
    }

    [ServerRpc]
    public void UpdateRoom(EntityMailBox address, string name, Guid ownerId, string ownerName, int count, int capacity, Guid battleId)
    {
        if (count == 0)
        {
            _rooms.Remove(address.EntityId);
            return;
        }
        var summary = RpcBinaryWriter.SerializeArguments(new object[] { address.EntityId, name, ownerId, ownerName, count, capacity, battleId });
        _rooms[address.EntityId] = new Room(address, summary);
    }
}
