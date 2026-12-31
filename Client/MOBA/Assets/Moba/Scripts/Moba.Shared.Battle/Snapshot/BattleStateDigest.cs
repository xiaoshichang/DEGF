using System;
using System.Collections.Generic;
using System.Linq;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>快照摘要按正式全量编码计算，模拟摘要另含未同步的状态。详细字段仅在定位差异时收集。</summary>
    public readonly struct BattleStateDigest
    {
        public ulong Sync { get; }
        public ulong Simulation { get; }

        internal BattleStateDigest(ulong sync, ulong simulation)
        {
            Sync = sync;
            Simulation = simulation;
        }

        public static ulong Hash(ReadOnlySpan<byte> bytes)
        {
            ulong hash = 14695981039346656037UL;
            foreach (byte b in bytes)
            {
                hash = unchecked((hash ^ b) * 1099511628211UL);
            }
            return hash;
        }

        public static BattleStateDigest Capture(BattleInstance battle, ReadOnlySpan<byte> full, uint lastEntityId,
            IDictionary<string, ulong> fields = null)
        {
            ulong sync = Hash(full);
            ulong hash = sync;
            string prefix = "";
            void Add(string name, ulong value)
            {
                hash = unchecked((hash ^ value) * 1099511628211UL);
                fields?.Add(prefix + name, value);
            }
            void Number(string name, long value) => Add(name, unchecked((ulong)value));
            void Vector(string name, FixedVector2 value)
            {
                Number(fields == null ? name : name + ".X", value.X.Raw);
                Number(fields == null ? name : name + ".Y", value.Y.Raw);
            }

            void Values(string scope, GraphVariables variables)
            {
                for (int i = 0; i < variables.Count; ++i)
                {
                    string name = fields == null ? "" : $"{scope}[{variables.Definition(i).Name}]";
                    var value = variables[i];
                    switch (value.Type)
                    {
                        case AbilityVariableType.Number: Number(name, value.Number.Raw); break;
                        case AbilityVariableType.Vector: Vector(name, value.Vector); break;
                        case AbilityVariableType.Target: Add(name, value.Target.Value); break;
                    }
                }
            }

            void Context(AbilityContext context)
            {
                Vector("Cast.Direction", context.Target.Vector);
                if (context.Spec.Ability.InputTrigger == AbilityInputTrigger.Charge) Number("Cast.ChargeSeconds", context.ChargeSeconds.Raw);
                Add("Cast.Target1", context.Target.EntityId.Value);
                Add("Cast.Target2", context.Target.SecondEntityId.Value);
                var graph = context.Instance.Graph;
                if (graph.Running)
                {
                    Number("Cast.CommitTime", context.Origin.CommitTime.Raw);
                    Number("Cast.Cursor", graph.Cursor);
                    Number("Cast.PhaseNode", graph.PhaseNode?.RuntimeIndex ?? -1);
                    for (int i = 0; i < graph.Runtime.Length; ++i)
                    {
                        ref readonly var state = ref graph.Runtime[i];
                        if (!state.Active) continue;
                        string key = fields == null ? "" : $"Cast.Node[{i}]";
                        Number(key + ".Index", i);
                        Number(key + ".Cursor", state.Cursor);
                        Number(key + ".Deadline", state.Deadline.Raw);
                        Add(key + ".Failed", state.Failed ? 1UL : 0UL);
                        Add(key + ".DoneLow", state.DoneLow);
                        Add(key + ".DoneHigh", state.DoneHigh);
                    }
                }
                if (context.Spec.Ability.Graph.HasChannel)
                {
                    Number("Cast.ChannelTicks", context.ChannelTicks);
                }
                if (context.Spec.Ability.Graph.HasDashHit)
                {
                    Add("Cast.DashTarget", context.DashTarget.Value);
                    Add("Cast.Push", context.Push?.Id ?? 0);
                }
                if (context.Spec.OverrideBuffInstanceId != 0)
                {
                    Add("Cast.OverrideBuff", context.Spec.OverrideBuffInstanceId);
                    Values("Cast.OverrideInput", context.OverrideInputs);
                }
                Values("Cast.Local", context.Variables);
            }

            Add("Step", battle.CurrentFrameID);
            Add("LastEntityId", Math.Max(lastEntityId, battle.GetSystem<BattleEntitySystem>().Ids.LastId));
            var random = battle.GetSystem<BattleRandomSystem>().CaptureState();
            Add("Random.State", random.State);
            Add("Random.Increment", random.Increment);
            var areas = battle.GetSystem<BattleAreaSystem>();
            Add("Areas.LastId", areas.LastId);
            Number("Areas.Count", areas.Active.Count);
            foreach (var area in areas.Active)
            {
                if (fields != null)
                {
                    prefix = $"Area[{area.State.Id}].";
                }
                Add("Id", area.State.Id);
                Add("Caster", area.Cast.Caster.Id.Value);
                Add("Action", area.Cast.Origin.ActionSequence);
                Number("Ability", area.State.AbilityId);
                Number("Area.Definition", area.State.AreaDefId);
                Vector("Area.Center", area.State.Center);
                Vector("Area.Direction", area.State.Direction);
                Number("Area.Start", area.State.Start.Raw);
                Number("Area.End", area.State.End.Raw);
                Number("Area.Members", area.Members.Count);
                foreach (var member in area.Members)
                {
                    Add("Area.Member", member.Value);
                }
                Context(area.Cast);
                Number("Area.Pending", area.Pending.Count);
                for (int i = 0; i < area.Pending.Count; ++i)
                {
                    var entry = area.Pending[i];
                    if (fields != null)
                    {
                        prefix = $"Area[{area.State.Id}].Pending[{i}].";
                    }
                    Add("Area.Target", entry.Owner.Id.Value);
                    Number("Area.Buff", entry.Graph.Definition.Id);
                    Values("Area.Input", entry.Graph.Context.Input);
                }
            }
            prefix = "";
            var projectiles = battle.GetSystem<BattleProjectileSystem>();
            Add("Projectiles.LastId", projectiles.LastId);
            Number("Projectiles.Count", projectiles.Active.Count);
            foreach (var projectile in projectiles.Active)
            {
                if (fields != null)
                {
                    prefix = $"Projectile[{projectile.Id}].";
                }
                Add("Id", projectile.Id);
                Add("Source", projectile.Origin.Instigator.Value);
                Add("Action", projectile.Origin.ActionSequence);
                Number("Ability", projectile.Origin.AbilityId);
                Number("CommitTime", projectile.Origin.CommitTime.Raw);
                Add("Target", projectile.Target.Value);
                Number("Amount", projectile.Damage.Raw);
                Vector("Position", projectile.Position);
                Number("Speed", projectile.Speed.Raw);
                Number("Remainder", projectile.Remainder.Raw);
                Number("Projectile.Definition", projectile.Definition.Id);
                Vector("LaunchDirection", projectile.Context.Direction);
                Vector("TravelDirection", projectile.Context.TravelDirection);
                Values("Input", projectile.Context.Input);
                Values("Local", projectile.Context.Variables);
                Context(projectile.Context.OwnerAbility.Context);
                if (projectile is LinearProjectile linear)
                {
                    Number("Remaining", linear.Remaining.Raw);
                    Number("Limit", linear.Limit);
                    if (linear.Exclude.IsValid) Add("Exclude", linear.Exclude.Value);
                    if (linear.SharedHits != null)
                    {
                        Number("SharedHits", linear.SharedHits.Count);
                        for (int i = 0; i < linear.SharedHits.Count; ++i)
                            Add(fields == null ? "" : $"SharedHit[{i}]", linear.SharedHits[i].Value);
                    }
                }
                if (projectile.Hits is { } hits)
                {
                    Number("Hits", hits.Count);
                    for (int i = 0; i < hits.Count; ++i)
                    {
                        Add(fields == null ? "" : $"Hit[{i}]", hits[i].Value);
                    }
                }
            }
            var buffs = battle.GetSystem<BattleBuffSystem>();
            if (fields != null)
            {
                prefix = "";
            }
            Add("Buffs.LastId", buffs.LastId);
            Number("Buffs.Count", buffs.Active.Count);
            foreach (var buff in buffs.Active)
            {
                if (fields != null)
                {
                    prefix = $"Buff[{buff.Id}].";
                }
                var context = buff.Context;
                Add("Id", buff.Id);
                Add("Owner", context.Owner.Value);
                Add("Caster", context.Caster.Id.Value);
                Add("Action", context.Origin.ActionSequence);
                Number("Ability", context.Origin.AbilityId);
                Number("CommitTime", context.Origin.CommitTime.Raw);
                Number("BuffId", buff.Data.Id);
                if (buff.Partner != null) Add("Partner", buff.Partner.Id);
                Number("LifetimeBinding", (int)buff.Graph.Binding);
                Add("Area", buff.Graph.Area?.State.Id ?? 0);
                Number("Start", buff.Start.Raw);
                Number("End", buff.End.Raw);
                Number("Ticks", buff.Ticks);
                Number("Stacks", context.StackCount);
                Add("ShieldHandle", buff.ShieldHandle);
                if (buff.Data.HasBlock) Number("Block", buff.Block != null ? 1 : 0);
                if (buff.Motion is KnockbackMotion motion)
                {
                    Vector("Knockback.Start", motion.Start);
                    Vector("Knockback.Direction", motion.Direction);
                    Number("Knockback.Hits", motion.Hits.Count);
                    foreach (var id in motion.Hits) Add("Knockback.Target", id.Value);
                }
                Number("Control", buff.Data.ControlTag is BattleTag tag ? BattleStatusRule.Controls.IndexOf(tag) : -1);
                if (buff.Modifiers is { Count: > 0 } modifiers)
                {
                    Number("Modifiers.Count", modifiers.Count);
                    for (int i = 0; i < modifiers.Count; ++i)
                    {
                        var (key, handle) = modifiers[i];
                        string name = fields == null ? "" : $"Modifiers[{i}]";
                        Add(fields == null ? "" : name + ".Handle", handle.Value);
                        Number(fields == null ? "" : name + ".Key.Length", key?.Length ?? 0);
                        for (int j = 0; j < (key?.Length ?? 0); ++j)
                        {
                            Add(fields == null ? "" : $"{name}.Key[{j}]", key[j]);
                        }
                    }
                }
                Values("Input", context.Input);
                Values("Local", context.Variables);
                if (context.Cast != null) Context(context.Cast);
                else Number("SourceSlot", (int)context.SourceSlot);
            }
            foreach (var entity in battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleUnit unit)
                {
                    continue;
                }
                if (fields != null)
                {
                    prefix = $"{unit.EntityType}[{unit.Id.Value}].";
                }
                Add("Id", unit.Id.Value);
                var attributes = unit.Attributes;
                var state = unit.Movement.State;
                Vector("Position", unit.Transform.Position);
                Vector("Direction", unit.Transform.Direction);
                Number("Health", unit.Resources.CurrentHealth);
                Add("Life.State", (byte)unit.Life.State);
                Number("Life.RespawnTime", unit.Life.RespawnTime.Raw);
                Number("Life.ReviveHealthRatio", unit.Life.ReviveHealthRatio.Raw);
                Add("Life.Killer", unit.Life.LastDeath?.Context.Instigator.Value ?? 0);
                Add("Shield.LastHandle", unit.Shield.LastHandle);
                Number("Shield.Count", unit.Shield.Shields.Count);
                var unitPrefix = prefix;
                for (int i = 0; i < unit.Shield.Shields.Count; ++i)
                {
                    var shield = unit.Shield.Shields[i];
                    if (fields != null)
                    {
                        prefix = $"{unitPrefix}Shield[{i}].";
                    }
                    Add("Handle", shield.Handle);
                    Add("Type", (byte)shield.Type);
                    Add("Source", shield.Context.Instigator.Value);
                    Number("Remaining", shield.Remaining);
                    Number("ExpireTime", shield.ExpireTime.Raw);
                }
                prefix = unitPrefix;
                Number("Defense.Count", unit.Life.Defenses.Count);
                for (int i = 0; i < unit.Life.Defenses.Count; ++i)
                {
                    var defense = unit.Life.Defenses[i];
                    if (fields != null)
                    {
                        prefix = $"{unitPrefix}Defense[{i}].";
                    }
                    Add("State", defense.State.Id);
                    Add("Source", defense.Source.Instigator.Value);
                    Number("End", defense.End.Raw);
                    Number("Filter.Count", defense.Filter.Count);
                    for (int t = 0; t < defense.Filter.Count; t++)
                    {
                        Add(fields == null ? "" : $"Filter[{t}]", defense.Filter[t].Id);
                    }
                }
                prefix = unitPrefix;
                Number("Mana", unit.Resources.CurrentMana);
                Add("LastBlink", unit.Abilities.LastBlink);
                Number("Overrides.Count", unit.Abilities.GrantedAbilities.Count);
                foreach (var spec in unit.Abilities.GrantedAbilities)
                {
                    Number("Override.Slot", (int)spec.Slot);
                    Add("Override.Buff", spec.OverrideBuffInstanceId);
                    Number("Override.Ability", spec.AbilityId);
                    Number("Override.Cooldown", spec.CooldownEnd.Raw);
                    Number("Override.NextReset", spec.NextResetTime.Raw);
                }
                Number("NextReset1", unit.Abilities.BaseAbility(AbilitySlot.Skill1)?.NextResetTime.Raw ?? 0);
                Number("NextReset2", unit.Abilities.BaseAbility(AbilitySlot.Skill2)?.NextResetTime.Raw ?? 0);
                Number("NextReset3", unit.Abilities.BaseAbility(AbilitySlot.Skill3)?.NextResetTime.Raw ?? 0);
                Number("MaxHealth", attributes.MaxHealth.CurrentValue);
                Number("AttackDamage", attributes.AttackDamage.CurrentValue);
                Number("Armor", attributes.Armor.CurrentValue);
                Number("MagicResist", attributes.MagicResist.CurrentValue);
                Number("CollisionRadius", attributes.CollisionRadius.CurrentValue.Raw);
                Number("Tenacity", attributes.Tenacity.CurrentValue.Raw);
                Number("AttackSpeedBonus", attributes.AttackSpeedBonus.CurrentValue.Raw);
                Number("HealingReceivedMultiplier", attributes.HealingReceivedMultiplier.CurrentValue.Raw);
                Number("Move.X", unit.Intent.MoveIntent.DirectionX);
                Number("Move.Y", unit.Intent.MoveIntent.DirectionY);
                Add("Control", (byte)unit.Movement.Control);
                Add("Animation.Current.Type", (byte)unit.Animation.Current.Type);
                Add("Animation.Current.Sequence", unit.Animation.Current.Sequence);
                Add("Animation.Current.ActionSequence", unit.Animation.Current.ActionSequence);
                Number("Animation.Current.StartTime", unit.Animation.Current.StartTime.Raw);
                Add("Animation.Previous.Type", (byte)unit.Animation.Previous.Type);
                Add("Animation.Previous.Sequence", unit.Animation.Previous.Sequence);
                Add("Animation.Previous.ActionSequence", unit.Animation.Previous.ActionSequence);
                Number("Animation.Previous.StartTime", unit.Animation.Previous.StartTime.Raw);
                Add("Mode", (byte)state.Mode);
                Number("Movement.X", state.DirectionX);
                Number("Movement.Y", state.DirectionY);
                Vector("Movement.Unit", state.UnitDirection);
                Add("Chase.Failure", (byte)unit.Movement.LastChaseFailure);
                Number("Speed", state.Speed.Raw);
                Number("Blocked", state.IsBlocked ? 1 : 0);
                Number("Remainder", state.Remainder.Raw);
                Add("Intent.Active", unit.Intent.AbilityIntent.HasValue ? 1UL : 0UL);
                var intent = unit.Intent.AbilityIntent.GetValueOrDefault();
                Add("Intent.Seq", intent.CommandSeq);
                Number("Intent.ConsumeOnRelease", intent.ConsumeOnRelease ? 1 : 0);
                Number("BasicAttack.NextAttackTime", unit.Abilities.NextAttackTime.Raw);
                if (unit.Action.Instance?.Context is AbilityContext context)
                {
                    Context(context);
                }
                Add("Action.LastSequence", unit.Action.LastSequence);
                Add("Action.CommandSeq", unit.Action.Instance?.CommandSeq ?? 0);
                Add("Action.Target", unit.Action.Instance?.Target.EntityId.Value ?? 0);
                Add("Control.Active", unit.Controls.Active?.Id ?? 0);
                foreach (var kind in BattleStatusRule.Controls)
                {
                    Number(fields == null ? "" : $"Status.{kind}", unit.Controls.IsStatusActive(kind) ? 1 : 0);
                    Number(fields == null ? "" : $"Manual.{kind}", unit.Controls.IsManual(kind) ? 1 : 0);
                }
                Add("Intent.Begin", intent.BeginCommandSeq);
                Add("Intent.OverrideBuff", intent.OverrideBuffInstanceId);
                Add("Intent.Type", (byte)intent.Type);
                Add("Intent.Slot", (byte)intent.Slot);
                Add("Target.Kind", (byte)intent.Target.Kind);
                Add("Target.First", intent.Target.EntityId.Value);
                Add("Target.Second", intent.Target.SecondEntityId.Value);
                Vector("Target.Vector", intent.Target.Vector);
                Add("Path.ID", state.PathID);
                Vector("Path.Start", state.PathStart);
                Number("Path.Traveled", state.Traveled.Raw);
                Number("Path.Next", state.NextCorner);
                Number("Path.Count", state.Path.Length);
                for (int i = 0; i < state.Path.Length; i++)
                {
                    Vector(fields == null ? "" : $"Path[{i}]", state.Path[i]);
                }
                var chase = unit.Movement.Chase;
                Add("Chase.Seq", chase.CommandSeq);
                Add("Chase.Target", chase.TargetId.Value);
                Vector("Chase.Last", chase.LastTargetPosition);
                Vector("Chase.Current", chase.TargetPosition);
                Number("Chase.Range", chase.LastCastRange.Raw);
                Number("Chase.Elapsed", chase.RepathElapsed.Raw);
                Add("LastModifierId", attributes.LastModifierId);
                if (attributes.LastModifierId == 0)
                {
                    continue;
                }
                string owner = prefix;
                int index = 0;
                foreach (var (handle, modifier) in attributes.EnumerateModifiers().OrderBy(x => x.Handle.Value))
                {
                    if (fields != null)
                    {
                        prefix = $"Hero[{unit.Id.Value}].Modifiers[{index}].";
                    }
                    Add("Owner", handle.Value);
                    Add("Attribute", (byte)modifier.Attribute);
                    Add("Operation", (byte)modifier.Operation);
                    Number("Magnitude", modifier.Magnitude.Raw);
                    ++index;
                }
                prefix = owner;
                Number("Modifiers.Count", index);
            }
            fields?.Add("FullPayload", sync);
            return new BattleStateDigest(sync, hash);
        }
    }
}
