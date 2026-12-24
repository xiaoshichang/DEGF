using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>独立的追踪弹，出手后只读取原目标的位置与可选中性。</summary>
    public sealed class BattleProjectile
    {
        public uint Id { get; }
        public BattleDamageRequest Hit { get; }
        public FixedVector2 Position { get; private set; }
        public FixedPoint Speed { get; }
        internal FixedPoint Remainder { get; private set; }

        internal BattleProjectile(uint id, FixedVector2 origin, FixedPoint speed, in BattleDamageRequest hit)
        {
            Id = id;
            Position = origin;
            Speed = speed;
            Hit = hit;
        }

        internal bool Advance(FixedVector2 destination)
        {
            // 复用移动的定点积分方式。极低速度斜向投影为零时，保留本步预算。
            var total = Speed + Remainder;
            var distance = total / BattleInstance.FrameRate;
            var next = FixedVector2.MoveTowards(Position, destination, distance);
            Remainder = next == Position ? total : total - distance * BattleInstance.FrameRate;
            Position = next;
            return next == destination;
        }
    }

    /// <summary>权威端在常规移动后、结算前按发射顺序推进。追踪弹不参与地形和单位碰撞。</summary>
    public sealed class BattleProjectileSystem : BattleSystem
    {
        private readonly List<BattleProjectile> _active = new();
        private BattleEntitySystem _entities;

        public IReadOnlyList<BattleProjectile> Active => _active;
        internal uint LastId { get; private set; }

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();

        internal void Launch(FixedVector2 origin, FixedPoint speed, in BattleDamageRequest hit) =>
            _active.Add(new BattleProjectile(checked(++LastId), origin, speed, hit));

        // 死亡在弹道更新之后确认，当步清理，防止复活后旧弹继续飞向相同实体。
        internal void InvalidateTarget(BattleEntityId id) => _active.RemoveAll(p => p.Hit.Target == id);

        public override void FixedTick(in FixedFrameContext context)
        {
            if (_active.Count == 0) return;
            var now = Battle.Time;
            int keep = 0;
            for (int i = 0; i < _active.Count; ++i)
            {
                var projectile = _active[i];
                if (!_entities.TryGetEntity(projectile.Hit.Target, out var entity) || entity is not BattleHero target ||
                    !BattleTargetRules.IsSelectable(target)) continue;

                // 发射步保持在出手点，下一步起追踪目标移动后的中心。
                if (projectile.Hit.Context.CommitTime < now && projectile.Advance(target.Transform.Position))
                    Battle.GetSystem<BattleSettlementSystem>().Enqueue(projectile.Hit);
                else
                    _active[keep++] = projectile;
            }
            _active.RemoveRange(keep, _active.Count - keep);
        }

        protected override void OnUnInit()
        {
            _active.Clear();
            _entities = null;
        }
    }
}
