using System;
using System.IO;
using FixedNumerics;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    public enum BattleEventType : byte
    {
        HealthLost = 1, Healed = 2, ManaSpent = 3, ManaRestored = 4,
        ShieldAbsorbed = 5, DamageImmune = 6, DamageBlocked = 7, Death = 8, Respawn = 9,
        BasicAttackReleased = 10, SkillCommitted = 11, SkillHit = 12
    }

    /// <summary>序号是帧内下标。对局和帧号由外层提供，不在事件载荷中重复发送。</summary>
    public readonly struct BattleEventId
    {
        public readonly Guid BattleId;
        public readonly ulong FrameID;
        public readonly ushort Sequence;

        public BattleEventId(Guid battleId, ulong frameID, ushort sequence)
        {
            BattleId = battleId;
            FrameID = frameID;
            Sequence = sequence;
        }
    }

    /// <summary>权威模拟产生的表现事件。资源与吸收量为正数，其余为零。没有施加者时 Source 为零。</summary>
    public readonly struct BattleEvent : IEquatable<BattleEvent>
    {
        public readonly BattleEventType Type;
        public readonly BattleEntityId Source;
        public readonly BattleEntityId Target;
        public readonly int Amount;
        public readonly uint ActionSequence;

        // 提交和命中可能晚于主动作切换，不能再查询施法者的当前技能来推断表现。
        public readonly int AbilityId;
        public readonly AbilitySlot Slot;
        public readonly FixedVector2 Point;
        public readonly int ProjectileDefId;
        // 每次命中均标识同一枚弹道，穿透和弹射的中间命中不会销毁它。
        public readonly bool ProjectileDestroyed;
        public readonly uint ProjectileId;

        internal BattleEvent(BattleEventType type, BattleEntityId target, int amount, BattleEntityId source = default,
            uint actionSequence = 0, AbilitySlot slot = default, FixedVector2 point = default, int projectileDefId = 0,
            uint projectileId = 0, int abilityId = 0, bool projectileDestroyed = false)
        {
            Type = type;
            Target = target;
            Amount = amount;
            Source = source;
            ActionSequence = actionSequence;
            AbilityId = abilityId;
            Slot = slot;
            Point = point;
            ProjectileDefId = projectileDefId;
            ProjectileId = projectileId;
            ProjectileDestroyed = projectileDestroyed;
        }

        public bool Equals(BattleEvent other) =>
            Type == other.Type && Source == other.Source && Target == other.Target && Amount == other.Amount
            && ActionSequence == other.ActionSequence && AbilityId == other.AbilityId && Slot == other.Slot && Point == other.Point && ProjectileDefId == other.ProjectileDefId
            && ProjectileId == other.ProjectileId && ProjectileDestroyed == other.ProjectileDestroyed;
    }

    /// <summary>两步之间的外部变更属于下一步。帧末冻结一次，后续编码和回放只读。</summary>
    internal sealed class BattleEventBuffer
    {
        private readonly BattleEvent[] _pending = new BattleEvent[BattleMessageLimits.MaxEventsPerFrame];
        private int _count;
        internal BattleEvent[] Completed { get; private set; } = Array.Empty<BattleEvent>();

        private int _reserved;

        internal void EnsureCapacity(int count)
        {
            if (_count + _reserved + count > _pending.Length)
            {
                throw new InvalidOperationException($"Battle event limit exceeded ({_pending.Length} per step).");
            }
        }

        internal void ReserveDeath()
        {
            EnsureCapacity(2);
            _reserved++;
        }

        internal void ConfirmDeath(in BattleEvent item)
        {
            _reserved--;
            Add(item);
        }

        internal void Add(in BattleEvent item)
        {
            EnsureCapacity(1);
            _pending[_count++] = item;
        }

        internal void Complete()
        {
            Completed = _pending.AsSpan(0, _count).ToArray();
            _count = 0;
        }

        internal void Clear()
        {
            _count = 0;
            Completed = Array.Empty<BattleEvent>();
        }
    }

    internal static class BattleEventCodec
    {
        internal static void Write(ref BattleWriter writer, ReadOnlySpan<BattleEvent> events)
        {
            writer.WriteByte((byte)events.Length);
            foreach (ref readonly var item in events)
            {
                writer.WriteByte((byte)item.Type);
                writer.WriteUInt32(item.Source.Value);
                writer.WriteUInt32(item.Target.Value);
                // 普攻出手、技能提交和命中按来源英雄的动作序号关联。
                if (item.Type >= BattleEventType.BasicAttackReleased)
                {
                    writer.WriteUInt32(item.ActionSequence);
                    writer.WriteInt32(item.AbilityId);
                }
                else
                {
                    writer.WriteInt32(item.Amount);
                }
                if (item.Type is BattleEventType.SkillCommitted or BattleEventType.SkillHit)
                {
                    writer.WriteByte((byte)item.Slot);
                    writer.WriteVector2Int32(item.Point, BattleMovementCodec.Precision);
                    if (item.Type == BattleEventType.SkillHit)
                    {
                        writer.WriteInt32(item.ProjectileDefId);
                        if (item.ProjectileDefId != 0)
                        {
                            writer.WriteUInt32(item.ProjectileId);
                            writer.WriteBool(item.ProjectileDestroyed);
                        }
                    }
                }
            }
        }

        internal static BattleEvent[] Read(ref BattleReader reader, BattleInitData init, BattleWorldState world = default)
        {
            int count = reader.ReadByte();
            if (count == 0)
            {
                return Array.Empty<BattleEvent>();
            }
            if (count > BattleMessageLimits.MaxEventsPerFrame)
            {
                throw new InvalidDataException("Too many battle events.");
            }
            var events = new BattleEvent[count];
            for (int i = 0; i < count; i++)
            {
                var type = (BattleEventType)reader.ReadByte();
                var source = new BattleEntityId(reader.ReadUInt32());
                var target = new BattleEntityId(reader.ReadUInt32());
                bool release = type >= BattleEventType.BasicAttackReleased;
                uint action = release ? reader.ReadUInt32() : 0;
                int amount = release ? 0 : reader.ReadInt32();
                int abilityId = release ? reader.ReadInt32() : 0;
                if (type < BattleEventType.HealthLost || type > BattleEventType.SkillHit
                    || (release && (action == 0 || !source.IsValid || (source == target) != (type == BattleEventType.SkillCommitted)))
                    || (type <= BattleEventType.ShieldAbsorbed ? amount <= 0 : amount != 0)
                    || world.Seat(init, target.Value) < 0 || (source.IsValid && world.Seat(init, source.Value) < 0))
                {
                    throw new InvalidDataException($"Invalid battle event at index {i}.");
                }
                AbilitySlot slot = default;
                FixedVector2 point = default;
                int projectileDefId = 0;
                uint projectileId = 0;
                bool projectileDestroyed = false;
                if (type is BattleEventType.SkillCommitted or BattleEventType.SkillHit)
                {
                    slot = (AbilitySlot)reader.ReadByte();
                    point = reader.ReadVector2Int32(BattleMovementCodec.Precision);
                    if (slot > AbilitySlot.Skill3 || type == BattleEventType.SkillCommitted && slot == AbilitySlot.BasicAttack ||
                        !BattleMovementCodec.InMap(point))
                    {
                        throw new InvalidDataException("Invalid skill event slot or position.");
                    }
                    if (type == BattleEventType.SkillHit)
                    {
                        projectileDefId = reader.ReadInt32();
                        if (projectileDefId != 0)
                        {
                            projectileId = reader.ReadUInt32();
                            projectileDestroyed = reader.ReadBool();
                        }
                    }
                }
                if (release)
                {
                    var ability = world.Definition(init, source.Value)?.Resolve(slot, abilityId);
                    var graph = ability?.Graph;
                    if (graph == null)
                    {
                        throw new InvalidDataException("Invalid skill event origin.");
                    }
                    if (type == BattleEventType.SkillHit)
                    {
                        if (projectileDefId == 0 && !graph.HasCircle && !graph.HasSector && !graph.HasAttackHeal && !graph.HasDashHit && !graph.UsesKnockback &&
                        ability.AttackType != BasicAttackType.Melee)
                        {
                            throw new InvalidDataException("Invalid direct hit origin.");
                        }
                        if (projectileDefId != 0)
                        {
                            var projectile = graph.GetProjectile(projectileDefId);
                            if (projectileId == 0 || projectile == null ||
                                !projectileDestroyed && projectile.Type == ProjectileType.Tracking && projectile.BounceRadius == 0)
                            {
                                throw new InvalidDataException("Invalid projectile hit origin.");
                            }
                        }
                    }
                }
                events[i] = new BattleEvent(type, target, amount, source, action, slot, point, projectileDefId, projectileId, abilityId, projectileDestroyed);
            }
            return events;
        }
    }
}
