using DE.Server.Entities;
using DE.Server.NativeBridge;
using DE.Share.DataFramework;
using DE.Share.Entities;
using DE.Share.Foundation;
using FixedNumerics;
using FixedTick;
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
            player.NotifyRoomError("That slot is unavailable.");
            return;
        }
        player.SeatId = seatId;
        player.Ready = false;
    }

    /// <summary>冻结十席并分配本局身份。地图接入前，两队在 X 轴两侧相向出生，队内间隔两米。</summary>
    private BattleInitData BuildInitData(BattleEntityIdAllocator entityIds)
    {
        var players = AvatarManageCmpt.Avatars.Values.Cast<ServerMOBAAvatar>().ToDictionary(p => p.SeatId);
        var table = DataRuntime.GetTable<HeroDataTable>();
        var heroes = new HeroInitData[Capacity];
        for (int i = 0; i < heroes.Length; ++i)
        {
            int id = i + 1;
            var seat = players.TryGetValue(id, out var player)
                ? new BattleSeat(id, player.Guid, player.HeroId)
                : new BattleSeat(id, Guid.Empty, _heroIds[i % _heroIds.Length]);
            var radius = (FixedPoint)table.GetRow(DataTableKey.FromInt32(seat.HeroId)).CollisionRadius;
            if (radius <= FixedPoint.Zero || radius >= FixedPoint.One)
            {
                throw new InvalidOperationException($"Hero {seat.HeroId} requires a collision radius greater than 0 and less than 1 for this formation.");
            }

            int facing = seat.TeamId == 1 ? 1 : -1;
            int offset = (i % BattleSeat.TeamSize - BattleSeat.TeamSize / 2) * 2;
            var position = new FixedVector2(-65 * facing, offset);
            heroes[i] = new HeroInitData(seat, entityIds.Allocate(), position, new FixedVector2(facing, 0), radius);
        }
        return new BattleInitData(Guid.NewGuid(), (ulong)Random.Shared.NextInt64(), MonotonicTime.NowMicroseconds, heroes);
    }

    internal void RequestStart(ServerMOBAAvatar requester)
    {
        if (OwnerId != requester.Guid || CurrentBattle != null)
        {
            requester.NotifyRoomError("Only the host can start a match in a waiting room.");
            return;
        }
        var members = AvatarManageCmpt.Avatars;
        if (members.Values.Cast<ServerMOBAAvatar>().Any(player =>
            player.IsLoggingOut || !player.SessionCmpt.IsClientReady || !player.Ready || !IsValidHero(player.HeroId)))
        {
            requester.NotifyRoomError("All players must be online, select a hero and ready up.");
            return;
        }
        StartBattle();
    }

    /// <summary>英雄、主控绑定和调度都就绪后才发布本局，在首个状态帧前通知房间成员。</summary>
    public ServerBattle StartBattle(Action<FixedFrameContext>? onFixedTick = null)
    {
        if (!IsInitialized || CurrentBattle != null)
        {
            throw new InvalidOperationException("An idle initialized room is required.");
        }
        var battle = new ServerBattle();
        battle.Init(this, BuildInitData(battle.EntityIds), onFixedTick, EndBattle);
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
        var battle = CurrentBattle!;
        if (!member.CallClient("OnBattleStarted", Guid, BattleId, battle.InitPayload))
        {
            DELogger.Error(nameof(ServerMOBASpace), $"Failed to send battle {BattleId} to player {member.Guid}.");
            return;
        }
        // 接管会话时可能已有状态帧先于开局数据到达，下一帧应从全量开始。
        battle.FrameStateSync.RemovePlayer(member.Guid);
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
