using System;
using System.Collections.Generic;

namespace Moba.Battle
{
    /// <summary>保留本局第 0 帧的只读开局条件，供系统和驱动查询。</summary>
    public sealed class BattleInitDataSystem : BattleSystem
    {
        public BattleInitData Data { get; private set; }
        public Guid BattleId => Data.BattleId;
        public ulong RandomSeed => Data.RandomSeed;
        public long BattleStartTimeUs => Data.BattleStartTimeUs;
        public IReadOnlyList<HeroInitData> Heroes => Data.Heroes;

        internal BattleInitDataSystem(BattleInitData data)
        {
            Data = data;
        }

        protected override void OnUnInit()
        {
            Data = null;
        }
    }
}
