using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.Json;
using FixedNumerics;
using Moba.Share.Data;

namespace Moba.Battle.Simulation;

internal sealed partial class ContractRun
{
    private BuffGraph? _buff;

    private static T ReadGraph<T>(JsonElement input)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(input.GetProperty("graph").GetRawText()));
        return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(stream)!;
    }

    private static IEnumerable<BuffConfig> BuffDefinitions(JsonElement input)
    {
        if (input.TryGetProperty("buffDefinitions", out var definitions))
        {
            foreach (var definition in definitions.EnumerateArray())
            {
                yield return BuffConfigLoader.Deserialize(definition.GetRawText());
            }
        }
    }

    private static IEnumerable<ProjectileConfig> ProjectileDefinitions(JsonElement input)
    {
        if (input.TryGetProperty("projectileDefinitions", out var definitions))
        {
            foreach (var definition in definitions.EnumerateArray())
            {
                yield return ProjectileConfigLoader.Deserialize(definition.GetRawText());
            }
        }
    }

    private object? GraphOperation(JsonElement input, int seat)
    {
        switch (input.Text("action"))
        {
            case "start":
                // 通过正式配置装载流程替换单个技能，不改变其他场景共享的定义。
                var skill = SkillConfig(input.Int("id"));
                if (input.TryGetProperty("graph", out _))
                {
                    skill.Graph = ReadGraph<AbilityGraphConfig>(input);
                }
                if (input.TryGetProperty("passiveBuffId", out var passiveBuffId))
                {
                    skill.PassiveBuffId = passiveBuffId.GetInt32();
                }
                if (input.TryGetProperty("cooldown", out var cooldown))
                {
                    skill.CooldownSeconds = cooldown.GetDouble();
                }
                var folder = Directory.CreateTempSubdirectory("MobaGraph-");
                try
                {
                    foreach (var path in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
                    {
                        var destination = Path.Combine(folder.FullName, Path.GetRelativePath(Root, path));
                        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                        File.Copy(path, destination);
                    }
                    foreach (var buff in BuffDefinitions(input))
                    {
                        BuffConfigLoader.Save(buff, folder.FullName);
                    }
                    foreach (var projectile in ProjectileDefinitions(input))
                    {
                        ProjectileConfigLoader.Save(projectile, folder.FullName);
                    }
                    AbilityConfigLoader.Save(skill, folder.FullName);
                    run = Own(scenario.Start(new BattleAssets(folder.FullName)));
                }
                finally { folder.Delete(recursive: true); }
                return null;
            case "activeVariables":
                var variables = Battle.GetSystem<BattleBuffSystem>().Active.Single(b => b.Id == input.Int("id")).Context.Variables;
                return Enumerable.Range(0, variables.Count).Select(i =>
                    new { name = variables.Definition(i).Name, number = variables[i].Number.ToDecimal() }).ToArray();
            case "activeBuffs":
                return Battle.GetSystem<BattleBuffSystem>().Active.Select(b => new
                {
                    id = b.Id, owner = b.Context.Owner.Value, action = b.Context.OwnerAbility?.ActionSequence,
                    stacks = b.Context.StackCount, ticks = b.Ticks
                }).ToArray();
            case "resetBuffDuration": return Battle.GetSystem<BattleBuffSystem>().ResetDuration((uint)input.Int("id"));
            case "stackBuff": return Battle.GetSystem<BattleBuffSystem>().SetStacks((uint)input.Int("id"), input.Int("count"));
            case "removeBuff": return Battle.GetSystem<BattleBuffSystem>().Remove((uint)input.Int("id"), input.EnumValue<BuffRemoveReason>("reason"));
            case "damage":
                return Battle.GetSystem<BattleSettlementSystem>().DamageResults.Select(r => new
                {
                    target = r.Request.Target.Value, action = r.Request.Context.ActionSequence,
                    raw = r.Request.Amount.ToDecimal()
                }).ToArray();
            case "apply":
                var definition = BuffConfig.CompileAll(BuffDefinitions(input).ToDictionary(buff => buff.Id)).Values.Single();
                var caster = Hero(Battle, seat);
                var args = input.GetProperty("values").EnumerateArray().Select(v => new GraphValue((FixedPoint)v.GetDecimal())).ToArray();
                _buff = new BuffGraph(definition, caster, Hero(Battle, input.Int("owner")).Id,
                    new BattleEffectContext(caster.Id, Battle.Time, abilityId: input.Int("id")), args);
                Array.Clear(args);
                return _buff.Apply();
            case "reapply": return _buff!.Apply();
            case "stack": return _buff!.StackChanged(input.Int("count"));
            case "tick": return _buff!.Tick(input.Int("index"));
            case "remove": return _buff!.Remove(input.EnumValue<BuffRemoveReason>("reason"));
            case "locals":
                var locals = _buff!.Context.Variables;
                return Enumerable.Range(0, locals.Count).ToDictionary(i => locals.Definition(i).Name,
                    i => locals[i].Number.ToDecimal());
            default: throw new InvalidDataException($"Unknown graph operation {input}.");
        }
    }
}
