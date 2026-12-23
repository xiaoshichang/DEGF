using System;
using System.Collections.Generic;
using System.Linq;

namespace Moba.Battle
{
    /// <summary>开局时冻结的席位。1～5 属于蓝队，6～10 属于红队，AI 不创建局外 Avatar。</summary>
    public readonly struct BattleSeat
    {
        public const int TeamSize = 5;
        public const int Capacity = TeamSize * 2;
        public int SeatId { get; }
        public int TeamId => SeatId <= TeamSize ? 1 : 2;
        public Guid AvatarId { get; }
        public int HeroId { get; }
        public bool IsAI => AvatarId == Guid.Empty;

        public static BattleSeat Fill(int seatId, IReadOnlyDictionary<int, HeroDefinition> heroes) =>
            new(seatId, Guid.Empty, heroes.Keys.ElementAt((seatId - 1) % heroes.Count));

        public BattleSeat(int seatId, Guid avatarId, int heroId)
        {
            SeatId = seatId;
            AvatarId = avatarId;
            HeroId = heroId;
        }
    }
}
