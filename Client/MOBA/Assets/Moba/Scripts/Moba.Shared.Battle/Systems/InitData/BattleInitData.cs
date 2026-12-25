using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>开局条件在两端构建时校验一次，后续系统只读。英雄按席位从 1 到 10 排列。</summary>
    public sealed class BattleInitData
    {
        public Guid BattleId { get; }
        public ulong RandomSeed { get; }
        /// <summary>第 0 帧的 Game 单调时间，单位为微秒。本地空局没有联机时间原点。</summary>
        public long BattleStartTimeUs { get; }
        public IReadOnlyList<HeroInitData> Heroes { get; }

        /// <summary>保留本地空局驱动入口，不参与联机编码。</summary>
        public BattleInitData(Guid battleId)
        {
            if (battleId == Guid.Empty)
            {
                throw new ArgumentException("A battle requires a non-empty ID.", nameof(battleId));
            }
            BattleId = battleId;
            Heroes = Array.Empty<HeroInitData>();
        }

        public BattleInitData(Guid battleId, ulong randomSeed, long battleStartTimeUs, HeroInitData[] heroes) : this(battleId)
        {
            if (battleStartTimeUs <= 0)
            {
                throw new InvalidDataException("A network battle requires a positive start time.");
            }
            if (heroes.Length != BattleSeat.Capacity)
            {
                throw new InvalidDataException("A match requires a full lineup.");
            }

            var players = new HashSet<Guid>();
            var entities = new HashSet<BattleEntityId>();
            for (int i = 0; i < heroes.Length; ++i)
            {
                var hero = heroes[i];
                var seat = hero.Seat;
                if (seat.SeatId != i + 1 || seat.HeroId <= 0 || (!seat.IsAI && !players.Add(seat.AvatarId))
                    || hero.Definition == null || hero.Definition.Id != seat.HeroId
                    || !hero.EntityId.IsValid || !entities.Add(hero.EntityId)
                    || hero.SpawnDirection == FixedVector2.Zero || hero.PathingRadius <= 0 || hero.PathingRadius >= 1 || !hero.Attributes.IsValidBase)
                {
                    throw new InvalidDataException($"Invalid hero at seat {i + 1}.");
                }
            }
            RandomSeed = randomSeed;
            BattleStartTimeUs = battleStartTimeUs;
            Heroes = Array.AsReadOnly((HeroInitData[])heroes.Clone());
        }
    }
}
