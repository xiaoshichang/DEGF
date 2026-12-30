#if UNITY_EDITOR || DEVELOPMENT_BUILD
#define DE_DEBUG
#endif

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>按实际消费顺序写 JSON。仅暂存当前步的操作，结束时写入最后的时间标记。</summary>
    public sealed class BattleRecorder : IDisposable
    {
        private readonly BattleInstance _battle;
        private readonly Stream _output;
        private readonly DataContractJsonSerializer _operation = new(typeof(BattleCase.Operation));
        private readonly List<ReplayOperation> _operations = new();
        private int _count;
        private bool _hasInputs;
        private bool _closed;

        public BattleRecorder(BattleInstance battle, Stream output)
        {
            _battle = battle;
            _output = output;
            try
            {
                if (battle.CurrentFrameID != 0 || battle.Recorder != null)
                {
                    throw new InvalidOperationException("Record from initialization only.");
                }
                var init = battle.GetSystem<BattleInitDataSystem>().Data;
                Write("{\"initial\":");
                new DataContractJsonSerializer(typeof(BattleCase.InitialState)).WriteObject(output, new BattleCase.InitialState
                {
                    BattleId = init.BattleId, StartTimeUs = init.BattleStartTimeUs, Seed = init.RandomSeed,
                    NavigationVersion = BattleNavigationMap.AlgorithmVersion,
                    MapHash = battle.GetSystem<BattleNavigationSystem>().Map.ContentHash.ToString("X16"),
                    Heroes = init.Heroes.Select(h => new BattleCase.Hero
                    {
                        Seat = h.Seat.SeatId, HeroId = h.Seat.HeroId, EntityId = h.EntityId.Value, AvatarId = h.Seat.AvatarId,
                        Position = Vector(h.SpawnPosition), Direction = Vector(h.SpawnDirection)
                    }).ToArray()
                });
                Write(",\"inputs\":[");
                battle.Recorder = this;
            }
            catch
            {
                output.Dispose();
                throw;
            }
        }

        private static decimal[] Vector(FixedVector2 value) => new[] { (decimal)value.X, (decimal)value.Y };

        // 回放用向上取整定位逻辑步。向下截到微秒，避免 1/30 秒的小数舍入到下一步。
        private static decimal Seconds(int step) => step * 1000000L / BattleInstance.FrameRate / 1000000m;

        private void Write(string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            _output.Write(bytes, 0, bytes.Length);
        }

        internal void Command(BattleEntityId id, uint sequence, in BattleCommand command)
        {
            if (!BattleCommandCodec.TryEncode(sequence, _battle.CurrentFrameID + 1, command, out _, out var input))
            {
                throw new InvalidDataException("Cannot record battle command.");
            }
            Input(id, input);
        }

        internal void Input(BattleEntityId id, BattleInput input) =>
            _operations.Add(new ReplayOperation(ReplayOperationKind.Command, id, input));

        internal void Clear(BattleEntityId id, bool duringInput) =>
            _operations.Add(new ReplayOperation(duringInput ? ReplayOperationKind.ClearControl : ReplayOperationKind.Unbind, id));

        public void Change(BattleEntityId id, BattleChange change) =>
            _operations.Add(new ReplayOperation(ReplayOperationKind.Change, id, change: change));

#if DE_DEBUG
        public void Probe(BattleEntityId id, int step) => _operations.Add(new ReplayOperation(ReplayOperationKind.Probe, id, probe: step));
#endif

        private void FlushInputs(int step)
        {
            foreach (var item in _operations)
            {
                var op = new BattleCase.Operation { At = Seconds(step), Actor = checked((int)item.Entity.Value), Op = item.Kind.ToString() };
                if (item.Kind == ReplayOperationKind.Command)
                {
                    op.Sequence = item.Input.CommandSeq;
                    op.TargetFrame = item.Input.TargetFrameID;
                    op.CommandType = item.Input.CommandType;
                    op.Payload = item.Input.Payload.ToArray();
                }
                else if (item.Kind == ReplayOperationKind.Change)
                {
                    var change = item.Change;
                    op.Op = change.Kind.ToString();
                    if (change.Combat != null)
                    {
                        change.Combat.Write(op);
                    }
                    else if (change.Handle != 0)
                    {
                        op.Handle = change.Handle;
                    }
                    else
                    {
                        op.Amount = change.Amount;
                    }
                    if (change.Kind is BattleChangeKind.Add or BattleChangeKind.Update)
                    {
                        op.Attribute = change.Modifier.Attribute.ToString();
                        op.Modifier = change.Modifier.Operation.ToString();
                        op.Magnitude = change.Modifier.Magnitude.ToDecimal();
                    }
                }
#if DE_DEBUG
                else if (item.Kind == ReplayOperationKind.Probe)
                {
                    op.Probe = item.Probe;
                }
#endif
                WriteInput(op);
            }
            _operations.Clear();
        }

        private void WriteInput(BattleCase.Operation op)
        {
            if (_hasInputs)
            {
                _output.WriteByte((byte)',');
            }
            _operation.WriteObject(_output, op);
            _hasInputs = true;
        }

        public void EndInitial()
        {
            if (_battle.CurrentFrameID != 0)
            {
                throw new InvalidOperationException("Initial setup already ended.");
            }
            FlushInputs(0);
        }

        public void EndFrame()
        {
            int step = checked(_count + 1);
            if ((ulong)step != _battle.CurrentFrameID)
            {
                throw new InvalidOperationException("Expected consecutive completed steps.");
            }
            FlushInputs(step);
            _count = step;
        }

        public void Dispose()
        {
            if (_closed)
            {
                return;
            }
            _closed = true;
            _battle.Recorder = null;
            try
            {
                WriteInput(new BattleCase.Operation { At = Seconds(_count), Op = "End" });
                Write("]}");
            }
            finally
            {
                _output.Dispose();
            }
        }
    }
}
