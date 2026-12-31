using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    // 与十个席位并列，集合键就是局内 ID。已离场的来源只保留仍被本帧引用的身份。
    internal sealed class BattleWorldSource
    {
        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleBuffSystem.MaxLinks)]
        internal Dictionary<uint, BattleLinkState> Links { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleAreaSystem.Capacity)]
        internal Dictionary<uint, BattleAreaState> Areas { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleSummonSystem.Capacity)]
        internal Dictionary<uint, BattleSummonState> Summons { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = BattleProjectileSystem.Capacity)]
        internal Dictionary<uint, BattleProjectileState> Projectiles { get; } = new();

        [BattleProperty(BattlePropertyFlag.Sync, MaxCount = 60)]
        internal Dictionary<uint, SummonOrigin> Departed { get; } = new();
    }

    public struct BattleLinkState
    {
        [BattleProperty] public uint First;
        [BattleProperty] public uint Second;
    }

    public struct SummonOrigin
    {
        [BattleProperty] public uint OwnerId;
        [BattleProperty] public int DefinitionId;
    }

    public struct BattleSummonState
    {
        internal const uint Revealed = 1u << 29;
        internal const uint Stealth = 1u << 30;
        internal const uint Untargetable = 1u << 31;
        public uint EntityId;
        [BattleProperty] public uint OwnerId;
        [BattleProperty] public int DefinitionId;
        [BattleProperty] public FixedPoint SpawnTime;
        [BattleProperty] public FixedPoint ExpireTime;
        [BattleProperty] public FixedVector2 Position;
        [BattleProperty] public FixedVector2 Direction;
        [BattleProperty] public FixedPoint CollisionRadius;
        [BattleProperty] public int Health;
        [BattleProperty] public int MaxHealth;
        [BattleProperty] public int Physical;
        [BattleProperty] public int Magical;
        [BattleProperty] public int Universal;
        [BattleProperty] public BattleActionState Action;
        [BattleProperty] public BattleAnimationState Animation;
        [BattleProperty] public uint Flags;

        public BattleEntityAttributeValues Vitals(BattleEntityAttributeValues attributes)
        {
            attributes.Health = Health;
            attributes.MaxHealth = MaxHealth;
            attributes.CollisionRadius = CollisionRadius;
            return attributes;
        }

        public bool HasStatus(BattleTag tag) => HasStatus(Flags, tag);

        internal static bool HasStatus(uint flags, BattleTag tag)
        {
            var controls = BattleStatusRule.Controls;
            if (tag == BattleTags.State_Control) return (flags & ((1u << controls.Length) - 1)) != 0;
            int index = controls.IndexOf(tag);
            return index >= 0 && (flags & (1u << index)) != 0;
        }

        public bool HiddenFromEnemies => (Flags & (Stealth | Revealed)) == Stealth;

        internal BattleSummonState(BattleSummon unit)
        {
            EntityId = unit.Id.Value;
            DefinitionId = unit.Definition.Id;
            OwnerId = unit.OwnerId.Value;
            SpawnTime = unit.SpawnTime;
            ExpireTime = unit.ExpireTime;
            Position = unit.Transform.Position;
            Direction = unit.Transform.Direction;
            CollisionRadius = unit.Collision.Radius;
            Health = unit.Resources.CurrentHealth;
            MaxHealth = unit.Attributes.MaxHealth.CurrentValue;
            Physical = unit.Shield.Physical;
            Magical = unit.Shield.Magical;
            Universal = unit.Shield.Universal;
            Action = unit.Action.Current;
            Animation = unit.Animation.Current;
            Flags = unit.Buffs.HasTag(BattleTags.State_Stealth) ? Stealth : 0;
            if (unit.Buffs.HasTag(BattleTags.State_Revealed)) Flags |= Revealed;
            if (unit.Buffs.HasTag(BattleTags.State_Untargetable)) Flags |= Untargetable;
            var controls = BattleStatusRule.Controls;
            for (int i = 0; i < controls.Length; i++)
            {
                if (unit.Controls.IsStatusActive(controls[i])) Flags |= 1u << i;
            }
        }
    }

    /// <summary>帧发布后只读。代理、表现、录像都以 ID 关联相邻帧。</summary>
    public partial struct BattleWorldState
    {
        public int LinkCount => Links.Count;
        public BattleLinkState LinkAt(int index) => Links.ValueAt(index);
        public int AreaCount => Areas.Count;
        public int SummonCount => Summons.Count;
        public int ProjectileCount => Projectiles.Count;

        public BattleAreaState AreaAt(int index)
        {
            var area = Areas.ValueAt(index);
            area.Id = Areas.KeyAt(index);
            return area;
        }

        public bool TryArea(uint id, out BattleAreaState state)
        {
            int index = Areas.IndexOf(id);
            state = index < 0 ? default : AreaAt(index);
            return index >= 0;
        }

        public BattleSummonState SummonAt(int index)
        {
            var item = Summons.ValueAt(index);
            item.EntityId = Summons.KeyAt(index);
            return item;
        }

        internal BattleSummonState Summon(uint id) => SummonAt(Summons.IndexOf(id));

        public bool TrySummon(uint id, out BattleSummonState state)
        {
            int index = Summons.IndexOf(id);
            state = index < 0 ? default : SummonAt(index);
            return index >= 0;
        }

        public BattleProjectileState ProjectileAt(int index)
        {
            var shot = Projectiles.ValueAt(index);
            shot.Id = Projectiles.KeyAt(index);
            return shot;
        }

        public bool TryProjectile(uint id, out BattleProjectileState state)
        {
            int index = Projectiles.IndexOf(id);
            state = index < 0 ? default : ProjectileAt(index);
            return index >= 0;
        }

        public bool TryOrigin(uint id, out SummonOrigin origin)
        {
            if (TrySummon(id, out var summon))
            {
                origin = new SummonOrigin { DefinitionId = summon.DefinitionId, OwnerId = summon.OwnerId };
                return true;
            }
            int index = Departed.IndexOf(id);
            origin = index < 0 ? default : Departed.ValueAt(index);
            return index >= 0;
        }

        internal int Seat(BattleInitData init, uint id)
        {
            if (TryOrigin(id, out var origin)) id = origin.OwnerId;
            for (int i = 0; i < init.Heroes.Count; i++)
            {
                if (init.Heroes[i].EntityId.Value == id) return i;
            }
            return -1;
        }

        internal BattleUnitDefinition Definition(BattleInitData init, uint id)
        {
            if (TryOrigin(id, out var origin))
            {
                return init.Heroes[0].Definition.Summons.TryGetValue(origin.DefinitionId, out var definition) ? definition : null;
            }
            int index = Seat(init, id);
            return index >= 0 ? init.Heroes[index].Definition : null;
        }

        internal bool Validate(BattleInitData init, ulong frameID, BattleWorldState previous)
        {
            var now = FixedPoint.FromRatio((long)frameID, BattleInstance.FrameRate);
            for (int i = 0; i < Summons.Count + Departed.Count; ++i)
            {
                bool active = i < Summons.Count;
                uint id = active ? Summons.KeyAt(i) : Departed.KeyAt(i - Summons.Count);
                if (id == 0 || !TryOrigin(id, out var origin) || TryOrigin(origin.OwnerId, out _) ||
                    Seat(init, origin.OwnerId) < 0 || Definition(init, id) == null ||
                    !active && Summons.IndexOf(id) >= 0)
                {
                    return false;
                }
                foreach (var hero in init.Heroes)
                {
                    if (hero.EntityId.Value == id) return false;
                }
                if (previous.TryOrigin(id, out var last) &&
                    (last.DefinitionId != origin.DefinitionId || last.OwnerId != origin.OwnerId ||
                     active && previous.Departed.IndexOf(id) >= 0)) return false;
                if (!active) continue;
                var unit = SummonAt(i);
                var action = unit.Action;
                if (unit.Health <= 0 || unit.Health > unit.MaxHealth || unit.CollisionRadius <= 0 ||
                    unit.SpawnTime < 0 || unit.SpawnTime > now || unit.ExpireTime <= now || unit.Direction == FixedVector2.Zero ||
                    unit.Physical < 0 || unit.Magical < 0 || unit.Universal < 0 || !BattleMovementCodec.InMap(unit.Position) ||
                    unit.Animation.Type > BattleAnimationType.Attack || unit.Animation.Sequence == 0 ||
                    unit.Animation.StartTime < 0 || unit.Animation.StartTime > now ||
                    !action.IsValid || action.ActionSequence != 0 && (action.Slot is < AbilitySlot.BasicAttack or > AbilitySlot.Skill3 ||
                        Definition(init, id).Resolve(action.Slot, action.AbilityId) == null ||
                        action.PhaseStartTime > now || action.TargetId != 0 && Seat(init, action.TargetId) < 0) ||
                    previous.TrySummon(id, out var before) &&
                        (before.SpawnTime != unit.SpawnTime || before.ExpireTime != unit.ExpireTime))
                {
                    return false;
                }
            }

            for (int i = 0; i < LinkCount; ++i)
            {
                var link = LinkAt(i);
                int priorIndex = previous.Links.IndexOf(Links.KeyAt(i));
                if (priorIndex >= 0)
                {
                    var oldLink = previous.LinkAt(priorIndex);
                    if (oldLink.First != link.First || oldLink.Second != link.Second) return false;
                }
                int first = Seat(init, link.First), second = Seat(init, link.Second);
                if (Links.KeyAt(i) == 0 || link.First == link.Second || first < 0 || second < 0 ||
                    Departed.IndexOf(link.First) >= 0 || Departed.IndexOf(link.Second) >= 0 ||
                    init.Heroes[first].Seat.TeamId != init.Heroes[second].Seat.TeamId)
                    return false;
            }
            for (int i = 0; i < AreaCount; ++i)
            {
                var area = AreaAt(i);
                if (area.Id == 0 || area.Slot is < AbilitySlot.Skill1 or > AbilitySlot.Skill3 ||
                    area.Start < 0 || area.Start > now || area.End <= now || !BattleMovementCodec.InMap(area.Center))
                {
                    return false;
                }
                var ability = Definition(init, area.SourceId)?.Resolve(area.Slot, area.AbilityId);
                var areaDefinition = ability?.Graph?.GetArea(area.AreaDefId);
                if (areaDefinition == null || area.End != area.Start + areaDefinition.Duration ||
                    (ability.TargetType == AbilityTargetType.Point
                        ? !BattleMovementCodec.InMap(area.Center - area.Direction)
                        : area.Direction == FixedVector2.Zero) ||
                    previous.TryArea(area.Id, out var prior) &&
                    (prior.SourceId != area.SourceId || prior.Slot != area.Slot || prior.AbilityId != area.AbilityId ||
                     prior.AreaDefId != area.AreaDefId || prior.Start != area.Start || prior.Center != area.Center || prior.Direction != area.Direction))
                {
                    return false;
                }
                int count = 1;
                for (int j = 0; j < i; ++j)
                {
                    if (AreaAt(j).SourceId == area.SourceId && ++count > BattleAreaSystem.MaxPerUnit) return false;
                }
            }

            for (int i = 0; i < ProjectileCount; ++i)
            {
                var shot = ProjectileAt(i);
                int source = Seat(init, shot.SourceId);
                int target = Seat(init, shot.TargetId);
                if (shot.Id == 0 || source < 0 || shot.Slot > AbilitySlot.Skill3 || shot.ActionSequence == 0 ||
                    shot.LaunchTime < 0 || shot.LaunchTime > now ||
                    previous.TryProjectile(shot.Id, out var old) && (old.SourceId != shot.SourceId || old.LaunchTime != shot.LaunchTime ||
                        old.ActionSequence != shot.ActionSequence || old.AbilityId != shot.AbilityId || old.ProjectileDefId != shot.ProjectileDefId || old.Slot != shot.Slot) ||
                    !BattleMovementCodec.InMap(shot.Position))
                {
                    return false;
                }
                var ability = Definition(init, shot.SourceId)?.Resolve(shot.Slot, shot.AbilityId);
                var projectile = ability?.Graph?.GetProjectile(shot.ProjectileDefId);
                if (projectile == null)
                {
                    return false;
                }
                if (projectile.Type == ProjectileType.Tracking)
                {
                    if (target < 0 || init.Heroes[source].Seat.TeamId == init.Heroes[target].Seat.TeamId || Departed.IndexOf(shot.TargetId) >= 0 || shot.Step != FixedVector2.Zero ||
                        (shot.Slot == AbilitySlot.BasicAttack ? ability.AttackType != BasicAttackType.Ranged || shot.Damage <= 0 : shot.Damage != 0))
                    {
                        return false;
                    }
                }
                else
                {
                    if (shot.Slot == AbilitySlot.BasicAttack || shot.TargetId != 0 || shot.Damage != 0)
                    {
                        return false;
                    }
                    var bound = projectile.Speed / BattleInstance.FrameRate + FixedPoint.FromRaw(2);
                    if (FixedMath.Abs(shot.Step.X) > bound || FixedMath.Abs(shot.Step.Y) > bound)
                    {
                        return false;
                    }
                }
            }
            return true;
        }

    }
}
