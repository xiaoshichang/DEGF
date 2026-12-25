using System;
using System.Collections.Generic;
using System.IO;
using Moba.Battle;

namespace Moba.Share.Data
{
    public sealed partial class HeroConfig
    {
        partial void ValidateConfig()
        {
            if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Title) || string.IsNullOrWhiteSpace(Role))
            {
                throw new InvalidDataException("英文名、称号和职业不能为空。");
            }
            var a = Attributes;
            if (a.MaxHealth <= 0 || a.MaxMana <= 0)
            {
                throw new InvalidDataException("最大生命和最大法力必须大于 0。");
            }
            if (a.AttackDamage < 0 || a.AbilityPower < 0 || a.Armor < 0 || a.MagicResist < 0)
            {
                throw new InvalidDataException("攻击力、法强、护甲和魔抗不能为负数。");
            }
            if (!Positive(a.MoveSpeed) || !Positive(a.AttackRange))
            {
                throw new InvalidDataException("移动速度和普攻射程必须为正数。");
            }
            if (!Positive(a.CollisionRadius))
                throw new InvalidDataException("战斗碰撞半径量化后须为正数且不能超出定点范围。");
            if (!AbilityConfig.ValidNumber(a.PathingRadius) || a.PathingRadius <= 0 || a.PathingRadius >= 1)
            {
                throw new InvalidDataException("当前出生阵型要求寻路半径大于 0 且小于 1 米，最多四位小数。");
            }
            if (!Positive(a.AttackIntervalSeconds) || !(a.AttackWindupSeconds >= 0 && a.AttackWindupSeconds <= a.AttackIntervalSeconds))
            {
                throw new InvalidDataException("普攻间隔必须为正数，前摇须在 0 和间隔之间（秒）。");
            }
            if (BasicAttack.Type != "Melee" && BasicAttack.Type != "Ranged")
            {
                throw new InvalidDataException("普攻类型必须是 Melee 或 Ranged。");
            }
            if (!AbilityConfig.ValidNumber(BasicAttack.RecoverySeconds))
                throw new InvalidDataException("普攻后摇秒数必须非负，最多四位小数且不能超出定点范围。");
            if (!AbilityConfig.ValidNumber(BasicAttack.ProjectileSpeed) ||
                (BasicAttack.Type == "Ranged") != (BasicAttack.ProjectileSpeed > 0))
                throw new InvalidDataException("远程普攻弹速必须为正，近战必须为 0，最多四位小数且不能超出定点范围。");
            if (!AssetPath(Presentation.PrefabPath) || !AssetPath(Presentation.IconPath))
            {
                throw new InvalidDataException("模型和头像必须使用 Moba/Asb/ 下的资源路径。");
            }
            if (Abilities.Length != 3)
            {
                throw new InvalidDataException("必须配置 Skill1、Skill2、Skill3 三个技能槽。");
            }
            var slots = new HashSet<string>();
            var ids = new HashSet<int>();
            foreach (var binding in Abilities)
            {
                if (binding == null || binding.Slot is not (nameof(AbilitySlot.Skill1) or nameof(AbilitySlot.Skill2) or nameof(AbilitySlot.Skill3))
                    || !slots.Add(binding.Slot))
                {
                    throw new InvalidDataException($"无效或重复的技能槽「{binding?.Slot}」。");
                }
                if (binding.AbilityId <= 0 || !ids.Add(binding.AbilityId))
                {
                    throw new InvalidDataException($"{binding.Slot} 的技能 ID {binding.AbilityId} 无效或重复。");
                }
            }
        }

        public string ValidateAbilityReferences(IReadOnlyDictionary<int, AbilityConfig> abilities)
        {
            foreach (var binding in Abilities)
            {
                if (!abilities.TryGetValue(binding.AbilityId, out var ability))
                    return $"英雄 {Id} 的 {binding.Slot} 引用了不存在的技能 {binding.AbilityId}。";
                if (ability.ManaCost > Attributes.MaxMana)
                    return $"英雄 {Id} 的 {binding.Slot} 技能 {binding.AbilityId} 消耗超过最大法力。";
            }
            return null;
        }

        // 与 BattleEntityAttributeValues.FromConfig 的万分位取整一致，拒绝量化后为零或溢出的输入。
        private static bool Positive(double value) => value >= 0.00005 && value <= int.MaxValue / 10000.0;

        private static bool AssetPath(string path) => path != null && path.StartsWith("Moba/Asb/", StringComparison.Ordinal)
            && !path.Contains("..") && !path.Contains("\\");
    }
}
