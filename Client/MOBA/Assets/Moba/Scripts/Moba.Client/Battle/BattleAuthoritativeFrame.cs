using Moba.Battle;

namespace Moba.Client
{
    /// <summary>由状态同步独占写入的历史槽位。帧头和十个席位在同一次提交中更新。</summary>
    internal sealed class BattleAuthoritativeFrame
    {
        private readonly BattleHeroState[] _heroes = new BattleHeroState[BattleSeat.Capacity];

        internal AuthoritativeFrameInfo Info { get; private set; }

        internal void Capture(BattleInstance battle, BattleFrameSnapshot snapshot, uint acknowledged,
            BattleAuthoritativeFrame previous)
        {
            var entities = battle.GetSystem<BattleEntitySystem>().Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                var hero = (BattleHero)entities[i];
                int slot = hero.Seat.SeatId - 1;
                _heroes[slot] = new BattleHeroState(hero, previous == null ? default : previous._heroes[slot]);
            }
            Info = new AuthoritativeFrameInfo(snapshot.ServerFrameID, snapshot.ServerTimeUs, acknowledged, _heroes);
        }
    }
}
