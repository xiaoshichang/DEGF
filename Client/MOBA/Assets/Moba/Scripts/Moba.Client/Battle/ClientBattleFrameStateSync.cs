using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using FixedTick;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按序暂存本局快照。逻辑步开始时才交付权威状态，独立于本地模拟时钟和渲染姿态。</summary>
    public sealed class ClientBattleFrameStateSync
    {
        // 可靠链路可能集中交付多秒的小差异。按消息字节限制积压，按份数限制单步开销。
        private const int MaxPendingBytes = 1024 * 1024;
        private const int MaxSnapshotsPerStep = 64;
        private const int HistoryCapacity = 64;
        private readonly Queue<(BattleFrameSnapshot Snapshot, int Bytes)> _pending = new Queue<(BattleFrameSnapshot, int)>();
        private int _pendingBytes;
        private readonly FrameHistory<BattleAuthoritativeFrame> _history =
            new FrameHistory<BattleAuthoritativeFrame>(HistoryCapacity, () => new BattleAuthoritativeFrame());
        private readonly ClientBattle _owner;

        internal ClientBattleFrameStateSync(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>全量建立独立的权威状态，差异在上一帧权威状态上应用。返回 false 时不得提交部分结果。</summary>
        public Func<BattleFrameSnapshot, bool> ApplyState { get; set; }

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

            _pending.Enqueue((snapshot, message.Length));
            _pendingBytes += message.Length;
            LastReceivedServerFrameID = snapshot.ServerFrameID;
        }

        /// <summary>按序分批消费快照，不跳过积压的差异帧。应用成功后才发布对应的时间锚点和累计输入确认。</summary>
        internal void BeforeFixedTick()
        {
            for (int i = 0; i < MaxSnapshotsPerStep && _pending.Count > 0; ++i)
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

                bool applied = ApplyState?.Invoke(snapshot) ?? snapshot.Payload.IsEmpty;
                if (!_owner.Battle.IsInitialized)
                {
                    return;
                }
                if (!applied)
                {
                    Stop("Failed to apply authoritative state.");
                    return;
                }

                // 全量可以从任意帧开始。跨过缺口时，从新基准重新记录连续历史。
                if (snapshot.Type == BattleFrameSnapshotType.Full && snapshot.ServerFrameID - 1 != LastAppliedServerFrameID)
                {
                    _history.Clear();
                }
                // 零表示本帧没有新的确认，历史中保留先前的累计值。
                if (ack > LastProcessedCommandSeq)
                {
                    LastProcessedCommandSeq = ack;
                    _owner.Input.Acknowledge(ack);
                }
                ServerTimeUs = snapshot.ServerTimeUs;
                // 下一份差异会覆盖实体状态，必须在这里逐帧保存，空差异也占一帧。
                _history.TryGet(LastAppliedServerFrameID, out var previous);
                _history.Add(snapshot.ServerFrameID).Capture(_owner.Battle, snapshot, LastProcessedCommandSeq, previous);
            }
        }

        private void Stop(string reason)
        {
            IsStopped = true;
            _pending.Clear();
            _pendingBytes = 0;
            DELogger.Error(nameof(ClientBattleFrameStateSync), $"Snapshot sync stopped at server frame {LastAppliedServerFrameID}. {reason}");
        }

        /// <summary>释放队列中的 RPC 数组、权威状态回调及本局接收进度。</summary>
        internal void UnInit()
        {
            _pending.Clear();
            _pendingBytes = 0;
            ApplyState = null;
            LastReceivedServerFrameID = 0;
            _history.Clear();
            ServerTimeUs = 0;
            LastProcessedCommandSeq = 0;
            IsStopped = false;
        }
    }
}
