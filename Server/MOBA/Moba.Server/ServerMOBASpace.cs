using DE.Server.Entities;
using DE.Server.NativeBridge;
using DE.Share.Entities;
using FixedTick;
using DE.Share.DataFramework;
using DE.Share.Rpc;
using Moba.Battle;
using Moba.Share.Data;

namespace Moba;

public partial class ServerMOBASpace : ServerSpace
{
    private readonly int[] _heroIds;
    private readonly string _name;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private string __RoomName = string.Empty;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private Guid __OwnerId;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private int __Capacity;

    [EntityProperty(EntityPropertyFlag.AllClients)]
    private Guid __BattleId;

    public ServerBattle? CurrentBattle { get; private set; }

    public ServerMOBASpace(string name) : base(new SpaceInitializer { MaxPlayers = BattleSeat.Capacity })
    {
        _name = name;
        _heroIds = DataRuntime.GetTable<HeroDataTable>().GetRows().Select(row => row.Id.AsInt32()).Order().ToArray();
        if (_heroIds.Length == 0 || _heroIds[0] <= 0)
        {
            throw new InvalidOperationException("HeroData must provide positive hero IDs.");
        }
    }

    /// <summary>房间公开信息随空间快照提供，首位入场的玩家成为房主。</summary>
    protected override void PreInitialize()
    {
        base.PreInitialize();
        RoomName = _name;
        Capacity = MaxPlayers;
    }

    protected override bool CanEnterAvatar(ServerAvatar avatar)
    {
        return CurrentBattle == null && avatar is ServerMOBAAvatar { SessionCmpt.IsClientReady: true };
    }

    protected override bool OnAvatarEntered(ServerAvatar avatar)
    {
        if (OwnerId == Guid.Empty)
        {
            OwnerId = avatar.Guid;
        }
        // 先在人数较少的一方找空位，双方人数相同时优先蓝队。
        var members = AvatarManageCmpt.Avatars.Values.Cast<ServerMOBAAvatar>();
        int blue = members.Count(p => p.SeatId is > 0 and <= BattleSeat.TeamSize);
        int red = AvatarManageCmpt.Avatars.Count - 1 - blue;
        int first = blue <= red ? 1 : BattleSeat.TeamSize + 1;
        ((ServerMOBAAvatar)avatar).SeatId = Enumerable.Range(first, BattleSeat.TeamSize).First(IsVacant);
        return base.OnAvatarEntered(avatar);
    }

    /// <summary>离房清空临时选择，房主离开时转交给剩余成员。</summary>
    protected override void OnAvatarLeft(ServerAvatar avatar)
    {
        base.OnAvatarLeft(avatar);
        var player = (ServerMOBAAvatar)avatar;
        player.SeatId = 0;
        player.HeroId = 0;
        player.Ready = false;
        if (OwnerId == avatar.Guid)
        {
            OwnerId = AvatarManageCmpt.Avatars.Keys.FirstOrDefault();
        }
    }

    /// <summary>成员完成入场后才公开房间。战斗中禁止加入，成员减少时结束演示对局。</summary>
    protected override void OnMembershipChanged()
    {
        base.OnMembershipChanged();
        if (CurrentBattle != null)
        {
            EndBattle();
        }
        else
        {
            PublishRoom();
        }
        if (AvatarManageCmpt.Avatars.Count == 0 && !ManagedRuntimeState.RequireCurrentGameServerRuntimeState().DestroyDynamicSpace(this))
        {
            throw new InvalidOperationException($"Failed to destroy empty room {Guid}.");
        }
    }

    private void PublishRoom()
    {
        var members = AvatarManageCmpt.Avatars;
        string ownerName = members.Count == 0 ? string.Empty : ((ServerMOBAAvatar)members[OwnerId]).PlayerName;
        if (!ServerStubCaller.Call(nameof(MobaRoomStub), nameof(MobaRoomStub.UpdateRoom),
            MailBox, RoomName, OwnerId, ownerName, members.Count, Capacity, BattleId))
        {
            DELogger.Error(nameof(ServerMOBASpace), $"Failed to update room directory, roomId={Guid}.");
        }
    }

    private bool IsVacant(int seatId) => !AvatarManageCmpt.Avatars.Values.Cast<ServerMOBAAvatar>().Any(p => p.SeatId == seatId);

    internal bool IsValidHero(int id) => _heroIds.Contains(id);

    internal void ChooseSeat(ServerMOBAAvatar player, int seatId)
    {
        if (CurrentBattle != null || seatId < 1 || seatId > Capacity || !IsVacant(seatId))
        {
            player.NotifyRoomError("该席位不可用");
            return;
        }
        player.SeatId = seatId;
        player.Ready = false;
    }

    private IReadOnlyList<BattleSeat> BuildLineup()
    {
        var players = AvatarManageCmpt.Avatars.Values.Cast<ServerMOBAAvatar>().ToDictionary(p => p.SeatId);
        var seats = new BattleSeat[Capacity];
        for (int i = 0; i < seats.Length; ++i)
        {
            int id = i + 1;
            seats[i] = players.TryGetValue(id, out var player)
                ? new BattleSeat(id, player.Guid, player.HeroId)
                : new BattleSeat(id, Guid.Empty, _heroIds[i % _heroIds.Length]);
        }
        return Array.AsReadOnly(seats);
    }

    internal void RequestStart(ServerMOBAAvatar requester)
    {
        if (OwnerId != requester.Guid || CurrentBattle != null)
        {
            requester.NotifyRoomError("仅等待阶段的房主可以开局");
            return;
        }
        var members = AvatarManageCmpt.Avatars;
        if (members.Values.Cast<ServerMOBAAvatar>().Any(player =>
            player.IsLoggingOut || !player.SessionCmpt.IsClientReady || !player.Ready || !IsValidHero(player.HeroId)))
        {
            requester.NotifyRoomError("所有真人玩家都需要在线、选好英雄并就绪");
            return;
        }
        StartBattle();
    }

    /// <summary>计时器启动后发布对局 ID，在首个状态帧前通知成员。英雄和主控绑定由 M3-03 补齐。</summary>
    public ServerBattle StartBattle(Action<FixedFrameContext>? onFixedTick = null)
    {
        if (!IsInitialized || CurrentBattle != null)
        {
            throw new InvalidOperationException("An idle initialized room is required.");
        }
        var battle = new ServerBattle();
        battle.Init(this, Guid.NewGuid(), BuildLineup(), onFixedTick, EndBattle);
        CurrentBattle = battle;
        BattleId = battle.BattleId;
        foreach (var member in AvatarManageCmpt.Avatars.Values)
        {
            SendBattleStart(member);
        }
        PublishRoom();
        return battle;
    }

    internal void SendBattleStart(ServerAvatar member)
    {
        var writer = new RpcBinaryWriter();
        foreach (var seat in CurrentBattle!.Battle.Lineup)
        {
            writer.WriteGuid(seat.AvatarId);
            writer.WriteInt32(seat.HeroId);
        }
        member.CallClient("OnBattleStarted", Guid, BattleId, writer.ToArray());
    }

    /// <summary>结束当前局，保留在房成员的选择，清除就绪状态。</summary>
    public void EndBattle()
    {
        var battle = CurrentBattle;
        if (battle == null)
        {
            return;
        }
        var endedId = battle.BattleId;
        CurrentBattle = null;
        battle.UnInit();
        BattleId = Guid.Empty;
        foreach (ServerMOBAAvatar member in AvatarManageCmpt.Avatars.Values)
        {
            member.Ready = false;
            member.CallClient("OnBattleEnded", Guid, endedId);
        }
        PublishRoom();
    }

    /// <summary>节点关闭时只清理本地对局资源，不再向已关闭的目录发布房间。</summary>
    protected override void PreUnInitialize()
    {
        CurrentBattle?.UnInit();
        CurrentBattle = null;
        base.PreUnInitialize();
    }
}
