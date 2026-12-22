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
        _encoder!.PrepareFrame();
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
        LastSnapshotFrameID = 0;
        _sent.Clear();
    }
}
