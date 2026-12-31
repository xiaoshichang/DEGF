using System.Text.Json;
using FixedNumerics;
using Collision2D;

namespace Moba.Battle.Simulation;

/// <summary>只在测试端解释检查条件。播放同一份 JSON 时无需执行任何检查。</summary>
public static class BattleCaseRunner
{
    public static int Run(string path, BattleAssets assets, int selectedVariant = 0, bool includeVariants = true)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path), new JsonDocumentOptions { AllowDuplicateProperties = false });
        var root = json.RootElement;
        if (root.TryGetProperty("format", out var kind) && kind.GetString() != "contract")
        {
            throw new InvalidDataException($"{path}: unknown format {kind}.");
        }
        var main = kind.ValueKind == JsonValueKind.Undefined ? BattleCase.Load(path, selectedVariant) : null;
        if (main?.IsRecording == true)
        {
            if (selectedVariant != 0 || root.EnumerateObject().Any(p => p.Name is not ("initial" or "inputs")))
            {
                throw new InvalidDataException("Recordings contain only initial and inputs.");
            }
            using var replay = main.Simulate(assets.Heroes, assets.Map);
            replay.VerifyRepeatability();
            return 1;
        }
        foreach (var field in new[] { "intent", "flow", "expected" })
        {
            if (!root.TryGetProperty(field, out var value) || string.IsNullOrWhiteSpace(value.GetString()))
            {
                throw new InvalidDataException($"{path}: missing {field}.");
            }
        }
        if (main == null)
        {
            return ContractRun.Execute(path, root, assets, selectedVariant);
        }
        if (selectedVariant > 0)
        {
            RunOne($"{path}#{selectedVariant}", main, root.GetProperty("variants")[selectedVariant - 1], assets);
            return 1;
        }
        RunOne(path, main, root, assets);
        int count = 1;
        if (includeVariants && root.TryGetProperty("variants", out var variants))
        {
            foreach (var variant in variants.EnumerateArray())
            {
                RunOne($"{path}#{count}", main.Variants[count - 1], variant, assets);
                count++;
            }
        }
        return count;
    }

    private static void CheckEvents(string name, BattleFrameState frame, JsonElement expected)
    {
        var actual = frame.Events;
        if (actual.Length != expected.GetArrayLength())
        {
            throw new ScenarioFailure($"{name} step={frame.FrameID}: expected {expected.GetArrayLength()} events, got {actual.Length}.",
                expected.GetRawText());
        }
        for (int i = 0; i < actual.Length; ++i)
        {
            var e = expected[i];
            var item = actual[i];
            if (e.EnumerateObject().Any(p => p.Name is not ("type" or "target" or "amount" or "source" or "action")))
            {
                throw new InvalidDataException($"Unknown event field in {e}.");
            }
            if (item.Type.ToString() != e.Text("type") || item.Target.Value != e.GetProperty("target").GetUInt32() ||
                item.ActionSequence != (e.TryGetProperty("action", out var action) ? action.GetUInt32() : 0) ||
                item.Amount != (e.TryGetProperty("amount", out var amount) ? amount.GetInt32() : 0) ||
                item.Source.Value != (e.TryGetProperty("source", out var s) ? s.GetUInt32() : 0))
            {
                throw new ScenarioFailure($"{name} step={frame.FrameID} event #{i}: expected {e}, " +
                    $"got {item.Type} {item.Source.Value}->{item.Target.Value} amount={item.Amount} action={item.ActionSequence}.", e.GetRawText());
            }
        }
    }

    private static void RunOne(string name, BattleCase input, JsonElement json, BattleAssets assets)
    {
        var checks = json.GetProperty("checks").EnumerateArray().ToArray();
        if (checks.Length == 0)
        {
            throw new InvalidDataException($"{name}: empty checks.");
        }
        var receipts = new Dictionary<(uint, uint), JsonElement>();
        var state = new List<Condition>();
        var events = new Dictionary<int, JsonElement>();
        foreach (var check in checks)
        {
            if (check.TryGetProperty("events", out var expected))
            {
                decimal at = check.GetProperty("at").GetDecimal();
                if (at < 0 || at > input.Duration || expected.ValueKind != JsonValueKind.Array ||
                    check.EnumerateObject().Any(p => p.Name is not ("at" or "events")))
                {
                    throw new InvalidDataException($"{name}: invalid event check {check}.");
                }
                events.Add(BattleCase.StepAt(at), expected);
                continue;
            }
            int actor = check.GetProperty("actor").GetInt32();
            if (input.Initial?.Heroes?.Any(h => h?.Seat == actor) != true)
            {
                throw new InvalidDataException($"{name}: undeclared actor {actor}.");
            }
            if (check.TryGetProperty("command", out var command))
            {
                receipts.Add(((uint)actor, command.GetUInt32()), check);
            }
            else
            {
                state.Add(new Condition(check, actor, input.Duration));
            }
        }
        var releases = new List<(uint Hero, decimal Time, uint Action, uint Command, uint Target)>();
        var independent = new List<(BattleEntityId Hero, BattleAbilityIntent Intent)>();
        using var file = input.Simulate(assets.Heroes, assets.Map, Inspect);
        file.VerifyRepeatability();
        if (events.Count != 0 || receipts.Count != 0 || state.Any(c => !c.Done))
        {
            var pending = receipts.Values.Concat(events.Values).Concat(state.Where(c => !c.Done).Select(c => c.Check));
            throw new ScenarioFailure($"{name}: unreached checks.", string.Join("\n", pending.Select(check => check.GetRawText())));
        }

        void Inspect(BattleInstance battle, ReplayFrame frame)
        {
            int step = (int)frame.State.FrameID;
            if (step == 0)
            {
                battle.GetSystem<BattleAbilitySystem>().Released += (hero, instance) =>
                    releases.Add((hero.Id.Value, battle.Time.ToDecimal(), instance.ActionSequence,
                        instance.CommandSeq, instance.Target.EntityId.Value));
            }
            if (events.Remove(step, out var expected))
            {
                CheckEvents(name, frame.State, expected);
            }
            if (frame.Independent != null)
            {
                independent.AddRange(frame.Independent);
            }
            string Context(uint actor) => $"{name} seed={input.Initial.Seed} step={step} actor={actor}";
            foreach (var item in frame.Operations)
            {
                if (item.Kind != ReplayOperationKind.Command)
                {
                    continue;
                }
                var key = (Actor: item.Entity.Value, item.Input.CommandSeq);
                var context = $"{Context(key.Actor)} command #{key.CommandSeq}";
                if (!receipts.Remove(key, out var check))
                {
                    if (item.Result != BattleCommandResult.Accepted)
                    {
                        throw new ScenarioFailure($"{context}: expected Accepted, actual {item.Result}.", "result = Accepted");
                    }
                    continue;
                }
                if (!check.TryGetProperty("result", out _))
                {
                    throw new InvalidDataException($"{context}: result required.");
                }
                foreach (var p in check.EnumerateObject())
                {
                    string? actual;
                    switch (p.Name)
                    {
                        case "actor": case "command": continue;
                        case "result": actual = item.Result.ToString(); break;
                        case "status": actual = item.Target?.Status.ToString(); break;
                        case "failure": actual = item.Target?.Failure.ToString(); break;
                        case "resolved":
                            if (item.Target?.Target.Equals(Target(p.Value)) == true)
                            {
                                continue;
                            }
                            actual = item.Target?.Target.Kind.ToString();
                            break;
                        default: throw new InvalidDataException($"{context}: unknown command check {p.Name}.");
                    }
                    if (p.Name == "resolved" || p.Value.GetString() != actual)
                    {
                        throw new ScenarioFailure($"{context} {p.Name}: expected {p.Value}, actual {actual}.", check.GetRawText());
                    }
                }
            }

            foreach (var condition in state)
            {
                if (condition.Done || step < condition.First)
                {
                    continue;
                }
                var hero = (BattleHero)battle.GetSystem<BattleEntitySystem>().Entities[condition.Actor - 1];
                var mismatch = Compare(condition.Check, hero, frame, assets, independent, releases);
                if (mismatch != null && (!condition.Any || step == condition.Last))
                {
                    throw new ScenarioFailure($"{Context(hero.Id.Value)} at={condition.Check.GetProperty("at")}s {mismatch}",
                        condition.Check.GetRawText());
                }
                condition.Done = condition.Any ? mismatch == null : step == condition.Last;
            }
        }
    }

    private sealed class Condition
    {
        internal JsonElement Check { get; }
        internal int Actor { get; }
        internal int First { get; }
        internal int Last { get; }
        internal bool Any { get; }
        internal bool Done;

        internal Condition(JsonElement check, int actor, decimal duration)
        {
            Check = check;
            Actor = actor;
            var start = check.GetProperty("at").GetDecimal();
            var end = check.TryGetProperty("until", out var until) ? until.GetDecimal() : start;
            if (start < 0 || end < start || end > duration)
            {
                throw new InvalidDataException($"Bad check interval {check}.");
            }
            First = BattleCase.StepAt(start);
            Last = BattleCase.StepAt(end);
            Any = check.TryGetProperty("eventually", out var any) && any.GetBoolean();
        }
    }

    internal static FixedVector2 Vector(JsonElement value)
    {
        if (value.GetArrayLength() != 2)
        {
            throw new InvalidDataException("Expected a two-dimensional vector.");
        }
        return new FixedVector2((FixedPoint)value[0].GetDecimal(), (FixedPoint)value[1].GetDecimal());
    }

    internal static BattleTarget Target(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return BattleTarget.None;
        }
        if (value.TryGetProperty("direction", out var d))
        {
            return BattleTarget.FromDirection(Vector(d));
        }
        if (value.TryGetProperty("point", out var p))
        {
            return BattleTarget.FromPoint(Vector(p));
        }
        var id = new BattleEntityId(value.GetProperty("unit").GetUInt32());
        return value.TryGetProperty("second", out var second)
            ? BattleTarget.FromEntityPair(id, new BattleEntityId(second.GetUInt32())) : BattleTarget.FromEntity(id);
    }

    private static string? Compare(JsonElement check, BattleHero hero, ReplayFrame frame, BattleAssets assets,
        List<(BattleEntityId Hero, BattleAbilityIntent Intent)> independent,
        List<(uint Hero, decimal Time, uint Action, uint Command, uint Target)> releases)
    {
        var ability = hero.Intent.AbilityIntent;
        var state = frame.State.Heroes[hero.Seat.SeatId - 1];
        bool hasExpectation = false;
        foreach (var p in check.EnumerateObject())
        {
            var value = p.Value;
            if (p.Name is "at" or "actor" or "until" or "eventually")
            {
                continue;
            }
            hasExpectation = true;
            if (p.Name is "damageResult" or "healResult")
            {
                var mismatch = CompareSettlement(hero, p.Name, value);
                if (mismatch != null)
                {
                    return mismatch;
                }
                continue;
            }
            object? actual = p.Name switch
            {
                "lifeState" => state.LifeState.ToString(),
                "respawnTime" => state.RespawnTime,
                "killer" => hero.Life.LastDeath?.Context.Instigator.Value ?? 0,
                "collisionEnabled" => hero.Collision.Enabled,
                "colliderPresent" => ColliderPresent(hero),
                "physicalShield" => state.PhysicalShield,
                "magicalShield" => state.MagicalShield,
                "universalShield" => state.UniversalShield,
                "shield" => state.TotalShield,
                "direction" => state.Direction,
                "stick" => new[] { (int)state.MoveIntent.DirectionX, state.MoveIntent.DirectionY },
                "control" => state.Movement.Control.ToString(),
                "animation" => state.CurrentAnimation.Type.ToString(),
                "animationAction" => state.CurrentAnimation.ActionSequence,
                "previousAnimationAction" => state.PreviousAnimation.ActionSequence,
                "animationSequence" => state.CurrentAnimation.Sequence,
                "animationStartTime" => state.CurrentAnimation.StartTime,
                "previousAnimation" => state.PreviousAnimation.Type.ToString(),
                "path" => hero.Movement.State.PathID,
                "corners" => hero.Movement.RemainingPath.Length,
                "failure" => hero.Movement.LastChaseFailure.ToString(),
                "health" => state.Health,
                "maxHealth" => state.MaxHealth,
                "mana" => state.Mana,
                "fullMana" => state.Mana == state.Attributes.MaxMana,
                "attackRange" => state.Attributes.AttackRange,
                "attackDamage" => state.Attributes.AttackDamage,
                "abilityPower" => state.Attributes.AbilityPower,
                "armor" => state.Attributes.Armor,
                "tenacity" => state.Attributes.Tenacity,
                "healingReceivedMultiplier" => state.Attributes.HealingReceivedMultiplier,
                "controlImmune" => hero.Controls.IsImmune,
                "taunted" => hero.Controls.IsStatusActive(BattleTags.State_Control_Taunt),
                "stunned" => hero.Controls.IsStatusActive(BattleTags.State_Control_Stun),
                "rooted" => hero.Controls.IsStatusActive(BattleTags.State_Control_Root),
                "disarmed" => hero.Controls.IsStatusActive(BattleTags.State_Control_Disarm),
                "knockedUp" => hero.Controls.IsStatusActive(BattleTags.State_Control_Knockup),
                "blinded" => hero.Controls.IsStatusActive(BattleTags.State_Control_Blind),
                "silenced" => hero.Controls.IsStatusActive(BattleTags.State_Control_Silence),
                "knockedBack" => hero.Controls.IsStatusActive(BattleTags.State_Control_Knockback),
                "magicResist" => state.Attributes.MagicResist,
                "moveSpeed" => state.Attributes.MoveSpeed,
                "attackInterval" => state.Attributes.AttackIntervalSeconds,
                "basicAttackId" => hero.Abilities[AbilitySlot.BasicAttack].AbilityId,
                "abilityOverrides" => Enumerable.Range(0, state.OverrideCount).Select(state.Override)
                    .Select(p => new { slot = p.Slot.ToString(), abilityId = p.AbilityId }).ToArray(),
                "actionAbilityId" => state.Action.AbilityId,
                "projectileAbilities" => Enumerable.Range(0, state.ProjectileCount).Select(i => state.Projectile(i).AbilityId).ToArray(),
                "projectileDefinitions" => Enumerable.Range(0, state.ProjectileCount).Select(i => state.Projectile(i).ProjectileDefId).ToArray(),
                "projectiles" => Enumerable.Range(0, state.ProjectileCount).Select(state.Projectile).Select(x => x.TargetId == 0
                    ? (object)new
                    {
                        id = x.Id, action = x.ActionSequence, slot = x.Slot.ToString(), at = x.LaunchTime.ToDecimal(),
                        step = new[] { x.Step.X.ToDecimal(), x.Step.Y.ToDecimal() }, position = new[] { x.Position.X.ToDecimal(), x.Position.Y.ToDecimal() }
                    }
                    : new
                    {
                        id = x.Id, action = x.ActionSequence, target = x.TargetId,
                        at = x.LaunchTime.ToDecimal(), raw = x.Damage,
                        speed = hero.Definition.Resolve(x.Slot, x.AbilityId).Graph.GetProjectile(x.ProjectileDefId).Speed.ToDecimal(), position = new[] { x.Position.X.ToDecimal(), x.Position.Y.ToDecimal() }
                    }).ToArray(),
                "damageCount" => hero.Battle.GetSystem<BattleSettlementSystem>().DamageResults.Count(x => x.Request.Target == hero.Id),
                "areaCount" => Enumerable.Range(0, frame.State.World.AreaCount)
                    .Count(i => frame.State.World.AreaAt(i).SourceId == hero.Id.Value),
                "areaCenters" => Enumerable.Range(0, frame.State.World.AreaCount).Select(frame.State.World.AreaAt)
                    .Where(x => x.SourceId == hero.Id.Value).OrderBy(x => x.Id)
                    .Select(x => new[] { x.Center.X.ToDecimal(), x.Center.Y.ToDecimal() }).ToArray(),
                "summons" => Enumerable.Range(0, frame.State.World.SummonCount).Select(frame.State.World.SummonAt)
                    .Where(x => x.OwnerId == hero.Id.Value).OrderBy(x => x.EntityId)
                    .Select(x => new { id = x.EntityId, definition = x.DefinitionId, health = x.Health,
                        position = new[] { x.Position.X.ToDecimal(), x.Position.Y.ToDecimal() } }).ToArray(),
                "buffCount" => state.BuffCount,
                "buffs" => Enumerable.Range(0, state.BuffCount).Select(state.Buff).Select(x =>
                    new { buffId = x.BuffId, source = x.SourceId, stacks = x.Stacks }).ToArray(),
                "actionPoint" => state.Action.Point,
                "skill1Charges" => hero.Abilities[AbilitySlot.Skill1].ChargesAt(hero.Battle.Time),
                "skill1NextRecharge" => hero.Abilities[AbilitySlot.Skill1].NextRechargeAt(hero.Battle.Time),
                "skill2Charges" => hero.Abilities[AbilitySlot.Skill2].ChargesAt(hero.Battle.Time),
                "skill2NextRecharge" => hero.Abilities[AbilitySlot.Skill2].NextRechargeAt(hero.Battle.Time),
                "skill2CooldownEnd" => state.CooldownEnd(AbilitySlot.Skill2),
                "skill3CooldownEnd" => state.CooldownEnd(AbilitySlot.Skill3),
                "skill1CooldownEnd" => state.CooldownEnd(AbilitySlot.Skill1),
                "nextAttackTime" => state.NextAttackTime,
                "consumeOnRelease" => ability?.ConsumeOnRelease,
                "actionSequence" => state.Action.ActionSequence,
                "actionSlot" => state.Action.ActionSequence == 0 ? null : state.Action.Slot.ToString(),
                "phase" => state.Action.ActionSequence == 0 ? null : state.Action.Phase.ToString(),
                "phaseStart" => state.Action.PhaseStartTime,
                "phaseDuration" => state.Action.PhaseDuration,
                "actionCommand" => state.Action.CommandSeq == 0 ? null : state.Action.CommandSeq,
                "castTarget" => hero.Action.Instance?.Target,
                "actionTarget" => state.Action.TargetId == 0 ? null : BattleTarget.FromEntity(new BattleEntityId(state.Action.TargetId)),
                "movementBlocked" => hero.Movement.State.IsBlocked,
                "releases" => releases.Where(x => x.Hero == hero.Id.Value).Select(x =>
                    new { at = x.Time, action = x.Action, command = x.Command, target = x.Target }).ToArray(),
                "position" => state.Position,
                "revalidatedOffset" when ability.HasValue => hero.Battle.GetSystem<BattleTargetingSystem>()
                    .ValidateTarget(hero, hero.Abilities[ability.Value.Slot], ability.Value.Target).Target.Vector - state.Position,
                "xSign" => state.Position.X > 0 ? 1 : state.Position.X < 0 ? -1 : 0,
                "intent" => ability?.Type.ToString(),
                "hasIntent" => ability.HasValue,
                "slot" => ability?.Slot.ToString(),
                "sequence" => ability?.CommandSeq,
                "begin" => ability?.BeginCommandSeq,
                "held" => hero.Intent.HeldCommandSeq,
                "target" => ability?.Target,
                "lock" => hero.Intent.LockedTarget,
                "independent" => independent.Where(x => x.Hero == hero.Id).Select(x => x.Intent.Slot.ToString()).ToArray(),
                "independentSequences" => independent.Where(x => x.Hero == hero.Id).Select(x => x.Intent.CommandSeq).ToArray(),
                "spec" => MatchesSpec(value, hero, assets),
                _ => throw new InvalidDataException($"Unknown state check {p.Name}.")
            };
            bool equal = actual switch
            {
                FixedPoint fp => fp == (FixedPoint)value.GetDecimal(),
                FixedVector2 point => point == Vector(value),
                BattleTarget target => target.Equals(Target(value)),
                bool valid when p.Name == "spec" => valid,
                _ => JsonElement.DeepEquals(value, JsonSerializer.SerializeToElement(actual))
            };
            if (!equal)
            {
                return $"{p.Name}: expected {value.GetRawText()}, actual {(actual is Array ? JsonSerializer.Serialize(actual) : actual ?? "null")}.";
            }
        }
        if (!hasExpectation)
        {
            throw new InvalidDataException($"Empty check {check}.");
        }
        return null;
    }

    // 结果只在产生它的逻辑步检查。index 是该目标在当步同类结果中的零基序号。
    private static string? CompareSettlement(BattleHero hero, string name, JsonElement condition)
    {
        var system = hero.Battle.GetSystem<BattleSettlementSystem>();
        int index = condition.TryGetProperty("index", out var number) ? number.GetInt32() : 0;
        if (index < 0)
        {
            throw new InvalidDataException("Negative settlement index.");
        }
        var damage = name == "damageResult" ? system.DamageResults.Where(r => r.Request.Target == hero.Id).ElementAtOrDefault(index) : null;
        var heal = name == "healResult" ? system.HealResults.Where(r => r.Request.Target == hero.Id).ElementAtOrDefault(index) : null;
        if (damage == null && heal == null)
        {
            return $"Missing {name}[{index}].";
        }
        foreach (var field in condition.EnumerateObject())
        {
            if (field.Name == "index")
            {
                continue;
            }
            object actual = damage != null ? field.Name switch
            {
                "source" => damage.Request.Context.Instigator.Value,
                "abilityId" => damage.Request.Context.AbilityId,
                "action" => damage.Request.Context.ActionSequence,
                "commitTime" => damage.Request.Context.CommitTime.ToDecimal(),
                "hitTime" => damage.HitTime.ToDecimal(),
                "tags" => Enumerable.Range(0, damage.Request.Tags.Count).Select(i => damage.Request.Tags[i].Name).ToArray(),
                "type" => damage.Request.Type.ToString(),
                "derived" => damage.Request.IsDerived,
                "raw" => damage.Request.Amount.ToDecimal(),
                "baseDamage" => damage.Request.BaseDamage.ToDecimal(),
                "baseDamageMultiplier" => damage.Request.BaseDamageMultiplier.ToDecimal(),
                "bonusDamage" => damage.Request.BonusDamage.ToDecimal(),
                "outcome" => damage.Outcome.ToString(),
                "resistance" => damage.Resistance,
                "effectiveResistance" => damage.EffectiveResistance,
                "mitigatedDamage" => damage.MitigatedDamage,
                "shieldAbsorbed" => damage.ShieldAbsorbed,
                "absorptions" => damage.Absorptions.Select(a => new { handle = a.Shield.Handle, amount = a.Amount, broken = a.Broken }),
                "healthLost" => damage.HealthLost,
                "overkill" => damage.Overkill,
                "lethal" => damage.Lethal,
                _ => throw new InvalidDataException($"Unknown damage check {field.Name}.")
            } : field.Name switch
            {
                "source" => heal!.Request.Context.Instigator.Value,
                "raw" => heal!.Request.Amount.ToDecimal(),
                "validTarget" => heal!.ValidTarget,
                "adjusted" => heal!.Adjusted,
                "applied" => heal!.Applied,
                "overflow" => heal!.Overflow,
                _ => throw new InvalidDataException($"Unknown heal check {field.Name}.")
            };
            if (!JsonElement.DeepEquals(field.Value, JsonSerializer.SerializeToElement(actual)))
            {
                return $"{name}[{index}].{field.Name}: expected {field.Value}, actual {JsonSerializer.Serialize(actual)}.";
            }
        }
        return null;
    }

    // 检查查询结果中的实际碰撞体，避免仅验证组件缓存的开关。
    internal static bool ColliderPresent(BattleHero hero)
    {
        Span<ColliderId> hits = stackalloc ColliderId[BattleSeat.Capacity];
        var world = hero.Battle.GetSystem<BattleCollisionSystem>();
        var shape = ColliderShape2D.CreateCircle(hero.Collision.Radius);
        var result = world.Overlap(shape, hero.Transform.Position, new CollisionFilter(BattleCollisionSystem.UnitLayer), hits);
        return hits[..result.WrittenCount].Contains(hero.Collision.ColliderId);
    }

    private static bool MatchesSpec(JsonElement check, BattleHero hero, BattleAssets assets)
    {
        var slot = Enum.Parse<AbilitySlot>(check.GetProperty("slot").GetString()!);
        var id = check.GetProperty("id").GetInt32();
        var config = assets.Config.Abilities[id];
        var spec = hero.Abilities[slot];
        var ability = spec.Ability;
        return spec.AbilityId == id && spec.Slot == slot && spec.OwnerId == hero.Id
            && ability.Type == AbilityType.Skill && ability.ActivationPolicy == AbilityActivationPolicy.Once
            && spec.AttackIntervalSeconds == null && config.InputMode == check.GetProperty("inputMode").GetString()
            && config.IndicatorType == check.GetProperty("indicator").GetString()
            && ability.TargetType.ToString() == check.GetProperty("targetType").GetString()
            && ability.OutOfRangePolicy.ToString() == check.GetProperty("rangePolicy").GetString()
            && spec.CastRange == (FixedPoint)config.CastRange && spec.CastPointSeconds == (FixedPoint)config.CastPointSeconds
            && ability.CooldownSeconds == (FixedPoint)config.CooldownSeconds && ability.RechargeSeconds == (FixedPoint)config.RechargeSeconds
            && ability.MaxCharges == config.MaxCharges && ability.ManaCost == config.ManaCost
            && ability.Shape.Equals(new AbilityShape((FixedPoint)config.Shape.Radius, (FixedPoint)config.Shape.InnerRadius,
                (FixedPoint)config.Shape.Width, (FixedPoint)config.Shape.AngleDegrees, (FixedPoint)config.Shape.Distance));
    }
}
