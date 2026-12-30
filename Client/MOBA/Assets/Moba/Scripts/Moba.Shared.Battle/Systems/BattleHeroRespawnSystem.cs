using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>权威步开始时先处理到期与复活，再恢复法力和消费指令。</summary>
    internal sealed class BattleHeroRespawnSystem : BattleSystem
    {
        public override void FixedTick(in FixedFrameContext context)
        {
            var now = Battle.Time;
            foreach (var entity in Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleUnit unit)
                {
                    continue;
                }
                unit.Shield.Expire(now);
                unit.Life.Expire(now);
                if (unit is BattleHero hero && hero.Life.State == BattleLifeState.Dead && now >= hero.Life.RespawnTime)
                {
                    Respawn(hero);
                }
            }
        }

        internal static void Respawn(BattleHero hero)
        {
            var battle = hero.Battle;
            var spawn = battle.GetSystem<BattleInitDataSystem>().Heroes[hero.Seat.SeatId - 1];
            battle.Events.Add(new BattleEvent(BattleEventType.Respawn, hero.Id, 0));
            hero.Transform.SetPosition(spawn.SpawnPosition);
            hero.Transform.Direction = spawn.SpawnDirection;
            hero.Movement.LastChaseFailure = BattleChaseFailure.None;
            hero.Life.Revive();
            hero.Collision.SetEnabled(true);
            hero.Resources.Refill();
        }
    }
}
