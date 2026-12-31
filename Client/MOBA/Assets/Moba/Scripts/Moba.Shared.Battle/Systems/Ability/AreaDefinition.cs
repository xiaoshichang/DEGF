using FixedNumerics;

namespace Moba.Battle
{
    public sealed class AreaDefinition
    {
        public const int MaxPerUnit = 8;
        public readonly int Id;
        public readonly FixedPoint Radius;
        public readonly FixedPoint Duration;

        public readonly FixedPoint ActivationDelay;
        public readonly bool DestroyOnEnter;
        public readonly int MaxCount;
        public readonly FixedPoint ReviveDelay;
        public readonly FixedPoint ReviveHealthRatio;

        public AreaDefinition(int id, FixedPoint radius, FixedPoint duration, FixedPoint activationDelay, bool destroyOnEnter, int maxCount,
            FixedPoint reviveDelay = default, FixedPoint reviveHealthRatio = default)
        {
            Id = id;
            Radius = radius;
            Duration = duration;
            ActivationDelay = activationDelay;
            DestroyOnEnter = destroyOnEnter;
            MaxCount = maxCount;
            ReviveDelay = reviveDelay;
            ReviveHealthRatio = reviveHealthRatio;
        }
    }
}
