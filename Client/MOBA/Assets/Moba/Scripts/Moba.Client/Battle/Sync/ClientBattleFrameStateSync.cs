using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按序暂存本局快照。每轮更新先提交权威状态，再刷新时间轴和推进预测。</summary>
    public sealed class ClientBattleFrameStateSync
    {
        // 可靠链路可能集中交付多秒的小差异。按消息字节限制积压，按份数限制单次更新开销。
        private const int MaxPendingBytes = 1024 * 1024;
        private const int MaxSnapshotsPerUpdate = 64;
        private const int HistoryCapacity = 64;
        private readonly Queue<(BattleFrameSnapshot Snapshot, int Bytes)> _pending = new Queue<(BattleFrameSnapshot, int)>();
        private int _pendingBytes;
        private readonly FrameHistory<BattleAuthoritativeFrame> _history =
            new FrameHistory<BattleAuthoritativeFrame>(HistoryCapacity, () => new BattleAuthoritativeFrame());
        private readonly ClientBattle _owner;
        private BattleFrameStateCodec _codec;
        private BattleFrameState _staging = new BattleFrameState();

        internal ClientBattleFrameStateSync(ClientBattle owner)
        {
            _owner = owner;
        }

        internal void Init() => _codec = new BattleFrameStateCodec(_owner.Battle);

        public ulong LastReceivedServerFrameID { get; private set; }
        public ulong OldestServerFrameID => _history.OldestFrameID;
        public ulong LastAppliedServerFrameID => _history.LatestFrameID;
        public long ServerTimeUs { get; private set; }
        public uint LastProcessedCommandSeq { get; private set; }
        public bool IsStopped { get; private set; }

        /// <summary>按服务器帧号读取权威状态。只读视图不能跨槽位覆盖或清空使用。</summary>
        public bool TryGetFrame(ulong serverFrameID, out AuthoritativeFrameInfo frame)
        {
            bool found = _history.TryGet(serverFrameID, out var slot);
            frame = found ? slot.Info : default;
            return found;
        }

        /// <summary>网络回调只校验公共头和帧序，旧帧忽略，缺帧或超出字节上限时停止接收。</summary>
        internal void Receive(byte[] message)
        {
            if (IsStopped || !_owner.Timeline.IsInitialized)
            {
                return;
            }
            if (!BattleFrameSnapshotCodec.TryDecode(message, out var snapshot))
            {
                Stop("Invalid snapshot header.");
                return;
            }
            if (snapshot.ServerFrameID <= LastReceivedServerFrameID)
            {
                return;
            }
            if (snapshot.Type == BattleFrameSnapshotType.Delta
                && (LastReceivedServerFrameID == 0 || snapshot.ServerFrameID != LastReceivedServerFrameID + 1))
            {
                Stop("Missing previous snapshot.");
                return;
            }
            if (_pendingBytes + message.Length > MaxPendingBytes)
            {
                Stop($"Snapshot backlog exceeds {MaxPendingBytes} bytes at incoming frame {snapshot.ServerFrameID}.");
                return;
            }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
            _owner.Traffic.Received(snapshot.Type, message.Length);
#endif
            _pending.Enqueue((snapshot, message.Length));
            _pendingBytes += message.Length;
            LastReceivedServerFrameID = snapshot.ServerFrameID;
        }

        /// <summary>按序分批消费快照，不跳过积压的差异帧。应用成功后才发布对应的时间锚点和累计输入确认。</summary>
        internal void ApplyPending()
        {
            for (int i = 0; i < MaxSnapshotsPerUpdate && _pending.Count > 0; ++i)
            {
                var (snapshot, bytes) = _pending.Dequeue();
                _pendingBytes -= bytes;
                uint ack = snapshot.LastProcessedCommandSeq;
                if (!_owner.Timeline.MatchesFrameTime(snapshot.ServerFrameID, snapshot.ServerTimeUs)
                    || ack > _owner.Input.LastSentCommandSeq || (ack != 0 && ack < LastProcessedCommandSeq))
                {
                    Stop("Invalid snapshot time or command acknowledgement.");
                    return;
                }

                _history.TryGet(LastAppliedServerFrameID, out var previous);
                if (!_codec.TryDecode(snapshot, previous?.State, _staging))
                {
                    Stop("Failed to decode authoritative state.");
                    return;
                }

                _owner.Battle.ApplyProxyState(_staging);
                // 全量可以从任意帧开始。跨过缺口时，从新基准重新记录连续历史。
                bool gap = snapshot.Type == BattleFrameSnapshotType.Full && LastAppliedServerFrameID != 0
                    && snapshot.ServerFrameID - 1 != LastAppliedServerFrameID;
                if (gap)
                {
                    _history.Clear();
                }
                // 零表示本帧没有新的确认，历史中保留先前的累计值。
                _owner.Input.ApplyLife(_staging);
                if (ack > LastProcessedCommandSeq)
                {
                    LastProcessedCommandSeq = ack;
                    _owner.Input.Acknowledge(ack, snapshot.InputArrivalMargin, _staging);
                }
                ServerTimeUs = snapshot.ServerTimeUs;
                // 空差异也有独立的帧末时间和确认号。禁止从正在模拟的实体回采基准。
                _owner.Prediction.Attack?.Observe(_staging, LastProcessedCommandSeq);
                _history.Add(snapshot.ServerFrameID).Commit(ref _staging, ServerTimeUs, LastProcessedCommandSeq);
                _owner.Timeline.RecordSnapshot(ServerTimeUs, gap);
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                _owner.PropertyCheck.Observe(this, snapshot);
#endif
            }
        }

        private void Stop(string reason)
        {
            IsStopped = true;
            _pending.Clear();
            _pendingBytes = 0;
            DELogger.Error(nameof(ClientBattleFrameStateSync), $"Snapshot sync stopped at server frame {LastAppliedServerFrameID}. {reason}");
        }

        /// <summary>释放队列中的 RPC 数组、状态编解码器及本局接收进度。</summary>
        internal void UnInit()
        {
            _pending.Clear();
            _pendingBytes = 0;
            _codec = null;
            LastReceivedServerFrameID = 0;
            _history.Clear();
            ServerTimeUs = 0;
            LastProcessedCommandSeq = 0;
            IsStopped = false;
        }
    }
}
