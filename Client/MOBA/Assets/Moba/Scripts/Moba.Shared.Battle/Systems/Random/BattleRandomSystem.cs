using ShareLibrary.Randomness;

namespace Moba.Battle
{
    /// <summary>每局一条逻辑随机流。表现层不得消费这条序列。</summary>
    public sealed class BattleRandomSystem : BattleSystem
    {
        private DeterministicRandom _random;

        protected override void OnInit()
        {
            _random = new DeterministicRandom(Battle.GetSystem<BattleInitDataSystem>().RandomSeed);
        }

        protected override void OnUnInit()
        {
            _random = null;
        }

        public int NextInt(int maxExclusive) => _random.NextInt(maxExclusive);
        public int NextInt(int minInclusive, int maxExclusive) => _random.NextInt(minInclusive, maxExclusive);
        public bool Chance(int numerator, int denominator) => _random.Chance(numerator, denominator);
        public RandomState CaptureState() => _random.CaptureState();
        public void RestoreState(RandomState state) => _random.RestoreState(state);
    }
}
