namespace Moba.Battle
{
    /// <summary>真人与 AI 共用同一种英雄。真人主控关系由双端驱动维护。</summary>
    public sealed class BattleHero : BattleUnit
    {
        public new HeroDefinition Definition => (HeroDefinition)base.Definition;
        public override BattleEntityType EntityType => BattleEntityType.Hero;

        [BattleProperty(BattlePropertyFlag.Initial)]
        public BattleSeat Seat { get; }

        public BattleHeroState CaptureState()
        {
            var state = new BattleHeroState();
            state.CaptureState(this);
            state.BindWorld(Id.Value, Battle.GetSystem<BattleWorldSnapshotSystem>().World);
            return state;
        }

        internal override void RestoreState(BattleFrameState frame)
        {
            ref readonly var state = ref frame.Heroes[Seat.SeatId - 1];
            state.Restore(this);
            Abilities.RestoreOverrides();
            Intent.RestoreAttack();
            Collision.SetRadius(state.CollisionRadius);
            Collision.SetEnabled(Life.IsAlive);
            Movement.RestoreControl(Intent.MoveIntent);
            Attributes.RestoreDerived(state.Attributes);
        }

        internal BattleHero(in HeroInitData hero)
            : base(hero.EntityId, hero.Seat.TeamId, hero.Definition, hero.SpawnPosition, hero.SpawnDirection)
        {
            Seat = hero.Seat;
        }
    }
}
