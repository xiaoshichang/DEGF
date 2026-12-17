using System;
using FixedNumerics;
using Moba.Battle;

namespace Moba.Client
{
    /// <summary>一个席位的权威帧末状态。只保存逻辑数据，路径相同的相邻帧共享只读副本。</summary>
    public readonly struct BattleHeroState
    {
        private readonly FixedVector2[] _path;

        public FixedVector2 Position { get; }
        public FixedVector2 Direction { get; }
        public FixedPoint CollisionRadius { get; }
        public ReadOnlySpan<FixedVector2> RemainingPath => _path;
        public bool IsMoving => !RemainingPath.IsEmpty;

        internal BattleHeroState(BattleHero hero, in BattleHeroState previous)
        {
            Position = hero.Transform.Position;
            Direction = hero.Transform.Direction;
            CollisionRadius = hero.Collision.Radius;
            var path = hero.Movement.RemainingPath;
            _path = path.IsEmpty ? Array.Empty<FixedVector2>()
                : path.SequenceEqual(previous.RemainingPath) ? previous._path : path.ToArray();
        }
    }
}
