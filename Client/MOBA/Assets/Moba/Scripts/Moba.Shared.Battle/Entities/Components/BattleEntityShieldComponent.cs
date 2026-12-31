using System;
using System.Collections.Generic;
using FixedNumerics;

namespace Moba.Battle
{
    public readonly struct BattleShield
    {
        public readonly ulong Handle;
        public readonly BattleEffectContext Context;
        public readonly BattleShieldType Type;
        public readonly int Remaining;
        public readonly FixedPoint ExpireTime;

        internal BattleShield(ulong handle, BattleEffectContext context, BattleShieldType type, int amount, FixedPoint expireTime)
        {
            Handle = handle;
            Context = context;
            Type = type;
            Remaining = amount;
            ExpireTime = expireTime;
        }
    }

    /// <summary>明细按类型盾优先、到期秒、加入次序排列。句柄只在当前单位内有效。</summary>
    public sealed partial class BattleEntityShieldComponent : BattleEntityComponent
    {
        private readonly List<BattleShield> _shields = new();
        internal void RestoreSummon(int physical, int magical, int universal) =>
            (Physical, Magical, Universal) = (physical, magical, universal);

        internal ulong LastHandle { get; private set; }
        public IReadOnlyList<BattleShield> Shields => _shields;

        [BattleProperty(BattlePropertyFlag.Sync)]
        public int Physical { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public int Magical { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public int Universal { get; private set; }

        internal int Total(BattleShieldType type) => type switch
        {
            BattleShieldType.Physical => Physical,
            BattleShieldType.Magical => Magical,
            _ => Universal
        };

        // 同一施法者的同一技能只保留最新的同类盾。独立的调试加盾仍可叠加。
        internal ulong Replace(BattleEffectContext context, BattleShieldType type, int amount, FixedPoint expireTime)
        {
            int index = _shields.FindIndex(s => s.Context.Instigator == context.Instigator &&
                s.Context.AbilityId == context.AbilityId && s.Type == type);
            if (index >= 0) RemoveAt(index);
            return amount > 0 ? Add(context, type, amount, expireTime) : 0;
        }

        public ulong Add(BattleEffectContext context, BattleShieldType type, int amount, FixedPoint expireTime)
        {
            if (Owner.SimulationMode != BattleEntitySimulationMode.Authority || !Owner.GetComponent<BattleEntityLifeComponent>().IsAlive)
            {
                throw new InvalidOperationException("Shields require a living authority.");
            }
            if (amount <= 0 || expireTime <= Owner.Battle.Time || type > BattleShieldType.Universal)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }
            int index = 0;
            while (index < _shields.Count)
            {
                var next = _shields[index];
                bool universal = type == BattleShieldType.Universal;
                bool nextUniversal = next.Type == BattleShieldType.Universal;
                if (universal == nextUniversal ? expireTime < next.ExpireTime : nextUniversal)
                {
                    break;
                }
                index++;
            }
            Adjust(type, amount);
            _shields.Insert(index, new BattleShield(checked(++LastHandle), context, type, amount, expireTime));
            return LastHandle;
        }

        public bool Remove(ulong handle)
        {
            int index = _shields.FindIndex(s => s.Handle == handle);
            if (index < 0)
            {
                return false;
            }
            RemoveAt(index);
            return true;
        }

        internal void Expire(FixedPoint now)
        {
            for (int i = _shields.Count - 1; i >= 0; i--)
            {
                if (_shields[i].ExpireTime <= now)
                {
                    RemoveAt(i);
                }
            }
        }

        internal void Clear()
        {
            _shields.Clear();
            Physical = Magical = Universal = 0;
        }

        private void RemoveAt(int index)
        {
            var shield = _shields[index];
            Adjust(shield.Type, -shield.Remaining);
            _shields.RemoveAt(index);
        }

        private void Adjust(BattleShieldType type, int delta)
        {
            checked
            {
                switch (type)
                {
                    case BattleShieldType.Physical: Physical += delta; break;
                    case BattleShieldType.Magical: Magical += delta; break;
                    case BattleShieldType.Universal: Universal += delta; break;
                }
            }
        }

        internal void Absorb(BattleDamageResult result)
        {
            int remaining = result.MitigatedDamage;
            long available = (long)Universal + (result.Request.Type switch
            {
                BattleDamageType.Physical => Physical,
                BattleDamageType.Magical => Magical,
                _ => 0
            });
            int absorbed = (int)Math.Min(remaining, available);
            int through = remaining - absorbed;
            Owner.Battle.Events.EnsureCapacity((absorbed > 0 ? 1 : 0) + (through > 0 ? 1 : 0) + (through >= result.HealthBefore ? 1 : 0));
            if (absorbed == 0)
            {
                return;
            }

            var entries = new List<BattleShieldAbsorption>();
            for (int i = 0; i < _shields.Count && remaining > 0; i++)
            {
                var shield = _shields[i];
                if (shield.Type == BattleShieldType.Physical && result.Request.Type != BattleDamageType.Physical ||
                    shield.Type == BattleShieldType.Magical && result.Request.Type != BattleDamageType.Magical)
                {
                    continue;
                }

                int taken = Math.Min(remaining, shield.Remaining);
                entries.Add(new BattleShieldAbsorption(shield, taken));
                remaining -= taken;
                if (shield.Remaining == taken)
                {
                    RemoveAt(i--);
                }
                else
                {
                    Adjust(shield.Type, -taken);
                    _shields[i] = new BattleShield(shield.Handle, shield.Context, shield.Type, shield.Remaining - taken, shield.ExpireTime);
                }
            }
            result.Absorptions = entries;
            result.ShieldAbsorbed = absorbed;
            Owner.Battle.Events.Add(new BattleEvent(BattleEventType.ShieldAbsorbed, Owner.Id, absorbed, result.Request.Context.Instigator));
        }
    }
}
