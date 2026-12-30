using FixedNumerics;

namespace Moba.Battle
{
    public sealed class ProjectileDefinition
    {
        public readonly int Id;
        public readonly ProjectileType Type;
        public readonly FixedPoint Speed;
        public readonly FixedPoint Range;
        public readonly FixedPoint Width;
        public readonly FixedPoint BounceRadius;
        public readonly int Limit;

        public ProjectileDefinition(int id, ProjectileType type, FixedPoint speed, FixedPoint range, FixedPoint width, FixedPoint bounceRadius, int limit)
        {
            Id = id;
            Type = type;
            Speed = speed;
            Range = range;
            Width = width;
            BounceRadius = bounceRadius;
            Limit = limit;
        }
    }
}
