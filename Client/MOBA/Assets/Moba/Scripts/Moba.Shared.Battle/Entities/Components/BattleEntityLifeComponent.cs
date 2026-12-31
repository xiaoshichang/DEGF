using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleLifeState : byte { Alive, PendingDeath, Dead, Reviving }

    public readonly struct BattleDeathRecord
    {
        public readonly BattleEffectContext Context;
        public readonly FixedPoint Time;
        public readonly BattleDamageResult Damage;

        internal BattleDeathRecord(BattleEffectContext context, FixedPoint time, BattleDamageResult damage)
        {
            Context = context;
            Time = time;
            Damage = damage;
        }
    }

    /// <summary>生命阶段决定能否接受操作和结算。只同步帧末阶段和复活时刻。</summary>
    public sealed partial class BattleEntityLifeComponent : BattleEntityComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync)]
        public BattleLifeState State { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public FixedPoint RespawnTime { get; private set; }

        internal FixedPoint ReviveHealthRatio { get; private set; }
        public bool IsAlive => State == BattleLifeState.Alive;
        public BattleDamageResult LastDamage { get; internal set; }
        public BattleHealResult LastHeal { get; internal set; }
        private BattleEffectContext _lethalSource;
        internal BattleEntityId PendingKiller => _lethalSource.Instigator;
        private BattleDamageResult _lethalDamage;
        public BattleDeathRecord? LastDeath { get; private set; }

        // 临时防御按来源独立存在。空过滤条件匹配任意伤害，多个条件按任一命中。
        internal readonly List<(BattleEffectContext Source, BattleTag State, BattleTagContainer Filter, FixedPoint End)> Defenses = new();

        public void AddDefense(BattleEffectContext source, BattleTag state, BattleTagContainer filter, FixedPoint end)
        {
            if (!IsAlive || Owner.SimulationMode != BattleEntitySimulationMode.Authority || end <= Owner.Battle.Time ||
                (state != BattleTags.State_DamageImmune && state != BattleTags.State_Block))
            {
                throw new InvalidOperationException("Invalid damage defense.");
            }
            for (int i = 0; i < filter.Count; i++)
            {
                if (!filter[i].Matches(BattleTags.Damage))
                {
                    throw new ArgumentException("Expected damage filter.");
                }
            }
            Defenses.Add((source, state, filter, end));
        }

        internal void Expire(FixedPoint now)
        {
            for (int i = Defenses.Count - 1; i >= 0; i--)
            {
                if (Defenses[i].End <= now)
                {
                    Defenses.RemoveAt(i);
                }
            }
        }

        internal BattleDamageOutcome Defend(BattleTagContainer tags)
        {
            int block = -1;
            for (int i = 0; i < Defenses.Count; i++)
            {
                var defense = Defenses[i];
                if (!defense.Filter.IsEmpty && !tags.HasAny(defense.Filter))
                {
                    continue;
                }
                if (defense.State == BattleTags.State_DamageImmune)
                {
                    return BattleDamageOutcome.Immune;
                }
                if (block < 0)
                {
                    block = i;
                }
            }
            if (block < 0)
            {
                return BattleDamageOutcome.Applied;
            }
            Owner.Battle.Events.EnsureCapacity(1);
            Defenses.RemoveAt(block);
            return BattleDamageOutcome.Blocked;
        }

        internal void MarkLethal(BattleEffectContext context, BattleDamageResult damage)
        {
            var revival = Owner is BattleHero hero ? Owner.Battle.GetSystem<BattleAreaSystem>().ConsumeRevival(hero) : null;
            if (revival != null)
            {
                State = BattleLifeState.Reviving;
                RespawnTime = Owner.Battle.Time + revival.ReviveDelay;
                ReviveHealthRatio = revival.ReviveHealthRatio;
                Defenses.Clear();
            }
            else
            {
                Owner.Battle.Events.ReserveDeath();
                State = BattleLifeState.PendingDeath;
                _lethalSource = context;
                _lethalDamage = damage;
            }
            Owner.Battle.GetSystem<BattleSettlementSystem>().MarkLethal((BattleUnit)Owner);
        }

        internal void ConfirmDeath(FixedPoint now, FixedPoint respawnTime)
        {
            LastDeath = new BattleDeathRecord(_lethalSource, now, _lethalDamage);
            _lethalDamage = null;
            State = BattleLifeState.Dead;
            RespawnTime = respawnTime;
            Defenses.Clear();
            Owner.Battle.Events.ConfirmDeath(new BattleEvent(BattleEventType.Death, Owner.Id, 0, LastDeath.Value.Context.Instigator));
        }

        internal void Retire() => State = BattleLifeState.Dead;

        internal void Revive()
        {
            State = BattleLifeState.Alive;
            RespawnTime = 0;
            ReviveHealthRatio = 0;
        }
    }
}
