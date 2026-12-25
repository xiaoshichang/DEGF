using DE.Server.NativeBridge;
using Moba.Battle;

namespace Moba;

/// <summary>每个已完成的逻辑帧下发一次。每个房间成员的当前会话单独建立全量基准。</summary>
public sealed class ServerBattleFrameStateSync
{
    private readonly Dictionary<Guid, (ulong SessionId, ulong LastFrameID)> _sent = new();
    private ServerMOBASpace? _room;

    internal ServerBattleFrameStateSync()
    {
    }

    private BattleFrameEncoder? _encoder;

#if DE_DEBUG
    private (ServerMOBAAvatar Player, ulong Session, BattleHero Hero, ulong First)? _check;

    internal ulong BeginPropertyCheck(ServerMOBAAvatar player, BattleHero hero, ulong frame)
    {
        if (_check.HasValue)
        {
            return 0;
        }
        _check = (player, player.SessionCmpt.ClientSessionId, hero, frame + 1);
        return frame + 1;
    }

    private void AdvancePropertyCheck(ServerBattle battle)
    {
        if (_check is not { } run)
        {
            return;
        }
        if (!battle.Players.TryGetControlledEntityId(battle.BattleId, run.Player, out var id) || id != run.Hero.Id
            || run.Player.SessionCmpt.ClientSessionId != run.Session || !run.Player.SessionCmpt.IsClientReady)
        {
            run.Hero.Attributes.ResetPropertyProbe();
            battle.Recorder?.Probe(run.Hero.Id, -1);
            _check = null;
            return;
        }
        int step = checked((int)(battle.CurrentFrameID - run.First));
        run.Hero.Attributes.ApplyPropertyProbe(step);
        battle.Recorder?.Probe(run.Hero.Id, step);
        if (step == BattleEntityAttributeComponent.ProbeSteps - 1)
        {
            _check = null;
        }
    }
#endif

    /// <summary>最近至少向一名成员成功提交快照的帧号。</summary>
    public ulong LastSnapshotFrameID { get; private set; }

    internal void Init(ServerMOBASpace room, BattleInstance battle)
    {
        _room = room;
        _encoder = new BattleFrameEncoder(battle);
    }

    internal void RemovePlayer(Guid avatarId) => _sent.Remove(avatarId);

    internal void AfterFixedTick(ServerBattle battle, long serverTimeUs)
    {
#if DE_DEBUG
        AdvancePropertyCheck(battle);
#endif
        _encoder!.PrepareFrame();
        battle.RecordFrame();
        ulong frameID = battle.CurrentFrameID;
        ReadOnlyMemory<byte>? full = null;
        ReadOnlyMemory<byte>? delta = null;

        foreach (ServerMOBAAvatar player in _room!.AvatarManageCmpt.Avatars.Values)
        {
            if (player.IsLoggingOut || !player.SessionCmpt.IsClientReady)
            {
                continue;
            }

            ulong sessionId = player.SessionCmpt.ClientSessionId;
            bool first = !_sent.TryGetValue(player.Guid, out var previous) || previous.SessionId != sessionId;
            if (!first && previous.LastFrameID != frameID - 1)
            {
                // 同一会话缺失上一帧时不能再发送依赖它的差异。
                continue;
            }

#if DE_DEBUG
            // 首个样本包含非空容器，仅为发起者重发一次 Full，其他成员仍接收 Delta。
            first |= _check is { } run && run.First == frameID && run.Player == player;
#endif
            var type = first ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
            ref var payload = ref (first ? ref full : ref delta);
            payload ??= _encoder.Encode(type);
            if (!battle.Battle.IsInitialized)
            {
                return;
            }

            // 未绑定主控单位的房间成员仍然接收状态，确认号为零。
            battle.Input.TryGetInputProgress(player.Guid, sessionId, out uint ack, out sbyte margin);
            var snapshot = new BattleFrameSnapshot(frameID, serverTimeUs, ack, margin, type, payload.Value);
            if (!BattleFrameSnapshotCodec.TryEncode(snapshot, out var message) || !player.SendBattleState(battle.BattleId, message))
            {
                _sent[player.Guid] = (sessionId, 0);
                DELogger.Error(nameof(ServerBattleFrameStateSync),
                    $"Snapshot delivery stopped for battle {battle.BattleId}, player {player.Guid}, frame {frameID}.");
                continue;
            }

            _sent[player.Guid] = (sessionId, frameID);
            LastSnapshotFrameID = frameID;
        }
    }

    /// <summary>释放房间引用、快照缓冲区和各会话的发送记录。</summary>
    internal void UnInit()
    {
        _room = null;
        _encoder = null;
#if DE_DEBUG
        _check = null;
#endif
        LastSnapshotFrameID = 0;
        _sent.Clear();
    }
}
