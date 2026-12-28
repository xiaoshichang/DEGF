#if DEBUG
using System.Globalization;
using System.Text;
using FixedNumerics;
using Moba.Battle;

namespace Moba;

/// <summary>只在权威英雄上执行 GM。修改沿用正式属性和资源入口，由下一次状态采集同步。</summary>
internal sealed class BattleAttributeCommands
{
    // 每局只保留 GM 创建的句柄。不同英雄可以有相同的局部编号。
    private readonly Dictionary<(BattleEntityId Hero, ulong Value), BattleModifierHandle> _handles = new();

    public void Clear() => _handles.Clear();

    public string Execute(BattleHero hero, string command, int amount, string handleText, string attribute, string operation, string magnitude,
        BattleRecorder? recorder)
    {
        var attributes = hero.Attributes;
        var resources = hero.Resources;
        if (command == "list")
        {
            return Describe(hero);
        }

        if (command == "remove")
        {
            var handle = FindHandle(hero.Id, handleText);
            attributes.RemoveModifiers(handle);
            _handles.Remove((hero.Id, handle.Value));
            recorder?.Change(hero.Id, new BattleChange(BattleChangeKind.Remove, handle: handle.Value));
            return $"Removed handle {handle.Value}.";
        }

        if (command is "add" or "update")
        {
            var modifier = new BattleAttributeModifier(ParseName<BattleAttributeId>(attribute),
                ParseName<BattleModifierOp>(operation), ParseMagnitude(magnitude));
            BattleModifierHandle handle;
            if (command == "add")
            {
                handle = attributes.AddModifiers(modifier);
                _handles.Add((hero.Id, handle.Value), handle);
            }
            else
            {
                handle = FindHandle(hero.Id, handleText);
                attributes.UpdateModifiers(handle, modifier);
            }
            recorder?.Change(hero.Id, new BattleChange(command == "add" ? BattleChangeKind.Add : BattleChangeKind.Update,
                modifier: modifier, handle: handle.Value));
            return $"Handle={handle.Value} {modifier.Attribute} {modifier.Operation} {modifier.Magnitude}.";
        }

        if (amount <= 0)
        {
            throw new ArgumentException("Expected a positive resource amount.");
        }

        switch (command)
        {
            case "damage":
                int lost = resources.LoseHealth(amount);
                recorder?.Change(hero.Id, new BattleChange(BattleChangeKind.Damage, amount));
                return $"Lost {lost} HP. Health {resources.CurrentHealth}/{attributes.MaxHealth.CurrentValue}.";
            case "heal":
                var heal = resources.Heal(amount);
                recorder?.Change(hero.Id, new BattleChange(BattleChangeKind.Heal, amount));
                return $"Healed {heal.Applied} HP, overflow {heal.Overflow}. Health {resources.CurrentHealth}/{attributes.MaxHealth.CurrentValue}.";
            case "spendMana":
                if (!resources.TrySpendMana(amount))
                {
                    throw new ArgumentException($"Insufficient mana: {resources.CurrentMana} available, {amount} required.");
                }
                recorder?.Change(hero.Id, new BattleChange(BattleChangeKind.SpendMana, amount));
                return $"Spent {amount} MP. Mana {resources.CurrentMana}/{attributes.MaxMana.CurrentValue}.";
            case "restoreMana":
                int restored = resources.RestoreMana(amount);
                recorder?.Change(hero.Id, new BattleChange(BattleChangeKind.RestoreMana, amount));
                return $"Restored {restored} MP. Mana {resources.CurrentMana}/{attributes.MaxMana.CurrentValue}.";
            default:
                throw new ArgumentException("Unknown battle attribute command.");
        }
    }

    private BattleModifierHandle FindHandle(BattleEntityId heroId, string text)
    {
        if (!ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out ulong value) || value == 0)
        {
            throw new ArgumentException("Expected a positive modifier handle.");
        }
        if (!_handles.TryGetValue((heroId, value), out var handle))
        {
            throw new ArgumentException($"Unknown GM modifier handle {value} for this hero.");
        }
        return handle;
    }

    private static T ParseName<T>(string name) where T : struct, Enum
    {
        if (!Enum.TryParse<T>(name, true, out var value) || !string.Equals(Enum.GetName(value), name, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Expected a valid {typeof(T).Name} name.");
        }
        return value;
    }

    private static FixedPoint ParseMagnitude(string text)
    {
        const NumberStyles style = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        if (!decimal.TryParse(text, style, CultureInfo.InvariantCulture, out decimal value)
            || value < int.MinValue || value > int.MaxValue || decimal.Round(value, 4) != value)
        {
            throw new ArgumentException("Expected a decimal magnitude with up to four fractional digits.");
        }
        return (FixedPoint)value;
    }

    private string Describe(BattleHero hero)
    {
        var a = hero.Attributes;
        var text = new StringBuilder();
        text.AppendLine($"HP {a.Health.CurrentValue}/{a.MaxHealth.CurrentValue}  MP {a.Mana.CurrentValue}/{a.MaxMana.CurrentValue}");
        text.AppendLine($"AttackDamage {a.AttackDamage.CurrentValue}  AbilityPower {a.AbilityPower.CurrentValue}");
        text.AppendLine($"Armor {a.Armor.CurrentValue}  MagicResist {a.MagicResist.CurrentValue}  Tenacity {a.Tenacity.CurrentValue}");
        text.AppendLine($"MoveSpeed {a.MoveSpeed.CurrentValue}  PathingRadius {hero.Definition.PathingRadius}  CollisionRadius {a.CollisionRadius.CurrentValue}  AttackRange {a.AttackRange.CurrentValue}");
        text.AppendLine($"AttackInterval {a.AttackIntervalSeconds.CurrentValue}s  AttackWindup {a.AttackWindupSeconds.CurrentValue}s");
        text.AppendLine($"AttackSpeedBonus {a.AttackSpeedBonus.CurrentValue}  HealingReceivedMultiplier {a.HealingReceivedMultiplier.CurrentValue}");
        foreach (var (handle, modifier) in a.EnumerateModifiers())
        {
            if (text.Length >= 4000)
            {
                text.AppendLine("... more modifiers omitted");
                break;
            }
            string owner = _handles.ContainsKey((hero.Id, handle.Value)) ? "GM" : "Gameplay";
            text.AppendLine($"[{owner} Handle={handle.Value}] {modifier.Attribute} {modifier.Operation} {modifier.Magnitude}");
        }
        return text.ToString();
    }
}
#endif
