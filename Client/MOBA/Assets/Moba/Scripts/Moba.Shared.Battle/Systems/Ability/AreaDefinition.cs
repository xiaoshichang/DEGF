using FixedNumerics;

namespace Moba.Battle
{
    public sealed class AreaDefinition
    {
        public readonly int Id;
        public readonly FixedPoint Radius;
        public readonly FixedPoint Duration;

        public AreaDefinition(int id, FixedPoint radius, FixedPoint duration)
        {
            Id = id;
            Radius = radius;
            Duration = duration;
        }
    }
}
