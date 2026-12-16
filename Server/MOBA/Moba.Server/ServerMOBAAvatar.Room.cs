using DE.Server.Entities;
using DE.Server.NativeBridge;
using DE.Share.Rpc;

namespace Moba;

public partial class ServerMOBAAvatar
{
    private sealed record RoomRequest(Guid Id, ulong SessionId, string? NewRoomName);
    private RoomRequest? _request;
    private ulong _requestTimer;
    private long _nextChatTime;

    private bool InLobby => SessionCmpt.IsClientReady && SpaceCmpt.CurrentSpace == null
        && ImmigateCmpt.ImmigrationState == AvatarImmigrationState.Real;

    [ServerRpc]
    public void RequestRoomList()
    {
        if (InLobby && !ServerStubCaller.Call(nameof(MobaRoomStub), nameof(MobaRoomStub.ListRooms), MailBox, SessionCmpt.ClientSessionId))
        {
            NotifyRoomError("房间列表暂不可用");
        }
    }

    [ServerRpc]
    public void OnRoomList(ulong sessionId, byte[][] summaries)
    {
        if (InLobby && SessionCmpt.ClientSessionId == sessionId)
        {
            CallClient("ReceiveRoomList", (object)summaries);
        }
    }

    [ServerRpc]
    public void CreateRoom(string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 24 || name.Any(char.IsControl))
        {
            NotifyRoomError("房间名需为 1～24 个字符");
            return;
        }
        RequestRoom(Guid.Empty, name);
    }

    [ServerRpc]
    public void JoinRoom(Guid roomId)
    {
        if (roomId != Guid.Empty)
        {
            RequestRoom(roomId, null);
        }
    }

    private void RequestRoom(Guid roomId, string? name)
    {
        if (!InLobby || _request != null)
        {
            NotifyRoomError("已有房间或进房请求正在处理中");
            return;
        }
        // 本地 Stub 可能同步回调，先记录请求和超时。
        var request = new RoomRequest(Guid.NewGuid(), SessionCmpt.ClientSessionId, name);
        _request = request;
        _requestTimer = DETimer.AddTimer(5000, () =>
        {
            _requestTimer = 0;
            _request = null;
            if (request.SessionId == SessionCmpt.ClientSessionId)
            {
                NotifyRoomError("房间请求超时");
            }
        });
        if (!ServerStubCaller.Call(nameof(MobaRoomStub), nameof(MobaRoomStub.ResolveRoom), MailBox, request.Id, roomId))
        {
            CancelRoomRequest();
            NotifyRoomError("房间目录暂不可用");
        }
    }

    private void CancelRoomRequest()
    {
        _request = null;
        if (_requestTimer != 0)
        {
            DETimer.CancelTimer(_requestTimer);
            _requestTimer = 0;
        }
    }

    [ServerRpc]
    public void OnRoomResolved(Guid requestId, EntityMailBox address)
    {
        var request = _request;
        if (request == null || request.Id != requestId)
        {
            return;
        }
        CancelRoomRequest();
        if (!InLobby || request.SessionId != SessionCmpt.ClientSessionId)
        {
            return;
        }
        if (!address.IsValid)
        {
            NotifyRoomError("房间已关闭，请刷新列表");
            return;
        }
        if (request.NewRoomName == null)
        {
            SpaceCmpt.EnterSpace(address);
            return;
        }

        var runtime = ManagedRuntimeState.RequireCurrentGameServerRuntimeState();
        ServerMOBASpace? room = null;
        try
        {
            room = new ServerMOBASpace(request.NewRoomName);
            runtime.CreateDynamicSpace(room, address.EntityId);
            SpaceCmpt.EnterSpace(room.MailBox);
        }
        catch (Exception error)
        {
            DELogger.Error(nameof(ServerMOBAAvatar), $"Create room failed, roomId={address.EntityId}: {error}");
            if (room != null && SpaceCmpt.CurrentSpace == room)
            {
                SpaceCmpt.LeaveSpace();
            }
            NotifyRoomError("创建房间失败");
        }
        finally
        {
            if (room is { IsInitialized: true } && room.AvatarManageCmpt.Avatars.Count == 0 && !runtime.DestroyDynamicSpace(room))
            {
                DELogger.Error(nameof(ServerMOBAAvatar), $"Failed to release unused room {address.EntityId}.");
            }
        }
    }

    private ServerMOBASpace? GetRoom(Guid roomId)
    {
        return SessionCmpt.IsClientReady && SpaceCmpt.CurrentSpace is ServerMOBASpace room && room.Guid == roomId ? room : null;
    }

    [ServerRpc]
    public void LeaveRoom(Guid roomId)
    {
        if (GetRoom(roomId) != null && !SpaceCmpt.LeaveSpace())
        {
            NotifyRoomError("离房失败");
        }
    }

    [ServerRpc]
    public void SendRoomChat(Guid roomId, string text)
    {
        var room = GetRoom(roomId);
        if (room == null)
        {
            return;
        }
        text = text.Trim();
        if (text.Length is < 1 or > 120 || text.Any(char.IsControl))
        {
            NotifyRoomError("消息需为 1～120 个字符");
            return;
        }
        long now = Environment.TickCount64;
        if (now < _nextChatTime)
        {
            NotifyRoomError("消息发送过快");
            return;
        }
        _nextChatTime = now + 500;
        foreach (var member in room.AvatarManageCmpt.Avatars.Values)
        {
            member.CallClient("ReceiveRoomChat", roomId, PlayerName, text);
        }
    }

    [ServerRpc]
    public void ChooseSeat(Guid roomId, int seatId)
    {
        GetRoom(roomId)?.ChooseSeat(this, seatId);
    }

    [ServerRpc]
    public void RequestBattleLineup(Guid roomId, Guid battleId)
    {
        var room = GetRoom(roomId);
        if (room?.CurrentBattle?.BattleId == battleId)
        {
            room.SendBattleStart(this);
        }
    }

    [ServerRpc]
    public void SelectHero(Guid roomId, int heroId)
    {
        if (GetRoom(roomId) is not { CurrentBattle: null } room || !room.IsValidHero(heroId))
        {
            NotifyRoomError("当前无法选择该英雄");
            return;
        }
        if (HeroId != heroId)
        {
            HeroId = heroId;
            Ready = false;
        }
    }

    [ServerRpc]
    public void SetReady(Guid roomId, int ready)
    {
        if (GetRoom(roomId) is not { CurrentBattle: null } room || ready is not (0 or 1) || !room.IsValidHero(HeroId))
        {
            NotifyRoomError("请在等待阶段选择英雄后就绪");
            return;
        }
        Ready = ready == 1;
    }

    [ServerRpc]
    public void RequestStartBattle(Guid roomId)
    {
        GetRoom(roomId)?.RequestStart(this);
    }

    internal void NotifyRoomError(string message) => CallClient("ReceiveRoomError", message);
}
