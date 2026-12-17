namespace Moba.Battle
{
    /// <summary>真人与 AI 共用同一种英雄。真人主控关系由双端驱动维护。</summary>
    public sealed class BattleHero : BattleEntity
    {
        public override BattleEntityType EntityType => BattleEntityType.Hero;

        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleSeat Seat { get; }

        public BattleTransformComponent Transform { get; }
        public BattleCollisionComponent Collision { get; }
        public BattleMovementComponent Movement { get; } = new();

        public BattleHeroState CaptureState() => new BattleHeroState(Transform.Position, Transform.Direction, Collision.Radius, Movement.State);

        internal override void RestoreState(BattleFrameState frame)
        {
            ref readonly var state = ref frame.Heroes[Seat.SeatId - 1];
            if (Transform.Position != state.Position)
            {
                // 复用位置变更通知，同步更新本局碰撞体。
                Transform.SetPosition(state.Position);
            }
            Transform.Direction = state.Direction;
            Movement.RestoreState(state.Movement);
        }

        internal BattleHero(in HeroInitData hero) : base(hero.EntityId)
        {
            Seat = hero.Seat;
            Transform = new BattleTransformComponent(hero.SpawnPosition, hero.SpawnDirection);
            Collision = new BattleCollisionComponent(hero.CollisionRadius);
        }

        /// <summary>先建立逻辑姿态，碰撞体才能在正确的出生点注册。</summary>
        protected override void OnInit()
        {
            AddComponent(Transform);
            AddComponent(Collision);
            AddComponent(Movement);
        }
    }
}
