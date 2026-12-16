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

    /// <summary>只读采集本帧公共状态，同一类型每帧最多调用一次。结果在本帧发送结束前保持有效。</summary>
    public Func<BattleFrameSnapshotType, ReadOnlyMemory<byte>>? CaptureState { get; set; }

    /// <summary>最近至少向一名成员成功提交快照的帧号。</summary>
    public ulong LastSnapshotFrameID { get; private set; }

    internal void Init(ServerMOBASpace room) => _room = room;

    internal void RemovePlayer(Guid avatarId) => _sent.Remove(avatarId);

    internal void AfterFixedTick(ServerBattle battle, long serverTimeUs)
    {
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

            var type = first ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
            ref var payload = ref (first ? ref full : ref delta);
            payload ??= CaptureState?.Invoke(type) ?? ReadOnlyMemory<byte>.Empty;
            if (!battle.Battle.IsInitialized)
            {
                return;
            }

            // 未绑定主控单位的房间成员仍然接收状态，确认号为零。
            uint ack = battle.Input.TryGetLastProcessedCommandSeq(player.Guid, sessionId, out var seq) ? seq : 0;
            var snapshot = new BattleFrameSnapshot(frameID, serverTimeUs, ack, type, payload.Value);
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

    /// <summary>释放房间引用、采集回调和各会话的发送记录。</summary>
    internal void UnInit()
    {
        _room = null;
        CaptureState = null;
        LastSnapshotFrameID = 0;
        _sent.Clear();
    }
}
