#if DEBUG
using System.Globalization;
using System.Text;
using FixedNumerics;
using Moba.Battle;

namespace Moba;

/// <summary>只在权威英雄上执行 GM。修改沿用正式属性和资源入口，由下一次状态采集同步。</summary>
internal static class BattleAttributeCommands
{
    public static string Execute(BattleHero hero, string command, int argument, string attribute, string operation, string magnitude)
    {
        var attributes = hero.Attributes;
        var resources = hero.Resources;
        if (command == "list")
            return Describe(attributes);

        if (argument <= 0)
            throw new ArgumentException("Expected a positive source ID or amount.");

        switch (command)
        {
            case "add":
                var modifier = new BattleAttributeModifier(ParseName<BattleAttributeId>(attribute),
                    ParseName<BattleModifierOp>(operation), ParseMagnitude(magnitude));
                attributes.ReplaceSource((ulong)argument, modifier);
                return $"Source {argument}: {modifier.Attribute} {modifier.Operation} {modifier.Magnitude}.";
            case "remove":
                attributes.RemoveSource((ulong)argument);
                return $"Removed source {argument}.";
            case "damage":
                int lost = resources.LoseHealth(argument);
                return $"Lost {lost} HP. Health {resources.CurrentHealth}/{attributes.MaxHealth.CurrentValue}.";
            case "heal":
                var heal = resources.Heal(argument);
                return $"Healed {heal.Applied} HP, overflow {heal.Overflow}. Health {resources.CurrentHealth}/{attributes.MaxHealth.CurrentValue}.";
            case "spendMana":
                if (!resources.TrySpendMana(argument))
                    throw new ArgumentException($"Insufficient mana: {resources.CurrentMana} available, {argument} required.");
                return $"Spent {argument} MP. Mana {resources.CurrentMana}/{attributes.MaxMana.CurrentValue}.";
            case "restoreMana":
                int restored = resources.RestoreMana(argument);
                return $"Restored {restored} MP. Mana {resources.CurrentMana}/{attributes.MaxMana.CurrentValue}.";
            default:
                throw new ArgumentException("Unknown battle attribute command.");
        }
    }

    private static T ParseName<T>(string name) where T : struct, Enum
    {
        if (!Enum.TryParse<T>(name, true, out var value) || !string.Equals(Enum.GetName(value), name, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Expected a valid {typeof(T).Name} name.");
        return value;
    }

    private static FixedPoint ParseMagnitude(string text)
    {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (!decimal.TryParse(text, style, CultureInfo.InvariantCulture, out decimal value)
            || value < int.MinValue || value > int.MaxValue || decimal.Round(value, 4) != value)
            throw new ArgumentException("Expected a decimal magnitude with up to four fractional digits.");
        return (FixedPoint)value;
    }

    private static string Describe(BattleAttributeComponent a)
    {
        var text = new StringBuilder();
        text.AppendLine($"HP {a.Health.CurrentValue}/{a.MaxHealth.CurrentValue}  MP {a.Mana.CurrentValue}/{a.MaxMana.CurrentValue}");
        text.AppendLine($"AttackDamage {a.AttackDamage.CurrentValue}  AbilityPower {a.AbilityPower.CurrentValue}");
        text.AppendLine($"Armor {a.Armor.CurrentValue}  MagicResist {a.MagicResist.CurrentValue}  Tenacity {a.Tenacity.CurrentValue}");
        text.AppendLine($"MoveSpeed {a.MoveSpeed.CurrentValue}  CollisionRadius {a.CollisionRadius.CurrentValue}  AttackRange {a.AttackRange.CurrentValue}");
        text.AppendLine($"AttackInterval {a.AttackIntervalSeconds.CurrentValue}s  AttackWindup {a.AttackWindupSeconds.CurrentValue}s");
        text.AppendLine($"AttackSpeedBonus {a.AttackSpeedBonus.CurrentValue}  HealingReceivedMultiplier {a.HealingReceivedMultiplier.CurrentValue}");
        foreach (var (sourceId, modifier) in a.EnumerateModifiers())
        {
            if (text.Length >= 4000)
            {
                text.AppendLine("... more modifiers omitted");
                break;
            }
            text.AppendLine($"[{sourceId}] {modifier.Attribute} {modifier.Operation} {modifier.Magnitude}");
        }
        return text.ToString();
    }
}
#endif
