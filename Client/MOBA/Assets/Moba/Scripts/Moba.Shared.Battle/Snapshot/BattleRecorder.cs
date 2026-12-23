#if DE_SERVER
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Moba.Battle
{
    /// <summary>可选的单局录制。只观察已执行操作，帧末复用正式快照编码器，不写玩家 ACK 或会话信息。</summary>
    public sealed class BattleRecorder : IDisposable
    {
        private readonly BattleInstance _battle;
        private readonly BinaryWriter _writer;
        private readonly List<ReplayEvent> _events = new();
        private readonly MemoryStream _buffer = new();
        private readonly BinaryWriter _data;
        private int _count;
        private bool _closed;

        public BattleRecorder(BattleInstance battle, Stream output)
        {
            _battle = battle;
            _writer = new BinaryWriter(output, Encoding.UTF8, false);
            _data = new BinaryWriter(_buffer);
            try
            {
                if (battle.CurrentFrameID != 0 || battle.Recorder != null) throw new InvalidOperationException("Record from initialization only.");
                var init = battle.GetSystem<BattleInitDataSystem>().Data;
                _writer.Write(BattleReplayFile.Magic);
                _writer.Write(BattleInstance.FrameRate);
                _writer.Write(typeof(BattleInstance).Module.ModuleVersionId.ToByteArray());
                _writer.Write(BattleStateDigest.MapHash(battle.GetSystem<BattleNavigationSystem>().Map));
                _writer.Write(init.BattleId.ToByteArray());
                _writer.Write(BattleInitDataCodec.Encode(init));
                battle.Recorder = this;
            }
            catch
            {
                _writer.Dispose();
                _data.Dispose();
                throw;
            }
        }

        internal void Input(BattleEntityId id, BattleInput input, BattleCommandResult result) =>
            _events.Add(new ReplayEvent(ReplayEventKind.Command, id, input, result));

        internal void Clear(BattleEntityId id, bool duringInput) =>
            _events.Add(new ReplayEvent(duringInput ? ReplayEventKind.ClearControl : ReplayEventKind.Unbind, id));

        public void Change(BattleEntityId id, BattleChange change) =>
            _events.Add(new ReplayEvent(ReplayEventKind.Change, id, change: change));

        public void Probe(BattleEntityId id, int step) => _events.Add(new ReplayEvent(ReplayEventKind.Probe, id, probe: step));

        public void EndFrame(BattleFrameEncoder encoder, uint lastEntityId)
        {
            int step = checked(_count + 1);
            if ((ulong)step != _battle.CurrentFrameID) throw new InvalidOperationException("Expected consecutive completed steps.");
            var full = encoder.Encode(BattleFrameSnapshotType.Full);
            var digest = BattleStateDigest.Capture(_battle, full.Span, lastEntityId);
            var snapshot = BattleReplayFile.TypeAt(step) == BattleFrameSnapshotType.Full ? full : encoder.Encode(BattleFrameSnapshotType.Delta);
            _buffer.SetLength(0);
            _data.Write(step);
            _data.Write(digest.Sync);
            _data.Write(digest.Simulation);
            _data.Write(_events.Count);
            foreach (var item in _events) item.Write(_data);
            _data.Write(snapshot.Length);
            _data.Write(snapshot.Span);
            if (_buffer.Length > 1024 * 1024) throw new InvalidDataException("Replay frame too large.");
            _writer.Write((int)_buffer.Length);
            _writer.Write(_buffer.GetBuffer(), 0, (int)_buffer.Length);
            _count = step;
            _events.Clear();
        }

        public void Dispose()
        {
            if (_closed) return;
            _closed = true;
            _battle.Recorder = null;
            _data.Dispose();
            try
            {
                _writer.Write(0);
                _writer.Write(_count);
            }
            finally
            {
                _writer.Dispose();
            }
        }
    }
}
#endif
