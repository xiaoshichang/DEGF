using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅 GM、场景与录像使用。校验后转成具备明确类型的权威请求，不进入客户端战斗指令。</summary>
    internal sealed class BattleCombatInput
    {
        internal readonly BattleChangeKind Kind;
        internal readonly BattleEntityId Target;
        internal readonly FixedPoint Amount, Duration;
        internal readonly int Penetration;
        internal readonly BattleShieldType ShieldType;
        internal readonly BattleDamageType DamageType;
        internal readonly BattleStatusKind? Status;
        internal readonly BattleTag Defense;
        internal readonly BattleTagContainer Tags;
        internal readonly ulong Handle;

        internal BattleCombatInput(BattleChangeKind kind, BattleCase.Operation op)
        {
            Kind = kind;
            bool damage = kind == BattleChangeKind.ApplyDamage;
            bool shield = kind == BattleChangeKind.AddShield;
            bool defense = kind == BattleChangeKind.AddDefense;
            bool timed = shield || defense;
            bool amount = damage || shield || kind == BattleChangeKind.ApplyHeal;
            bool status = kind is BattleChangeKind.ActivateStatus or BattleChangeKind.DeactivateStatus;
            bool invalidTarget = status ? op.Target != null :
                op.Target?.Resolve().Kind != BattleTargetKind.Entity || op.Target.Unit <= 0;
            if (invalidTarget || amount != op.Amount.HasValue || (damage || timed || status) != (op.Type != null) ||
                timed != op.Duration.HasValue || (!damage && op.Penetration.HasValue) ||
                (!damage && !defense && op.Tags != null) || (kind == BattleChangeKind.RemoveShield) != op.Handle.HasValue ||
                op.Stick != null || op.Slot != null || op.Begin.HasValue || op.Attribute != null || op.Modifier != null || op.Magnitude.HasValue)
            {
                throw new InvalidDataException($"Invalid arguments for {kind}.");
            }
            if (status)
            {
                Status = BattleCase.Parse<BattleStatusKind>(op.Type);
                return;
            }
            Target = new BattleEntityId((uint)op.Target.Unit.Value);
            Amount = (FixedPoint)(op.Amount ?? 0);
            Duration = (FixedPoint)(op.Duration ?? 0);
            Penetration = op.Penetration ?? 0;
            Handle = op.Handle ?? 0;
            if ((amount && (Amount <= 0 || Amount > int.MaxValue || op.Amount != Amount.ToDecimal())) ||
                (timed && (Duration <= 0 || op.Duration != Duration.ToDecimal() || Duration > int.MaxValue)) ||
                Penetration < 0 || op.Handle == 0 || (shield && Amount != Amount.ToInt()))
            {
                throw new InvalidDataException($"Invalid value for {kind}.");
            }
            Tags = BattleTagContainer.Parse(op.Tags, BattleTags.Damage);
            if (damage)
            {
                DamageType = BattleCase.Parse<BattleDamageType>(op.Type);
            }
            if (shield)
            {
                ShieldType = BattleCase.Parse<BattleShieldType>(op.Type);
            }
            if (defense)
            {
                Defense = BattleTagRegistry.Get(op.Type);
                if (Defense != BattleTags.State_Block && Defense != BattleTags.State_DamageImmune)
                {
                    throw new InvalidDataException("Unknown defense tag.");
                }
            }
        }

        internal void Write(BattleCase.Operation op)
        {
            if (Status.HasValue)
            {
                op.Type = Status.Value.ToString();
                return;
            }
            op.Target = new BattleCase.Target { Unit = checked((int)Target.Value) };
            if (Amount > 0)
            {
                op.Amount = Amount.ToDecimal();
            }
            if (Duration > 0)
            {
                op.Duration = Duration.ToDecimal();
            }
            if (Penetration > 0)
            {
                op.Penetration = Penetration;
            }
            if (Handle > 0)
            {
                op.Handle = Handle;
            }
            op.Type = Kind switch
            {
                BattleChangeKind.ApplyDamage => DamageType.ToString(),
                BattleChangeKind.AddShield => ShieldType.ToString(),
                BattleChangeKind.AddDefense => Defense.Name,
                _ => null
            };
            if (Tags.IsEmpty)
            {
                return;
            }
            op.Tags = new string[Tags.Count];
            for (int i = 0; i < Tags.Count; i++)
            {
                op.Tags[i] = Tags[i].Name;
            }
        }
    }
}
