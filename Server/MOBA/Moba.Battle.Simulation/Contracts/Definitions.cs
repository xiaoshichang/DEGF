using Moba.Share.Data;
using static Moba.Battle.BattleOperation;
using System.Text.Json;
using FixedNumerics;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private static readonly string Root = Path.Combine(AppContext.BaseDirectory, "Data");
    private static AbilityConfig SkillConfig(int id) => AbilityConfigLoader.Read(AbilityConfigLoader.GetFilePath(id, Root));

    private object Config(JsonElement d)
    {
        int id = d.Int("id");
        switch (d.Text("action"))
        {
            case "overrideReference":
                var draft = SkillConfig(id);
                var buffs = BuffConfigLoader.LoadAll(Root);
                var buffId = draft.Graph.Nodes.Single(n => n.Type == nameof(AbilityNodeKind.CreateBuff)).BuffId;
                buffs[buffId].Graph.Nodes.Single(n => n.Type == nameof(AbilityNodeKind.AddAbilityOverride)).AbilityId = d.Int("replacement");
                try
                {
                    BattleConfig.CompileAbilities(assets.Config.Abilities, buffs, BuffConfig.CompileAll(buffs), assets.Config.Objects, out _);
                    return true;
                }
                catch (InvalidDataException) { return false; }
            case "saveAbility":
                var edited = SkillConfig(id);
                var graph = edited.Graph;
                graph.AbilityAbortSeq = d.GetProperty("abort").Deserialize<int[]>();
                edited.ManaCostTiming = Enum.Parse<AbilityCastTiming>(d.Text("manaCostTiming"));
                var folder = Directory.CreateTempSubdirectory("MobaAbility-");
                try
                {
                    AbilityConfigLoader.Save(edited, folder.FullName);
                    var loaded = AbilityConfigLoader.Load(id, folder.FullName);
                    return new
                    {
                        stable = AbilityConfigLoader.Serialize(edited) == AbilityConfigLoader.Serialize(loaded),
                        windupCue = loaded.Presentation?.Windup, commitCue = loaded.Presentation?.Commit,
                        bindings = loaded.Graph.Nodes.Select(n => new
                        {
                            n.Type,
                            Cue = n.ProjectileId != 0 ? assets.Config.Projectiles[n.ProjectileId].Presentation :
                                n.AreaId != 0 ? assets.Config.Areas[n.AreaId].Presentation : n.Presentation
                        }).Where(n => n.Cue != null).Select(n => new
                        {
                            type = n.Type, active = n.Cue.Active, hit = n.Cue.Hit, land = n.Cue.Land
                        }),
                        abort = loaded.Graph.AbilityAbortSeq, windupEnd = loaded.Graph.AbilityWindupEndSeq,
                        onHit = loaded.Graph.Nodes.FirstOrDefault(n => n.Type == nameof(AbilityNodeKind.CreateProjectile))?.OnHit,
                        buffs = loaded.Graph.Nodes.Where(n => n.Type == nameof(AbilityNodeKind.CreateBuff)).Select(n =>
                            new { buffId = n.BuffId, lifetimeBinding = n.LifetimeBinding ?? "None" }),
                        manaCostTiming = loaded.ManaCostTiming.ToString(), cooldownStartTiming = loaded.CooldownStartTiming.ToString()
                    };
                }
                finally { folder.Delete(recursive: true); }
            case "ability":
                var skill = SkillConfig(id);
                var projectiles = ProjectileConfigLoader.LoadAll(Root);
                foreach (var p in d.GetProperty("set").EnumerateObject())
                {
                    switch (p.Name)
                    {
                        case "graph": skill.Graph = ReadGraph<AbilityGraphConfig>(d.GetProperty("set")); break;
                        case "windupEnd": skill.Graph.AbilityWindupEndSeq = p.Value.Deserialize<int[]>(); break;
                        case "onHit": skill.Graph.Nodes.Single(n => n.Type == nameof(AbilityNodeKind.CreateProjectile)).OnHit = p.Value.GetInt32(); break;
                        case "onDestroy": skill.Graph.Nodes.Single(n => n.Type == nameof(AbilityNodeKind.CreateProjectile)).OnDestroy = p.Value.GetInt32(); break;
                        case "output":
                            skill.Graph.Nodes.Single(n => n.Id == p.Value.Int("node")).Output = p.Value.Text("name");
                            break;
                        case "damageExpression": skill.Graph.Nodes.Single(n => n.Type == nameof(AbilityNodeKind.Damage)).Expression = p.Value.GetString(); break;
                        case "passiveBuffId": skill.PassiveBuffId = p.Value.GetInt32(); break;
                        case "attackType": skill.AttackType = p.Value.GetString(); break;
                        case "recoverySeconds": skill.RecoverySeconds = p.Value.GetDouble(); break;
                        case "projectileSpeed": projectiles[skill.Graph.Nodes.First(n => n.Type == nameof(AbilityNodeKind.CreateProjectile)).ProjectileId].Speed = p.Value.GetDouble(); break;
                        case "castPointSeconds": skill.CastPointSeconds = p.Value.GetDouble(); break;
                        case "maxCharges": skill.MaxCharges = p.Value.GetInt32(); break;
                        case "rechargeSeconds": skill.RechargeSeconds = p.Value.GetDouble(); break;
                        case "innerRadius": skill.Shape.InnerRadius = p.Value.GetDouble(); break;
                        case "inputMode": skill.InputMode = p.Value.GetString(); break;
                        case "firstPhase": skill.Conflict.PhaseOverrides[0].Phase = p.Value.GetString(); break;
                        case "intentMove": skill.Conflict.IntentOverrides = new IntentRuleConfig { Move = p.Value.GetString() }; break;
                        default: throw new InvalidDataException($"Unknown ability field {p.Name}.");
                    }
                }
                if (AbilityConfigLoader.Validate(skill) != null)
                {
                    return false;
                }
                try
                {
                    var definitions = new Dictionary<int, BuffConfig>(assets.Config.Buffs);
                    foreach (var buff in BuffDefinitions(d))
                    {
                        definitions[buff.Id] = buff;
                    }
                    foreach (var projectile in ProjectileDefinitions(d))
                    {
                        projectiles[projectile.Id] = projectile;
                    }
                    skill.CreateAbility(BuffConfig.CompileAll(definitions), new SkillObjectDefinitions(projectiles.Values, assets.Config.Areas.Values));
                    return true;
                }
                catch (InvalidDataException) { return false; }
            case "hero":
                var hero = HeroConfigLoader.Read(HeroConfigLoader.GetFilePath(id, Root));
                var binding = hero.Abilities[d.Int("index")];
                foreach (var p in d.GetProperty("set").EnumerateObject())
                {
                    switch (p.Name)
                    {
                        case "slot": binding.Slot = p.Value.GetString(); break;
                        case "abilityId": binding.AbilityId = p.Value.GetInt32(); break;
                        case "maxMana": hero.Attributes.MaxMana = p.Value.GetInt32(); break;
                        case "attackWindupSeconds": hero.Attributes.AttackWindupSeconds = p.Value.GetDouble(); break;
                        default: throw new InvalidDataException($"Unknown hero field {p.Name}.");
                    }
                }
                var error = d.Flag("references") ? hero.ValidateAbilityReferences(assets.Config.Abilities) : HeroConfigLoader.Validate(hero);
                return new { valid = error == null, slot = hero.Abilities[d.Int("index")].Slot, error };
            case "rules":
                var rules = BattleRulesConfigLoader.Load(Root);
                if (d.TryGetProperty("removeAction", out var index))
                {
                    rules.ActionRules = rules.ActionRules.Where((_, i) => i != index.GetInt32()).ToArray();
                }
                if (d.TryGetProperty("current", out var current))
                {
                    rules.IntentRules[d.Int("index")].Current = current.GetString();
                }
                if (d.TryGetProperty("status", out var status))
                {
                    var tag = BattleCase.ParseControlTag(status.GetString());
                    rules.StatusRules.Single(r => r.Tag == tag.Name).Priority = d.Int("priority");
                }
                return BattleRulesConfigLoader.Validate(rules) == null;
            case "decode": return Decode(d, id);
            case "lineup": return Lineup();
            default: throw new InvalidDataException($"Unknown config operation {d}.");
        }
    }

    private bool Decode(JsonElement d, int id)
    {
        var local = new Dictionary<int, HeroDefinition>(assets.Heroes);
        var h = local[id];
        var first = h.Skill1;
        var rules = h.ConflictRules;
        if (d.TryGetProperty("shape", out var shape))
        {
            first = new Ability(first.Id, first.TargetType, first.OutOfRangePolicy, first.InputTrigger, first.CastRange,
                first.ManaCost, first.CooldownSeconds, first.CastPointSeconds, first.RecoverySeconds, first.MaxCharges,
                first.RechargeSeconds, new AbilityShape(0, 0, 0, (FixedPoint)shape.GetProperty("angleDegrees").GetDecimal(), 0), first.Tags);
        }
        if (d.TryGetProperty("repathInterval", out var interval))
        {
            var config = BattleRulesConfigLoader.Load(Root);
            config.ChaseRepathInterval = interval.GetDouble();
            rules = config.Compile(assets.Config.Abilities.Values);
        }
        var buffDefinitions = BuffConfig.CompileAll(assets.Config.Buffs);
        var projectiles = ProjectileConfigLoader.LoadAll(Root);
        SkillObjectDefinitions Objects() => new(projectiles.Values, assets.Config.Areas.Values);
        var overrides = new Dictionary<(AbilitySlot, int), Ability>(h.OverrideAbilities);
        if (d.TryGetProperty("overrideSpeed", out var overrideSpeed))
        {
            var replacement = SkillConfig(d.Int("overrideId"));
            projectiles[replacement.Graph.Nodes.First(n => n.Type == nameof(AbilityNodeKind.CreateProjectile)).ProjectileId].Speed = overrideSpeed.GetDouble();
            overrides[(AbilitySlot.BasicAttack, replacement.Id)] = replacement.CreateAbility(buffDefinitions, Objects());
        }
        var attack = SkillConfig(h.BasicAttack.Id);
        if (d.TryGetProperty("recoverySeconds", out var recovery))
        {
            attack.RecoverySeconds = recovery.GetDouble();
        }
        if (d.TryGetProperty("projectileSpeed", out var speed))
        {
            projectiles[attack.Graph.Nodes.First(n => n.Type == nameof(AbilityNodeKind.CreateProjectile)).ProjectileId].Speed = speed.GetDouble();
        }
        local[id] = new HeroDefinition(id, h.Attributes, h.PathingRadius, attack.CreateAbility(buffDefinitions, Objects()),
            first, h.Skill2, h.Skill3, rules, overrides);
        if (d.Flag("remove"))
        {
            local.Remove(id);
        }
        return BattleInitDataCodec.TryDecode(run.Init.BattleId, BattleInitDataCodec.Encode(run.Init, assets.Map), local, assets.Map, out _);
    }

    private object Lineup()
    {
        var client = new BattleConfig(Root);
        var init = run.Init;
        var payload = BattleInitDataCodec.Encode(init, assets.Map);
        if (!BattleInitDataCodec.TryDecode(init.BattleId, payload, client.Definitions, assets.Map, out var decoded))
        {
            return new { decoded = false };
        }
        var skills = new List<int>();
        var seats = new List<object>();
        static FixedPoint Seconds(double value) => (FixedPoint)Math.Round((decimal)value, 4, MidpointRounding.AwayFromZero);
        for (int i = 0; i < decoded.Heroes.Count; ++i)
        {
            var seat = decoded.Heroes[i];
            var source = init.Heroes[i];
            int id = seat.Seat.HeroId;
            var h = (BattleHero)Battle.GetSystem<BattleEntitySystem>().GetEntity(seat.EntityId);
            var basis = client.Heroes[id].Attributes;
            var state = h.CaptureState().Attributes;
            var attack = h.Abilities[AbilitySlot.BasicAttack];
            foreach (var binding in client.Heroes[id].Abilities)
            {
                skills.Add(h.Abilities[Enum.Parse<AbilitySlot>(binding.Slot)].AbilityId == binding.AbilityId ? binding.AbilityId : -1);
            }
            seats.Add(new
            {
                id, team = seat.Seat.TeamId,
                local = ReferenceEquals(client.Definitions[id], seat.Definition) && !ReferenceEquals(source.Definition, seat.Definition),
                spawn = source.EntityId == seat.EntityId && source.SpawnPosition == seat.SpawnPosition && source.SpawnDirection == seat.SpawnDirection,
                stats = basis.MaxHealth == state.Health && basis.MaxMana == state.Mana && state.Mana > 0 &&
                    basis.AttackDamage == state.AttackDamage && basis.AbilityPower == state.AbilityPower &&
                    basis.Armor == state.Armor && basis.MagicResist == state.MagicResist &&
                    (FixedPoint)basis.PathingRadius == seat.PathingRadius && (FixedPoint)basis.CollisionRadius == state.CollisionRadius && (FixedPoint)basis.MoveSpeed == state.MoveSpeed,
                attack = attack.Ability.AttackType.ToString(),
                activation = attack.Ability.ActivationPolicy.ToString(), policy = attack.Ability.OutOfRangePolicy.ToString(),
                recoverySeconds = attack.RecoverySeconds.ToDecimal(), projectileSpeed = client.Abilities[attack.AbilityId].Graph.Nodes
                    .Where(n => n.Type == nameof(AbilityNodeKind.CreateProjectile))
                    .Select(n => attack.Ability.Graph.GetProjectile(n.ProjectileId).Speed.ToDecimal()).FirstOrDefault(),
                timing = (FixedPoint)basis.AttackRange == attack.CastRange && Seconds(basis.AttackWindupSeconds) == attack.CastPointSeconds
                    && Seconds(basis.AttackIntervalSeconds) == attack.AttackIntervalSeconds
            });
        }
        var definitions = client.Definitions.Values.First();
        foreach (var summon in client.Summons.Values)
        {
            var unit = definitions.Summons[summon.Id];
            foreach (var binding in summon.Abilities)
            {
                skills.Add(unit[Enum.Parse<AbilitySlot>(binding.Slot)]?.Id == binding.AbilityId ? binding.AbilityId : -1);
            }
        }
        return new { decoded = true, size = payload.Length == BattleInitDataCodec.MessageBytes, seed = init.RandomSeed == decoded.RandomSeed,
            heroes = client.Heroes.Count, abilities = client.Abilities.Count,
            bindings = skills.Concat(definitions.OverrideAbilities.Keys.Select(key => key.AbilityId)).Distinct().Order()
                .SequenceEqual(client.Abilities.Keys.Order()), seats };
    }

    private static object Rule(JsonElement d)
    {
        var rules = BattleRulesConfigLoader.Load(Root);
        if (d.Text("action") == "compile")
        {
            var skill = SkillConfig(d.Int("id"));
            skill.Conflict.ActionOverrides = new ActionRuleConfig { Move = d.Text("move"), Independent = d.Text("independent") };
            var compiled = rules.CompileSkill(skill);
            var phases = new Dictionary<string, object?>();
            foreach (var value in d.GetProperty("phases").EnumerateArray())
            {
                var phase = Enum.Parse<AbilityPhase>(value.GetString()!);
                phases.Add(phase.ToString(), compiled.TryGetAction(phase, out var rule) ? new
                {
                    move = rule.Incoming[Move].ToString(), skill = rule.Incoming[Skill].ToString(),
                    independent = rule.Incoming[Independent].ToString(), existing = rule.ExistingMovement.ToString(),
                    globalMove = rules.Action(AbilityType.Skill, phase).Incoming[Move].ToString()
                } : null);
            }
            return new { valid = AbilityConfigLoader.Validate(skill) == null, tags = skill.Tags ?? Array.Empty<string>(),
                globalMove = rules.Intent(BattleIntentKind.Skill)[Move].ToString(), move = compiled.Intent[Move].ToString(),
                attack = compiled.Intent[BasicAttack].ToString(), phases };
        }
        var operation = d.EnumValue<BattleOperation>("operation");
        var tags = d.TryGetProperty("tags", out var array)
            ? BattleTagContainer.Parse(array.EnumerateArray().Select(t => t.GetString()!).ToArray(), BattleTags.Ability)
            : default;
        bool blocked = d.Flag("blocked") || d.TryGetProperty("statuses", out var statuses) && statuses.EnumerateArray()
            .Select(s => BattleCase.ParseControlTag(s.GetString()))
            .Any(tag => rules.StatusRules.Single(row => row.Tag == tag.Name).Blocks(operation, tags));
        if (d.Text("action") == "blocks")
        {
            return blocked;
        }
        if (d.Text("action") != "resolve")
        {
            throw new InvalidDataException($"Unknown rule action {d}.");
        }
        var pending = rules.Intent(d.EnumValue<BattleIntentKind>("pending"));
        if (d.TryGetProperty("attackOverride", out _))
        {
            pending = new(pending[Move], d.EnumValue<BattleIntentConflict>("attackOverride"), pending[Skill], pending[Independent]);
        }
        var result = BattleCommandArbiter.Resolve(operation, pending, d.TryGetProperty("active", out _)
            ? rules.Action(d.EnumValue<AbilityType>("active"), d.EnumValue<AbilityPhase>("phase")) : null,
            blocked, out var intent, out var action, d.Flag("same"));
        return new { result = result.ToString(), intent = intent.ToString(), action = action.ToString() };
    }
}
