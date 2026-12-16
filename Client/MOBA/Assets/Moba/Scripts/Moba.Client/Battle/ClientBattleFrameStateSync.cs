using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>按序暂存本局快照。逻辑步开始时才交付权威状态，独立于本地模拟时钟和渲染姿态。</summary>
    public sealed class ClientBattleFrameStateSync
    {
        private const int Capacity = 64;
        private readonly Queue<BattleSnapshot> _pending = new Queue<BattleSnapshot>(Capacity);
        private readonly ClientBattle _owner;

        internal ClientBattleFrameStateSync(ClientBattle owner)
        {
            _owner = owner;
        }

        /// <summary>全量建立独立的权威状态，差异在上一帧权威状态上应用。返回 false 时不得提交部分结果。</summary>
        public Func<BattleSnapshot, bool> ApplyState { get; set; }

        public ulong LastReceivedServerTick { get; private set; }
        public ulong LastAppliedServerTick { get; private set; }
        public long ServerTimeUs { get; private set; }
        public uint LastProcessedCommandSeq { get; private set; }
        public bool IsStopped { get; private set; }

        /// <summary>网络回调只校验公共头和帧序，旧帧忽略，缺帧或队列已满时停止接收。</summary>
        internal void Receive(byte[] message)
        {
            if (IsStopped)
            {
                return;
            }
            if (!BattleSnapshotCodec.TryDecode(message, out var snapshot))
            {
                Stop("Invalid snapshot header.");
                return;
            }
            if (snapshot.ServerTick <= LastReceivedServerTick)
            {
                return;
            }
            if (snapshot.Type == BattleSnapshotType.Delta
                && (LastReceivedServerTick == 0 || snapshot.ServerTick != LastReceivedServerTick + 1))
            {
                Stop("Missing previous snapshot.");
                return;
            }
            if (_pending.Count == Capacity)
            {
                Stop("Snapshot queue is full.");
                return;
            }

            _pending.Enqueue(snapshot);
            LastReceivedServerTick = snapshot.ServerTick;
        }

        /// <summary>按序消费所有到达的快照。应用成功后才发布对应的时间锚点和累计输入确认。</summary>
        internal void BeforeFixedTick()
        {
            while (_pending.Count > 0)
            {
                var snapshot = _pending.Dequeue();
                uint ack = snapshot.LastProcessedCommandSeq;
                if ((LastAppliedServerTick != 0 && snapshot.ServerTimeUs <= ServerTimeUs)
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

                LastAppliedServerTick = snapshot.ServerTick;
                ServerTimeUs = snapshot.ServerTimeUs;
                // 没有绑定主控单位时，零表示本帧没有新的输入确认。
                if (ack != 0)
                {
                    LastProcessedCommandSeq = ack;
                }
            }
        }

        private void Stop(string reason)
        {
            IsStopped = true;
            _pending.Clear();
            DELogger.Error(nameof(ClientBattleFrameStateSync), $"Snapshot sync stopped at server tick {LastAppliedServerTick}. {reason}");
        }

        /// <summary>释放队列中的 RPC 数组、权威状态回调及本局接收进度。</summary>
        internal void UnInit()
        {
            _pending.Clear();
            ApplyState = null;
            LastReceivedServerTick = 0;
            LastAppliedServerTick = 0;
            ServerTimeUs = 0;
            LastProcessedCommandSeq = 0;
            IsStopped = false;
        }
    }
}
