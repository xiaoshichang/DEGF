using System;
using System.IO;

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
            if (!(a.CollisionRadius > 0 && a.CollisionRadius < 1))
            {
                throw new InvalidDataException("当前出生阵型要求碰撞半径大于 0 且小于 1 米。");
            }
            if (!Positive(a.AttackIntervalSeconds) || !(a.AttackWindupSeconds >= 0 && a.AttackWindupSeconds <= a.AttackIntervalSeconds))
            {
                throw new InvalidDataException("普攻间隔必须为正数，前摇须在 0 和间隔之间（秒）。");
            }
            if (BasicAttack.Type != "Melee" && BasicAttack.Type != "Ranged")
            {
                throw new InvalidDataException("普攻类型必须是 Melee 或 Ranged。");
            }
            if (!AssetPath(Presentation.PrefabPath) || !AssetPath(Presentation.IconPath))
            {
                throw new InvalidDataException("模型和头像必须使用 Moba/Asb/ 下的资源路径。");
            }
        }

        private static bool Positive(double value) => value > 0 && !double.IsInfinity(value);

        private static bool AssetPath(string path) => path != null && path.StartsWith("Moba/Asb/", StringComparison.Ordinal)
            && !path.Contains("..") && !path.Contains("\\");
    }
}
