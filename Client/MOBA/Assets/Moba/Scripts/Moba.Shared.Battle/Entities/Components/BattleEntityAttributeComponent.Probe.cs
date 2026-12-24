#if UNITY_EDITOR || DEVELOPMENT_BUILD || (DE_SERVER && DEBUG)
using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    // 位号由 SG 决定。重复的固定结构确保属性掩码跨过第 64 位。
    public struct ProbeOctet
    {
        [BattleProperty] public byte A, B, C, D, E, F, G, H;

        internal ProbeOctet(int seed)
        {
            A = (byte)seed;
            B = (byte)(seed + 1);
            C = (byte)(seed + 2);
            D = (byte)(seed + 3);
            E = (byte)(seed + 4);
            F = (byte)(seed + 5);
            G = (byte)(seed + 6);
            H = (byte)(seed + 7);
        }
    }

    public enum ProbeMode : short
    {
        None,
        First = -11,
        Second = 500
    }

    public struct ProbeRow
    {
        [BattleProperty] public int Id;
        [BattleProperty] public FixedPoint Value { get; set; }
        public int Local;
    }

    public struct ProbePacket
    {
        [BattleProperty] public bool Flag;
        [BattleProperty] public byte U8;
        [BattleProperty] public sbyte I8;
        [BattleProperty] public short I16;
        [BattleProperty] public ushort U16;
        [BattleProperty] public int I32;
        [BattleProperty] public uint U32;
        [BattleProperty] public long I64;
        [BattleProperty] public ulong U64;
        [BattleProperty] public ProbeMode Mode;
        [BattleProperty] public FixedVector2 Position;
        [BattleProperty] public ProbeRow Row { get; set; }
        [BattleProperty] public ProbeOctet BlockA, BlockB, BlockC, BlockD, BlockE;
        public int Local;
    }

    public sealed partial class BattleEntityAttributeComponent
    {
        public const int ProbeSteps = 7;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public ProbePacket Probe { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleAttributeData<int> ProbeValue { get; } = new(default, 0);

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 4)]
        public List<int> ProbeList { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 3)]
        public List<ProbeRow> ProbeRows { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 3)]
        public Dictionary<ulong, ProbeRow> ProbeMap { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 2)]
        public Dictionary<int, FixedPoint> ProbeTimes { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 1)]
        public Dictionary<uint, short> ProbeUnsigned { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 1)]
        public Dictionary<long, bool> ProbeSigned { get; } = new();

#if !DE_SERVER
        // 使用独立实例逐帧静默还原。预测校正可能在一轮内跨过多份权威快照。
        public sealed class ProbeReader
        {
            private readonly BattleEntityAttributeComponent _target;
            public int Notifications { get; private set; }

            public ProbeReader(BattleEntityAttributeComponent source)
            {
                _target = new BattleEntityAttributeComponent(source.Basis, new BattleEntityMovementComponent(), new BattleEntityResourceComponent())
                {
                    Probe = new ProbePacket { Local = -7, Row = new ProbeRow { Local = -8 } }
                };
                _target.ProbeValue.Changed += (_, _) => Notifications++;
            }

            public BattleEntityAttributeComponent Read(in BattleEntityAttributeValues snapshot)
            {
                snapshot.Restore(_target);
                _target.RestoreDerived(snapshot);
                return _target;
            }
        }
#endif
        private static ProbeRow Row(int id, int value) => new ProbeRow { Id = id, Value = value, Local = -99 };

        /// <summary>仅在发起者的权威英雄上逐步改变调试数据。最后一步还原全部调试字段。</summary>
        public void ApplyPropertyProbe(int step)
        {
            EnsureWritable();
            Owner.GetComponent<BattleEntityActionComponent>().Probe(step);
            switch (step)
            {
                case 0:
                    Probe = new ProbePacket
                    {
                        Flag = true, U8 = byte.MaxValue, I8 = sbyte.MinValue, I16 = short.MinValue, U16 = ushort.MaxValue,
                        I32 = int.MinValue, U32 = uint.MaxValue, I64 = long.MinValue, U64 = ulong.MaxValue,
                        Mode = ProbeMode.First, Position = new FixedVector2(-3, 4), Row = Row(71, 15), Local = 42,
                        BlockA = new(1), BlockB = new(9), BlockC = new(17), BlockD = new(25), BlockE = new(33)
                    };
                    ProbeValue.SetResourceValue(123);
                    ProbeList.AddRange(new[] { 1, 2, 3 });
                    ProbeRows.Add(Row(1, 10));
                    ProbeRows.Add(Row(2, 20));
                    ProbeMap.Add(ulong.MaxValue, Row(8, 80));
                    ProbeMap.Add(3, Row(3, 30));
                    ProbeMap.Add(0, Row(1, 10));
                    ProbeTimes.Add(-5, FixedPoint.FromRatio(1, 10000));
                    ProbeUnsigned.Add(uint.MaxValue, short.MaxValue);
                    ProbeSigned.Add(long.MinValue, true);
                    break;
                case 1:
                    Probe = new ProbePacket
                    {
                        U8 = 1, I8 = sbyte.MaxValue, I16 = short.MaxValue, U16 = 2,
                        I32 = int.MaxValue, U32 = 42, I64 = long.MaxValue, U64 = 1UL << 63,
                        Mode = ProbeMode.Second, Position = new FixedVector2(FixedPoint.FromRatio(-1, 10000), 7),
                        Row = Row(71, 16), Local = 43,
                        BlockA = new(81), BlockB = new(89), BlockC = new(97), BlockD = new(105), BlockE = new(113)
                    };
                    ProbeValue.SetResourceValue(-456);
                    ProbeList[1] = -2;
                    ProbeList.Add(0);
                    ProbeRows[0] = Row(1, 11);
                    ProbeRows.Add(Row(3, 30));
                    ProbeMap.Remove(3);
                    ProbeMap[0] = Row(1, 11);
                    ProbeMap.Add(2, Row(2, 20));
                    ProbeTimes[-5] = FixedPoint.FromRatio(-125, 100);
                    ProbeTimes.Add(7, 2);
                    ProbeUnsigned[uint.MaxValue] = -1;
                    ProbeSigned[long.MinValue] = false;
                    break;
                case 2:
                    var packet = Probe;
                    packet.Row = Row(72, 16);
                    Probe = packet;
                    ProbeList.RemoveAt(0);
                    ProbeRows.RemoveAt(1);
                    ProbeMap.Remove(0);
                    ProbeTimes.Remove(-5);
                    break;
                case 3:
                    // 最终同步状态不变。未标记数据、本帧新增又撤销的修改都不应传到客户端。
                    var transient = Probe;
                    transient.Local = 999;
                    Probe = transient;
                    ProbeValue.SetResourceValue(789);
                    ProbeValue.SetResourceValue(-456);
                    ProbeMap.Add(42, Row(42, 42));
                    ProbeMap.Remove(42);
                    break;
                case 4:
                    ClearProbeCollections();
                    break;
                case 5:
                    ProbeList.Add(0);
                    ProbeRows.Add(Row(0, 0));
                    ProbeMap.Add(0, Row(0, 0));
                    ProbeTimes.Add(0, 0);
                    ProbeUnsigned.Add(0, 0);
                    ProbeSigned.Add(0, false);
                    break;
                case 6:
                    ResetPropertyProbe();
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(step));
            }
        }

        public void ResetPropertyProbe()
        {
            Owner.GetComponent<BattleEntityActionComponent>().End();
            ClearProbeCollections();
            ProbeValue.SetResourceValue(0);
            Probe = default;
        }

        private void ClearProbeCollections()
        {
            ProbeList.Clear();
            ProbeRows.Clear();
            ProbeMap.Clear();
            ProbeTimes.Clear();
            ProbeUnsigned.Clear();
            ProbeSigned.Clear();
        }
    }
}
#endif
