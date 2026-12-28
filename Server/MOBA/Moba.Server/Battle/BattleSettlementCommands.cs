#if DEBUG
using System.Globalization;
using Moba.Battle;

namespace Moba;

/// <summary>调试命令与场景使用相同的参数校验和录像输入。来源只能是当前主控。</summary>
internal static class BattleSettlementCommands
{
    internal static string Execute(BattleHero actor, int target, string op, string type, string value, string extra, string tags)
    {
        if (op == null || type == null || value == null || extra == null || tags == null)
        {
            throw new ArgumentException("Missing arguments.");
        }
        if (target <= 0 || !actor.Battle.GetSystem<BattleEntitySystem>().TryGetEntity(new((uint)target), out var entity)
            || entity is not BattleHero hero)
        {
            throw new ArgumentException("Unknown hero ID.");
        }
        if (op == "Life")
        {
            return Describe(hero);
        }
        if (op == "Buffs")
        {
            var list = actor.Battle.GetSystem<BattleBuffSystem>().Active.Where(b => b.Context.Owner == hero.Id);
            return !list.Any() ? "No buffs." : string.Join("\n", list.Select(b =>
                $"Id={b.Id} Owner={hero.Id.Value} Source={b.Context.Caster.Id.Value} Ability={b.Context.Origin.AbilityId} " +
                $"Action={b.Context.Origin.ActionSequence} Start={b.Start}s Expires={b.End}s Stacks={b.Context.StackCount}"));
        }
        if (op == "Shields")
        {
            return hero.Shield.Shields.Count == 0 ? "No shields." : string.Join("\n", hero.Shield.Shields.Select(s =>
                $"Handle={s.Handle} {s.Type} Source={s.Context.Instigator.Value} Remaining={s.Remaining} Expires={s.ExpireTime}s"));
        }

        var input = new BattleCase.Operation { Op = op, Target = new BattleCase.Target { Unit = target } };
        if (!string.IsNullOrEmpty(type))
        {
            input.Type = op == "AddDefense" ? type : char.ToUpperInvariant(type[0]) + type[1..].ToLowerInvariant();
        }
        if (!string.IsNullOrEmpty(tags))
        {
            input.Tags = tags.Split(',');
        }
        if (op == "RemoveShield")
        {
            input.Handle = ulong.Parse(value, CultureInfo.InvariantCulture);
            if (!hero.Shield.Shields.Any(s => s.Handle == input.Handle))
            {
                throw new ArgumentException("Unknown shield handle.");
            }
        }
        else if (!string.IsNullOrEmpty(value))
        {
            input.Amount = decimal.Parse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
        if (op == "ApplyDamage")
        {
            input.Penetration = int.Parse(extra, CultureInfo.InvariantCulture);
        }
        if (op is "AddDefense" or "AddShield")
        {
            input.Duration = decimal.Parse(extra, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
        if (op == "Respawn" ? hero.Life.State != BattleLifeState.Dead : !hero.Life.IsAlive)
        {
            throw new ArgumentException("Invalid target life state.");
        }
        input.CombatChange().Apply(actor);
        return $"Queued {op} for {target}.";
    }

    private static string Describe(BattleHero hero)
    {
        var life = hero.Life;
        string text = $"{life.State} HP={hero.Resources.CurrentHealth} MP={hero.Resources.CurrentMana} " +
            $"Respawn={life.RespawnTime}s Killer={life.LastDeath?.Context.Instigator.Value ?? 0}";
        if (life.LastDamage is { } d)
        {
            text += $"\n{d.HitTime}s {d.Outcome} Source={d.Request.Context.Instigator.Value} {d.Request.Type} Raw={d.Request.Amount} " +
                $"Resistance={d.Resistance} Penetration={d.Request.Penetration} Effective={d.EffectiveResistance} " +
                $"Mitigated={d.MitigatedDamage} Absorbed={d.ShieldAbsorbed} Lost={d.HealthLost} HP={d.HealthBefore}->{d.HealthAfter} Lethal={d.Lethal}";
        }
        if (life.LastHeal is { } h)
        {
            text += $"\n{h.HitTime}s Heal Source={h.Request.Context.Instigator.Value} Adjusted={h.Adjusted} Applied={h.Applied} Overflow={h.Overflow}";
        }
        return text;
    }
}
#endif
