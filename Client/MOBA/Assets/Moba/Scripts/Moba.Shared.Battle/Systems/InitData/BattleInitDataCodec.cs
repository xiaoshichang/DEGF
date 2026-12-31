using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle.Serialization;

namespace Moba.Battle
{
    /// <summary>外层 RPC 提供 BattleId。固定十席按顺序编码，席位号与阵营由顺序推导。</summary>
    public static class BattleInitDataCodec
    {
        private const int Precision = 10000;
        private const int HeroBytes = 16 + 4 + 4 + 8 + 8 + 4 * 4;
        private const byte Version = 5;
        public const int MessageBytes = 1 + 8 + 8 + 8 + 8 + BattleSeat.Capacity * HeroBytes;

        public static byte[] Encode(BattleInitData data, BattleNavigationMap map)
        {
            if (data.Heroes.Count != BattleSeat.Capacity)
            {
                throw new InvalidOperationException("A local empty battle cannot be sent.");
            }
            var message = new byte[MessageBytes];
            var writer = new BattleWriter(message);
            writer.WriteByte(Version);
            writer.WriteUInt64(BattleHeroState.SchemaHash);
            writer.WriteUInt64(ConfigHash(data.Heroes, map));
            writer.WriteUInt64(data.RandomSeed);
            writer.WriteInt64(data.BattleStartTimeUs);
            foreach (var hero in data.Heroes)
            {
                writer.WriteBytes(hero.Seat.AvatarId.ToByteArray());
                writer.WriteInt32(hero.Seat.HeroId);
                writer.WriteUInt32(hero.EntityId.Value);
                writer.WriteVector2Int32(hero.SpawnPosition, Precision);
                writer.WriteVector2Int32(hero.SpawnDirection, Precision);
                writer.WriteInt32(hero.Definition.BasicAttack.Id);
                writer.WriteInt32(hero.Definition.Skill1.Id);
                writer.WriteInt32(hero.Definition.Skill2.Id);
                writer.WriteInt32(hero.Definition.Skill3.Id);
            }
            return message;
        }

        public static bool TryDecode(Guid battleId, ReadOnlySpan<byte> message,
            IReadOnlyDictionary<int, HeroDefinition> definitions, BattleNavigationMap map, out BattleInitData data)
        {
            data = null;
            if (battleId == Guid.Empty || message.Length != MessageBytes)
            {
                return false;
            }

            var reader = new BattleReader(message);
            if (reader.ReadByte() != Version || reader.ReadUInt64() != BattleHeroState.SchemaHash)
            {
                return false;
            }
            ulong configHash = reader.ReadUInt64();
            ulong seed = reader.ReadUInt64();
            long battleStartTimeUs = reader.ReadInt64();
            var heroes = new HeroInitData[BattleSeat.Capacity];
            for (int i = 0; i < heroes.Length; ++i)
            {
                var seat = new BattleSeat(i + 1, new Guid(reader.ReadBytes(16)), reader.ReadInt32());
                var id = new BattleEntityId(reader.ReadUInt32());
                var position = reader.ReadVector2Int32(Precision);
                var direction = reader.ReadVector2Int32(Precision);
                if (!definitions.TryGetValue(seat.HeroId, out var definition)
                    || reader.ReadInt32() != definition.BasicAttack.Id || reader.ReadInt32() != definition.Skill1.Id
                    || reader.ReadInt32() != definition.Skill2.Id || reader.ReadInt32() != definition.Skill3.Id)
                {
                    return false;
                }
                heroes[i] = new HeroInitData(seat, id, position, direction, definition);
            }
            if (ConfigHash(heroes, map) != configHash)
            {
                return false;
            }
            try
            {
                data = new BattleInitData(battleId, seed, battleStartTimeUs, heroes);
                return true;
            }
            catch (InvalidDataException)
            {
                return false;
            }
        }

        // 按席位和槽位顺序比较实际参与模拟的值。排除本地名称、描述、资源路径与未出场的英雄。
        private static ulong ConfigHash(IReadOnlyList<HeroInitData> heroes, BattleNavigationMap map)
        {
            ulong hash = 14695981039346656037UL;
            void Add(long value) => hash = unchecked((hash ^ (ulong)value) * 1099511628211UL);

            // 使用完整路径，避免新增未使用的标签导致本局摘要随编号改变。
            void AddTag(BattleTag tag)
            {
                string name = tag.Name;
                Add(name.Length);
                foreach (char c in name) Add(c);
            }

            void AddTags(BattleTagContainer tags)
            {
                Add(tags.Count);
                for (int i = 0; i < tags.Count; i++) AddTag(tags[i]);
            }

            void AddAbility(Ability ability)
            {
                Add(ability.Id);
                AddTags(ability.Tags);
                Add((int)ability.Type);
                if (ability.AttackType.HasValue)
                {
                    Add((int)ability.AttackType.Value);
                }
                Add((int)ability.ActivationPolicy);
                Add((int)ability.InputTrigger);
                Add((int)ability.TargetType);
                Add((int)ability.OutOfRangePolicy);
                Add(ability.CastRange.Raw);
                Add(ability.Shape.Radius.Raw);
                Add(ability.Shape.InnerRadius.Raw);
                Add(ability.Shape.Width.Raw);
                Add(ability.Shape.AngleDegrees.Raw);
                Add(ability.Shape.HalfAngleCos.Raw);
                Add(ability.Shape.Distance.Raw);
                Add(ability.ManaCost);
                Add(ability.CooldownSeconds.Raw);
                Add(ability.CastPointSeconds.Raw);
                Add(ability.RecoverySeconds.Raw);
                Add(ability.MaxCharges);
                Add(ability.RechargeSeconds.Raw);
                if (ability.InputTrigger == AbilityInputTrigger.Charge)
                {
                    Add(ability.MaxChargeDuration.Raw);
                    Add(ability.MinCastRange.Raw);
                    Add(ability.AutoRelease ? 1 : 0);
                }
                if (ability.PassiveBuff is BuffGraphDefinition passive)
                {
                    Add(passive.Id);
                    AddTags(passive.Tags);
                    passive.Hash(Add);
                }
                if (ability.Graph != null)
                {
                    Add((int)ability.ManaCostTiming);
                    Add((int)ability.CooldownStartTiming);
                    ability.Graph.Hash(Add);
                }
            }

            foreach (var hero in heroes)
            {
                var definition = hero.Definition;
                var a = definition.Attributes;
                Add(definition.Id);
                Add(a.MaxHealth);
                Add(a.MaxMana);
                Add(a.AttackDamage);
                Add(a.AbilityPower);
                Add(a.Armor);
                Add(a.MagicResist);
                Add(a.MoveSpeed.Raw);
                Add(a.AttackRange.Raw);
                Add(a.AttackIntervalSeconds.Raw);
                Add(a.AttackWindupSeconds.Raw);
                Add(a.CollisionRadius.Raw);
                Add(definition.PathingRadius.Raw);
                AddAbility(definition.BasicAttack);
                AddAbility(definition.Skill1);
                AddAbility(definition.Skill2);
                AddAbility(definition.Skill3);
            }
            // 只加入本局使用的有效规则，JSON 的行顺序、显式继承与省略字段不影响摘要。
            void AddIntent(BattleRuleRow<BattleIntentConflict> row)
            {
                for (var op = BattleOperation.Move; op <= BattleOperation.Independent; op++)
                {
                    Add((int)row[op]);
                }
            }

            void AddRules(AbilityConflictRules rules)
            {
                Add((int)rules.ActivationGroup);
                AddIntent(rules.Intent);
                for (var phase = AbilityPhase.Windup; phase <= AbilityPhase.Executing; phase++)
                {
                    bool present = rules.TryGetAction(phase, out var action);
                    Add(present ? 1 : 0);
                    if (!present)
                    {
                        continue;
                    }
                    for (var op = BattleOperation.Move; op <= BattleOperation.Independent; op++)
                    {
                        Add((int)action.Incoming[op]);
                    }
                    Add((int)action.ExistingMovement);
                }
            }

            foreach (var hero in heroes)
            {
                var definition = hero.Definition;
                var rules = definition.ConflictRules;
                AddIntent(rules.EmptyIntent);
                AddRules(rules[definition.BasicAttack]);
                AddRules(rules[definition.Skill1]);
                AddRules(rules[definition.Skill2]);
                AddRules(rules[definition.Skill3]);
            }
            // 跟随已上场技能的引用，按首次遇到的顺序校验覆盖技能和它自己的冲突规则。
            var referenced = new HashSet<int>();
            void AddOverrides(HeroDefinition definition, GraphDefinition graph)
            {
                if (graph == null)
                {
                    return;
                }
                foreach (var key in graph.OverrideKeys())
                {
                    if (!referenced.Add(key.AbilityId))
                    {
                        continue;
                    }
                    var replacement = definition.OverrideAbilities[key];
                    AddAbility(replacement);
                    AddRules(definition.ConflictRules[replacement]);
                    AddOverrides(definition, replacement.Graph);
                }
            }
            foreach (var hero in heroes)
            {
                for (var slot = AbilitySlot.BasicAttack; slot <= AbilitySlot.Skill3; ++slot)
                {
                    var skill = hero.Definition[slot];
                    AddOverrides(hero.Definition, skill.Graph);
                    AddOverrides(hero.Definition, skill.PassiveBuff);
                }
            }
            foreach (var summon in heroes[0].Definition.Summons.Values)
            {
                Add(summon.Id);
                Add((int)summon.MovementMode);
                var a = summon.Attributes;
                Add(a.MaxHealth);
                Add(a.MaxMana);
                Add(a.AttackDamage);
                Add(a.AbilityPower);
                Add(a.Armor);
                Add(a.MagicResist);
                Add(a.MoveSpeed.Raw);
                Add(a.AttackRange.Raw);
                Add(a.AttackIntervalSeconds.Raw);
                Add(a.AttackWindupSeconds.Raw);
                Add(a.CollisionRadius.Raw);
                Add(summon.PathingRadius.Raw);
                Add(summon.Behavior == null ? 0 : 1);
                summon.Behavior?.Hash(Add);
                for (var slot = AbilitySlot.BasicAttack; slot <= AbilitySlot.Skill3; ++slot)
                {
                    var skill = summon[slot];
                    Add(skill?.Id ?? 0);
                    if (skill != null)
                    {
                        AddAbility(skill);
                        AddRules(summon.ConflictRules[skill]);
                        AddOverrides(heroes[0].Definition, skill.Graph);
                        AddOverrides(heroes[0].Definition, skill.PassiveBuff);
                    }
                }
            }
            var global = heroes[0].Definition.ConflictRules;
            foreach (var tag in BattleStatusRule.Controls)
            {
                var status = global[tag];
                AddTag(tag);
                Add(status.BlockMove ? 1 : 0);
                Add(status.BlockAttack ? 1 : 0);
                Add(status.BlockSkill ? 1 : 0);
                AddTags(status.BlockedTags);
                Add((int)status.Policy);
                Add((int)status.Behavior);
                Add(status.Priority);
                Add(status.Dispellable ? 1 : 0);
                for (var type = AbilityType.BasicAttack; type <= AbilityType.Skill; type++)
                {
                    for (var phase = AbilityPhase.Windup; phase <= AbilityPhase.Executing; phase++)
                    {
                        Add(status.Interrupts(type, phase) ? 1 : 0);
                    }
                }
            }
            Add(global.BasicAttackAcquireRange.Raw);
            Add(global.ChaseRepathInterval.Raw);
            Add(global.ChaseRepathDistance.Raw);
            Add(BattleNavigationMap.AlgorithmVersion);
            Add(unchecked((long)map.ContentHash));
            return hash;
        }
    }
}
