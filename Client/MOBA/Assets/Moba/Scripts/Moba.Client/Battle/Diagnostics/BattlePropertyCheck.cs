#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using Assets.Scripts.DE.Client.Core;
using FixedNumerics;
using Moba.Battle;
using UnityEngine;

namespace Moba.Client
{
    /// <summary>RPC 只确认起始帧。所有被检数值均来自当前对局的正式快照和客户端恢复后的组件。</summary>
    internal sealed class BattlePropertyCheck
    {
        private const string Tag = "battle.debug.properties";
        private BattleHero _hero;
        private BattleEntityAttributeComponent.ProbeReader _reader;
        private int _requestId;
        private double _deadline;
        private ulong _first;
        private int _seen;
        private int _lastLiveStep;
        private int _checks;
        private uint _firstAction;
        private string _sample;

        internal string Start(ClientBattle battle, ClientMOBAPlayerAvatar player)
        {
            if (_hero != null)
            {
                return "A property check is already running.";
            }
            if (battle.FrameStateSync.IsStopped || battle.FrameStateSync.LastAppliedServerFrameID == 0
                || !battle.Players.TryGetLocalEntityId(out var id)
                || battle.Battle.GetSystem<BattleEntitySystem>().GetEntity(id) is not BattleHero hero)
            {
                return "No active hero with an authoritative baseline.";
            }
            if (!player.CallServer("RequestBattlePropertyCheck", battle.BattleId, ++_requestId))
            {
                return "Failed to send property check RPC.";
            }
            _hero = hero;
            _reader = new BattleEntityAttributeComponent.ProbeReader(hero.Attributes);
            _deadline = Time.realtimeSinceStartupAsDouble + 10;
            _seen = _checks = 0;
            _lastLiveStep = -1;
            _first = 0;
            return $"Checking seat {hero.Seat.SeatId}. Waiting for authoritative snapshots.";
        }

        internal void Accept(int request, ulong first)
        {
            if (_hero == null || request != _requestId || _first != 0)
            {
                return;
            }
            if (first == 0)
            {
                Finish("Server already has a running property check.");
                return;
            }
            _first = first;
        }

        internal void Observe(ClientBattleFrameStateSync sync, BattleFrameSnapshot snapshot)
        {
            if (_hero == null || _first == 0 || snapshot.ServerFrameID < _first || _seen == BattleEntityAttributeComponent.ProbeSteps)
            {
                return;
            }
            var expected = _seen == 0 ? BattleFrameSnapshotType.Full : BattleFrameSnapshotType.Delta;
            if (snapshot.ServerFrameID != _first + (ulong)_seen || snapshot.Type != expected)
            {
                Finish($"Expected {expected} at {_first + (ulong)_seen}, received {snapshot.Type} at {snapshot.ServerFrameID}.");
                return;
            }
            try
            {
                VerifyHistory(sync, _seen);
                ++_seen;
                if (_seen == BattleEntityAttributeComponent.ProbeSteps)
                {
                    // 后续更新、清空容器后，重新检查原帧没有被修改。
                    for (int i = 0; i < _seen - 1; ++i)
                    {
                        VerifyHistory(sync, i);
                    }
                }
            }
            catch (InvalidOperationException error)
            {
                Finish(error.Message);
            }
        }

        private void VerifyHistory(ClientBattleFrameStateSync sync, int step)
        {
            ulong id = _first + (ulong)step;
            if (!sync.TryGetFrame(id, out var frame))
            {
                throw new InvalidOperationException($"Missing authoritative frame {id}.");
            }
            ref readonly var state = ref frame.Heroes[_hero.Seat.SeatId - 1];
            var values = state.Attributes;
            if (step == 0 && _seen == 0)
            {
                _firstAction = state.Action.ActionSequence;
            }
            _sample = $"history frame {id}";
            VerifyAction(state.Action, step);
            var restored = _reader.Read(values);
            Verify(restored, step, true);
            Equal("silent restore", 0, _reader.Notifications);
            Equal("Initial.MaxMana", _hero.Attributes.MaxMana.CurrentValue, values.MaxMana);
            Equal("Health.BaseValue", values.Health, restored.Health.BaseValue);
            Equal("Mana.BaseValue", values.Mana, restored.Mana.BaseValue);
        }

        internal void AfterPrediction(ClientBattleFrameStateSync sync)
        {
            if (_hero == null)
            {
                return;
            }
            if (sync.IsStopped || Time.realtimeSinceStartupAsDouble >= _deadline)
            {
                Finish(sync.IsStopped ? "Snapshot sync stopped." : "Timed out waiting for the RPC or authoritative snapshots.");
                return;
            }
            if (_lastLiveStep == _seen - 1)
            {
                return;
            }
            try
            {
                // 代理每帧恢复，本人预测每批只恢复最后一帧。
                _lastLiveStep = _seen - 1;
                _sample = $"live frame {sync.LastAppliedServerFrameID} ({_hero.SimulationMode})";
                Verify(_hero.Attributes, _lastLiveStep, false);
                VerifyAction(_hero.Action.Current, _lastLiveStep);
                if (_seen == BattleEntityAttributeComponent.ProbeSteps)
                {
                    Finish(null);
                }
            }
            catch (InvalidOperationException error)
            {
                Finish(error.Message);
            }
        }

        internal void Cancel()
        {
            if (_hero != null)
            {
                Finish("Battle ended.");
            }
        }

        private void Finish(string error)
        {
            string progress = $"seat {_hero.Seat.SeatId} ({_hero.SimulationMode}), first {_first}, {_seen}/{BattleEntityAttributeComponent.ProbeSteps} frames, "
                + $"{_checks} checks";
            _hero = null;
            _reader = null;
            if (error == null)
            {
                DELogger.Info(Tag, $"PASS {progress}. Full, Delta, history and live component verified.");
            }
            else
            {
                DELogger.Error(Tag, $"FAIL {progress}. {error}");
            }
        }

        private void VerifyAction(BattleActionState action, int step)
        {
            if (step >= 4)
            {
                Equal("Action.End", default, action);
                return;
            }
            if (step == 3)
            {
                step = 2;
            }
            Equal("Action.Active", true, _firstAction != 0);
            Equal("Action.Sequence", step == 2 ? _firstAction + 1 : _firstAction, action.ActionSequence);
            Equal("Action.Slot", AbilitySlot.Skill1, action.Slot);
            Equal("Action.Phase", step == 1 ? AbilityPhase.Recovery : AbilityPhase.Windup, action.Phase);
            Equal("Action.Start", FixedPoint.FromRatio((long)_first + step, BattleInstance.FrameRate), action.PhaseStartTime);
            Equal("Action.Duration", FixedPoint.FromRatio(1, step == 1 ? 2 : 4), action.PhaseDuration);
        }

        private void Equal<T>(string path, T expected, T actual)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
            {
                throw new InvalidOperationException($"{_sample}, {path} expected {expected}, got {actual}.");
            }
            ++_checks;
        }

        private void CheckRow(string path, ProbeRow row, int id, int value)
        {
            Equal(path + ".Id", id, row.Id);
            Equal(path + ".Value", FixedPoint.FromInt(value), row.Value);
            Equal(path + ".Local", 0, row.Local);
        }

        private void CheckKey<K, V>(Dictionary<K, V> map, K key, V value)
        {
            Equal($"Key[{key}]", true, map.TryGetValue(key, out var actual));
            Equal($"Value[{key}]", value, actual);
        }

        private void Verify(BattleEntityAttributeComponent target, int step, bool history)
        {
            var p = target.Probe;
            bool first = step == 0, reset = step == 6;
            Equal("Probe.Local", history ? -7 : 0, p.Local);
            Equal("Row.Local", history ? -8 : 0, p.Row.Local);
            Equal("ProbeValue.BaseValue", 0, target.ProbeValue.BaseValue);
            Equal("ProbeValue.CurrentValue", reset ? 0 : first ? 123 : -456, target.ProbeValue.CurrentValue);
            Equal("Flag", first, p.Flag);
            Equal("U8", reset ? 0 : first ? 255 : 1, (int)p.U8);
            Equal("I8", reset ? 0 : first ? -128 : 127, (int)p.I8);
            Equal("I16", reset ? 0 : first ? -32768 : 32767, (int)p.I16);
            Equal("U16", reset ? 0 : first ? 65535 : 2, (int)p.U16);
            Equal("I32", reset ? 0 : first ? int.MinValue : int.MaxValue, p.I32);
            Equal("U32", reset ? 0u : first ? uint.MaxValue : 42u, p.U32);
            Equal("I64", reset ? 0L : first ? long.MinValue : long.MaxValue, p.I64);
            Equal("U64", reset ? 0UL : first ? ulong.MaxValue : 0x8000000000000000UL, p.U64);
            Equal("Mode", reset ? ProbeMode.None : first ? ProbeMode.First : ProbeMode.Second, p.Mode);
            Equal("Position", reset ? default : first ? new FixedVector2(-3, 4) : new FixedVector2((FixedPoint)(-0.0001m), 7), p.Position);
            Equal("Row.Id", reset ? 0 : step < 2 ? 71 : 72, p.Row.Id);
            Equal("Row.Value", FixedPoint.FromInt(reset ? 0 : first ? 15 : 16), p.Row.Value);
            int start = first ? 1 : 81;
            CheckBlock("BlockA", p.BlockA, reset, start);
            CheckBlock("BlockB", p.BlockB, reset, start + 8);
            CheckBlock("BlockC", p.BlockC, reset, start + 16);
            CheckBlock("BlockD", p.BlockD, reset, start + 24);
            CheckBlock("BlockE", p.BlockE, reset, start + 32);
            VerifyCollections(target, step);
        }

        private void CheckBlock(string name, ProbeOctet block, bool reset, int start)
        {
            var values = new[] { block.A, block.B, block.C, block.D, block.E, block.F, block.G, block.H };
            for (int i = 0; i < values.Length; i++)
            {
                Equal($"{name}[{i}]", reset ? 0 : start + i, (int)values[i]);
            }
        }

        private void VerifyCollections(BattleEntityAttributeComponent target, int step)
        {
            bool empty = step == 4 || step == 6;
            int[] list = step switch
            {
                0 => new[] { 1, 2, 3 },
                1 => new[] { 1, -2, 3, 0 },
                2 or 3 => new[] { -2, 3, 0 },
                5 => new[] { 0 },
                _ => Array.Empty<int>()
            };
            Equal("List.Count", list.Length, target.ProbeList.Count);
            for (int i = 0; i < list.Length; ++i)
            {
                Equal($"List[{i}]", list[i], target.ProbeList[i]);
            }
            Equal("Rows.Count", empty ? 0 : step == 5 ? 1 : step == 1 ? 3 : 2, target.ProbeRows.Count);
            Equal("Map.Count", empty ? 0 : step == 5 ? 1 : step < 2 ? 3 : 2, target.ProbeMap.Count);
            Equal("Times.Count", empty ? 0 : step == 1 ? 2 : 1, target.ProbeTimes.Count);
            Equal("Unsigned.Count", empty ? 0 : 1, target.ProbeUnsigned.Count);
            Equal("Signed.Count", empty ? 0 : 1, target.ProbeSigned.Count);
            if (empty)
            {
                return;
            }
            if (step == 5)
            {
                CheckRow("Rows[0]", target.ProbeRows[0], 0, 0);
                CheckMap(target, 0, 0, 0);
                CheckKey(target.ProbeTimes, 0, FixedPoint.Zero);
                CheckKey(target.ProbeUnsigned, 0u, (short)0);
                CheckKey(target.ProbeSigned, 0L, false);
                return;
            }
            CheckRow("Rows[0]", target.ProbeRows[0], 1, step == 0 ? 10 : 11);
            if (step < 2)
            {
                CheckRow("Rows[1]", target.ProbeRows[1], 2, 20);
                CheckMap(target, 0, 1, step == 0 ? 10 : 11);
                CheckKey(target.ProbeTimes, -5, step == 0 ? (FixedPoint)0.0001m : (FixedPoint)(-1.25m));
            }
            if (step > 0)
            {
                CheckRow("Rows[last]", target.ProbeRows[^1], 3, 30);
                CheckKey(target.ProbeTimes, 7, FixedPoint.FromInt(2));
            }
            CheckMap(target, ulong.MaxValue, 8, 80);
            CheckMap(target, step == 0 ? 3UL : 2UL, step == 0 ? 3 : 2, step == 0 ? 30 : 20);
            CheckKey(target.ProbeUnsigned, uint.MaxValue, step == 0 ? short.MaxValue : (short)-1);
            CheckKey(target.ProbeSigned, long.MinValue, step == 0);
        }

        private void CheckMap(BattleEntityAttributeComponent target, ulong key, int id, int value)
        {
            Equal($"Map[{key}]", true, target.ProbeMap.TryGetValue(key, out var row));
            CheckRow($"Map[{key}]", row, id, value);
        }
    }
}
#endif
