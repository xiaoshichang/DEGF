using System;

namespace Moba.Battle
{
    public enum BattleChangeKind : byte
    {
        Damage, Heal, SpendMana, RestoreMana, Add, Update, Remove,
        ApplyDamage, ApplyHeal, AddShield, RemoveShield, AddDefense, Kill, Respawn,
        ActivateStatus, DeactivateStatus
    }

    /// <summary>外部直接作用于权威英雄的修改。录像的编号仅在该局和该单位内有效，不接受网络输入。</summary>
    public readonly struct BattleChange
    {
        public BattleChangeKind Kind { get; }
        public int Amount { get; }
        public BattleAttributeModifier Modifier { get; }
        public ulong Handle { get; }

        internal BattleCombatInput Combat { get; }

        internal BattleChange(BattleChangeKind kind, BattleCase.Operation op) : this(kind)
        {
            Combat = new BattleCombatInput(kind, op);
        }

        public BattleChange(BattleChangeKind kind, int amount = 0, BattleAttributeModifier modifier = default, ulong handle = 0)
        {
            Combat = null;
            Kind = kind;
            Amount = amount;
            Modifier = modifier;
            Handle = handle;
        }

        public BattleModifierHandle Apply(BattleHero hero, BattleModifierHandle source = default)
        {
            if (Combat != null)
            {
                // 状态开关在输入仲裁前生效，伤害等请求仍在步末结算。
                if (Combat.Status.HasValue)
                {
                    hero.Abilities.SetStatusActive(Combat.Status.Value, Kind == BattleChangeKind.ActivateStatus);
                }
                else
                {
                    hero.Battle.GetSystem<BattleSettlementSystem>().Enqueue(hero, Combat);
                }
                hero.Battle.Recorder?.Change(hero.Id, this);
                return default;
            }
            BattleModifierHandle added = default;
            var resources = hero.Resources;
            switch (Kind)
            {
                case BattleChangeKind.Damage: resources.LoseHealth(Amount); break;
                case BattleChangeKind.Heal: resources.Heal(Amount); break;
                case BattleChangeKind.SpendMana:
                    if (!resources.TrySpendMana(Amount))
                    {
                        throw new InvalidOperationException("Insufficient mana.");
                    }
                    break;
                case BattleChangeKind.RestoreMana: resources.RestoreMana(Amount); break;
                case BattleChangeKind.Add: added = hero.Attributes.AddModifiers(Modifier); break;
                case BattleChangeKind.Update: hero.Attributes.UpdateModifiers(source, Modifier); break;
                case BattleChangeKind.Remove: hero.Attributes.RemoveModifiers(source); break;
                default: throw new ArgumentOutOfRangeException(nameof(Kind));
            }
            hero.Battle.Recorder?.Change(hero.Id, new BattleChange(Kind, Amount, Modifier, added.IsValid ? added.Value : source.Value));
            return added;
        }
    }
}
