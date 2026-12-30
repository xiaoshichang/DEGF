using System.Collections.Generic;
using System.Linq;
using Moba.Battle;

namespace Moba.Share.Data
{
    public sealed class SkillObjectDefinitions
    {
        public IReadOnlyDictionary<int, ProjectileDefinition> Projectiles { get; }
        public IReadOnlyDictionary<int, AreaDefinition> Areas { get; }

        public SkillObjectDefinitions(IEnumerable<ProjectileConfig> projectiles, IEnumerable<AreaConfig> areas)
        {
            Projectiles = projectiles.ToDictionary(p => p.Id, p => p.Compile());
            Areas = areas.ToDictionary(a => a.Id, a => a.Compile());
        }

        public static SkillObjectDefinitions Load(string root) =>
            new(ProjectileConfigLoader.LoadAll(root).Values, AreaConfigLoader.LoadAll(root).Values);
    }
}
