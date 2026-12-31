using System.Text.Json;
using FixedNumerics;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private readonly Dictionary<string, BattleModifierHandle> handles = new();
    private readonly Dictionary<string, BattleAttributeModifier[]> groups = new();
    private readonly Dictionary<string, BattleEntityAttributeComponent> components = new();
    private readonly List<object> events = new();

    private static BattleAttributeModifier Modifier(JsonElement data) => new(data.EnumValue<BattleAttributeId>("attribute"),
        data.EnumValue<BattleModifierOp>("modifier"), (FixedPoint)data.GetProperty("magnitude").GetDecimal());

    private object? Modify(JsonElement data, int seat)
    {
        var a = data.TryGetProperty("component", out var key) ? components[key.GetString()!] : Hero(Battle, seat).Attributes;
        var name = data.TryGetProperty("handle", out var handle) ? handle.GetString()! : "";
        BattleAttributeModifier[] Values() => data.GetProperty("values").EnumerateArray().Select(Modifier).ToArray();
        switch (data.Text("action"))
        {
            case "save": components.Add(data.Text("name"), a); break;
            case "add":
                var values = Values();
                var id = a.AddModifiers(values);
                if (name.Length > 0)
                {
                    handles.Add(name, id);
                    groups.Add(name, values);
                }
                return id.Value;
            case "overwriteSource": groups[name][data.Int("index")] = Modifier(data); break;
            case "update": a.UpdateModifiers(handles[name], Values()); break;
            case "remove": a.RemoveModifiers(handles[name]); break;
            case "has": return a.HasModifiers(handles[name]);
            case "count": return a.EnumerateModifiers().Count();
            case "compare":
                var other = handles[data.Text("other")];
                return new { sameNumber = handles[name].Value == other.Value, sameHandle = handles[name].Equals(other) };
            case "compareSpec":
                var slot = data.EnumValue<AbilitySlot>("slot");
                var first = Hero(Battle, seat).Abilities[slot];
                var second = Hero(Battle, data.Int("other")).Abilities[slot];
                return new { sameSpec = ReferenceEquals(first, second), sameAbility = ReferenceEquals(first.Ability, second.Ability) };
            default: throw new InvalidDataException($"Unknown modifier action {data}.");
        }
        return null;
    }

    private static object Resource(JsonElement data, BattleHero hero)
    {
        var r = hero.Resources;
        int amount = data.GetProperty("amount").GetInt32();
        switch (data.Text("action"))
        {
            case "spendMana": return r.TrySpendMana(amount);
            case "restoreMana": return r.RestoreMana(amount);
            case "damage": return r.LoseHealth(amount);
            case "heal":
                var (applied, overflow) = r.Heal(amount);
                return new[] { applied, overflow };
            default: throw new InvalidDataException($"Unknown resource operation {data}.");
        }
    }

    private void Observe(JsonElement data, BattleHero hero)
    {
        var a = hero.Attributes;
        var r = hero.Resources;
        foreach (var field in data.GetProperty("fields").EnumerateArray())
        {
            switch (field.GetString())
            {
                case "armor": a.Armor.Changed += (_, value) => events.Add(value); break;
                case "manaChanged": r.ManaChanged += (old, value, reason) => events.Add(new object[] { old, value, reason.ToString() }); break;
                case "healthChanged": r.HealthChanged += (old, value, reason) => events.Add(new object[] { old, value, reason.ToString() }); break;
                case "health": a.Health.Changed += (old, value) => events.Add(new object[] { "health", old, value, a.MaxHealth.CurrentValue }); break;
                case "maxHealth":
                    a.MaxHealth.Changed += (old, value) =>
                    {
                        events.Add(new object[] { "maxHealth", old, value, r.CurrentHealth });
                        if (!data.TryGetProperty("onMaxHealth", out var nested))
                        {
                            return;
                        }
                        try { events.Add(Resource(nested, hero)); }
                        catch (InvalidOperationException e) { events.Add(e.GetType().Name); }
                    };
                    break;
                default: throw new InvalidDataException($"Unknown observer {field}.");
            }
        }
    }

    private static decimal[] Position(FixedVector2 v) => [(decimal)v.X, (decimal)v.Y];

    private static object? TargetValue(BattleTarget target) => target.Kind switch
    {
        BattleTargetKind.None => null,
        BattleTargetKind.Entity => new { unit = target.EntityId.Value },
        BattleTargetKind.EntityPair => new { unit = target.EntityId.Value, second = target.SecondEntityId.Value },
        BattleTargetKind.Point => new { point = Position(target.Vector) },
        _ => new { direction = Position(target.Vector) }
    };

    private static object State(BattleHero h)
    {
        var a = h.Attributes;
        var attack = h.Abilities[AbilitySlot.BasicAttack];
        var intent = h.Intent.AbilityIntent;
        var state = h.CaptureState();
        return new
        {
            lifeState = h.Life.State.ToString(), respawnTime = (decimal)h.Life.RespawnTime, animation = h.Animation.Current.Type.ToString(),
            animationStartTime = (decimal)h.Animation.Current.StartTime, animationSequence = h.Animation.Current.Sequence,
            pathingRadius = (decimal)state.PathingRadius, collisionRadius = (decimal)state.CollisionRadius, colliderRadius = (decimal)h.Collision.Radius,
            colliderPresent = BattleCaseRunner.ColliderPresent(h), physicalShield = h.Shield.Physical,
            magicalShield = h.Shield.Magical, universalShield = h.Shield.Universal,
            health = h.Resources.CurrentHealth, maxHealth = a.MaxHealth.CurrentValue, baseHealth = a.Health.BaseValue,
            baseMaxHealth = a.MaxHealth.BaseValue, mana = h.Resources.CurrentMana, baseMana = a.Mana.BaseValue,
            missingMana = h.Resources.MissingMana, armor = a.Armor.CurrentValue, tenacity = (decimal)a.Tenacity.CurrentValue,
            magicResist = a.MagicResist.CurrentValue, attackDamage = a.AttackDamage.CurrentValue,
            abilityPower = a.AbilityPower.CurrentValue, snapshotAbilityPower = state.Attributes.AbilityPower,
            attackRange = (decimal)attack.CastRange, attackInterval = (decimal?)attack.AttackIntervalSeconds,
            consumeOnRelease = intent?.ConsumeOnRelease, nextAttackTime = (decimal)attack.NextAttackTime,
            movementBlocked = state.Movement.IsBlocked, action = state.Action.ActionSequence, command = state.Action.CommandSeq,
            actionPoint = Position(state.Action.Point), buffCount = state.BuffCount,
            buffs = Enumerable.Range(0, state.BuffCount).Select(state.Buff).Select(p => new
                { id = p.Id, source = p.SourceId, buffId = p.BuffId, start = (decimal)p.Start, end = (decimal)p.End, stacks = p.Stacks }),
            skill2CooldownEnd = (decimal)state.CooldownEnd(AbilitySlot.Skill2),
            skill3CooldownEnd = (decimal)state.CooldownEnd(AbilitySlot.Skill3),
            skill1CooldownEnd = (decimal)state.CooldownEnd(AbilitySlot.Skill1), actionSlot = state.Action.Slot.ToString(),
            castTarget = TargetValue(h.Action.Instance?.Target ?? default),
            actionTarget = state.Action.TargetId, phase = state.Action.ActionSequence == 0 ? null : state.Action.Phase.ToString(),
            animationAction = state.CurrentAnimation.ActionSequence,
            basicAttackId = attack.AbilityId,
            abilityOverrides = Enumerable.Range(0, state.OverrideCount).Select(state.Override)
                .Select(p => new { slot = p.Slot.ToString(), abilityId = p.AbilityId }),
            actionAbilityId = state.Action.AbilityId,
            projectileAbilities = Enumerable.Range(0, state.ProjectileCount).Select(i => state.Projectile(i).AbilityId),
            projectileDefinitions = Enumerable.Range(0, state.ProjectileCount).Select(i => state.Projectile(i).ProjectileDefId),
            projectiles = Enumerable.Range(0, state.ProjectileCount).Select(state.Projectile).Select(p => new
                { id = p.Id, action = p.ActionSequence, target = p.TargetId, position = Position(p.Position), damage = p.Damage }),
            castPoint = (decimal)attack.CastPointSeconds, speed = (decimal)h.Movement.State.Speed,
            position = Position(h.Transform.Position), xSign = Math.Sign((decimal)h.Transform.Position.X),
            control = h.Movement.Control.ToString(), failure = h.Movement.LastChaseFailure.ToString(),
            corners = h.Movement.RemainingPath.Length, directionX = h.Intent.MoveIntent.DirectionX,
            slot = intent?.Slot.ToString(), sequence = intent?.CommandSeq, target = TargetValue(intent?.Target ?? default),
            lockedSlot = h.Intent.LockedSlot.ToString(), @lock = TargetValue(h.Intent.LockedTarget), held = h.Intent.HeldCommandSeq
        };
    }

#if DEBUG
    private readonly BattleAttributeCommands gm = new();

    private object Gm(JsonElement data, BattleHero hero)
    {
        var action = data.Text("action");
        if (action == "targets")
        {
            return BattleTargetDiagnostics.List(hero);
        }
        if (action == "details")
        {
            var before = hero.Intent.AbilityIntent;
            var path = hero.Movement.State.PathID;
            var details = BattleTargetDiagnostics.Show(hero);
            return new { details, showsPath = details.Contains($"PathId={path}"),
                unchanged = path == hero.Movement.State.PathID && Equals(before, hero.Intent.AbilityIntent) };
        }
        return gm.Execute(hero, action, data.Int("amount"), data.Int("handle").ToString(),
            data.Field("attribute").ToString(), data.Field("modifier").ToString(), data.Int("amount").ToString(), recorder);
    }
#endif
}
