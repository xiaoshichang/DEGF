using System;
using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleResourceChangeReason
    {
        HealthLost,
        Healing,
        MaxHealthReduced,
        ManaSpent,
        ManaRestored
    }

    /// <summary>负责生命、法力的业务结算和变化原因。所有数值均来自属性组件。</summary>
    public sealed class BattleEntityResourceComponent : BattleEntityComponent
    {
        private BattleEntityAttributeComponent _attributes;
        public int CurrentHealth => _attributes.Health.CurrentValue;
        public int CurrentMana => _attributes.Mana.CurrentValue;
        public int MissingHealth => _attributes.MaxHealth.CurrentValue - CurrentHealth;
        public int MissingMana => _attributes.MaxMana.CurrentValue - CurrentMana;
        public event Action<int, int, BattleResourceChangeReason> HealthChanged;
        public event Action<int, int, BattleResourceChangeReason> ManaChanged;

        /// <summary>绑定已初始化的属性组件。</summary>
        protected override void OnInit() => _attributes = Owner.GetComponent<BattleEntityAttributeComponent>();

        internal void PublishChange(BattleAttributeData<int> attribute, int previous, BattleResourceChangeReason reason)
        {
            var changed = attribute == _attributes.Health ? HealthChanged : ManaChanged;
            changed?.Invoke(previous, attribute.CurrentValue, reason);
        }

        /// <summary>接收结算后的扣血量，返回实际扣血。</summary>
        public int LoseHealth(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }
            int lost = Math.Min(amount, CurrentHealth);
            _attributes.ApplyResourceChange(_attributes.Health, -lost, BattleResourceChangeReason.HealthLost, BattleEventType.HealthLost);
            return lost;
        }

        public (int Applied, int Overflow) Heal(FixedPoint amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }
            if (CurrentHealth == 0)
            {
                return (0, 0);
            }
            int adjusted = (amount * _attributes.HealingReceivedMultiplier.CurrentValue).ToInt();
            int applied = Math.Min(adjusted, MissingHealth);
            _attributes.ApplyResourceChange(_attributes.Health, applied, BattleResourceChangeReason.Healing, BattleEventType.Healed);
            return (applied, adjusted - applied);
        }

        public bool TrySpendMana(int amount)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }
            if (amount > CurrentMana)
            {
                return false;
            }
            _attributes.ApplyResourceChange(_attributes.Mana, -amount, BattleResourceChangeReason.ManaSpent, BattleEventType.ManaSpent);
            return true;
        }

        public int RestoreMana(int amount) => RestoreMana(amount, true);

        internal int RestoreMana(int amount, bool report)
        {
            if (amount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(amount));
            }
            int restored = Math.Min(amount, MissingMana);
            _attributes.ApplyResourceChange(_attributes.Mana, restored, BattleResourceChangeReason.ManaRestored,
                report ? BattleEventType.ManaRestored : null);
            return restored;
        }
    }
}
