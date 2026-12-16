using System;

namespace Moba.Battle
{
    /// <summary>只在一局内标识实体。零为无效值，跨局引用必须同时校验 BattleId。</summary>
    public readonly struct BattleEntityId : IEquatable<BattleEntityId>
    {
        public BattleEntityId(uint value)
        {
            Value = value;
        }

        public uint Value { get; }
        public bool IsValid => Value != 0;

        public bool Equals(BattleEntityId other) => Value == other.Value;
        public override bool Equals(object obj) => obj is BattleEntityId other && Equals(other);
        public override int GetHashCode() => Value.GetHashCode();
        public static bool operator ==(BattleEntityId left, BattleEntityId right) => left.Equals(right);
        public static bool operator !=(BattleEntityId left, BattleEntityId right) => !left.Equals(right);
    }
}
