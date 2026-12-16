using System;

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

        public BattleSeat(int seatId, Guid avatarId, int heroId)
        {
            SeatId = seatId;
            AvatarId = avatarId;
            HeroId = heroId;
        }
    }
}
