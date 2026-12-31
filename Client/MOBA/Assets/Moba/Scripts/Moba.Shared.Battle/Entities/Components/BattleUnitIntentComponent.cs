namespace Moba.Battle
{
    /// <summary>原始摇杆采样。零方向表示回中。</summary>
    public readonly struct BattleMoveIntent
    {
        public sbyte DirectionX { get; }
        public sbyte DirectionY { get; }
        public bool IsZero => DirectionX == 0 && DirectionY == 0;
        internal bool IsValid => DirectionX != sbyte.MinValue && DirectionY != sbyte.MinValue;

        public BattleMoveIntent(sbyte x, sbyte y)
        {
            DirectionX = x;
            DirectionY = y;
        }
    }

    /// <summary>单位目标保存已锁定 ID，方向保存单位向量，地面目标保留原始请求点以便按当前位置重新限距。</summary>
    public readonly struct BattleAbilityIntent
    {
        public uint CommandSeq { get; }
        public BattleCommandType Type { get; }
        public AbilitySlot Slot { get; }
        public BattleTarget Target { get; }
        public uint BeginCommandSeq { get; }
        internal uint OverrideBuffInstanceId { get; }

        // 只在新普攻请求被接受时决定，转向、回中和同目标连点不改变它。
        public bool ConsumeOnRelease { get; }

        internal BattleAbilityIntent(uint sequence, in BattleCommand command, BattleTarget resolved, bool consumeOnRelease = false,
            uint releasedOverride = 0)
        {
            CommandSeq = sequence;
            ConsumeOnRelease = consumeOnRelease;
            Type = command.Type;
            Slot = command.Slot;
            // 蓄力松手已经按实际蓄力时长裁剪落点，必须锁定本次提交的位置。
            Target = command.Target.Kind == BattleTargetKind.Point && command.Type != BattleCommandType.ReleaseAbility
                ? command.Target : resolved;
            OverrideBuffInstanceId = command.Type == BattleCommandType.ReleaseAbility ? releasedOverride : command.OverrideBuffInstanceId;
            BeginCommandSeq = command.Type == BattleCommandType.BeginAbility ? sequence : command.BeginCommandSeq;
        }
    }

    /// <summary>每个单位最多保留一个移动意图和一个能力意图。同步手动方向、单位锁定、普攻策略和按住操作的起始序号。</summary>
    public sealed partial class BattleUnitIntentComponent : BattleEntityComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionX { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionY { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        public AbilitySlot LockedSlot { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal uint TargetId { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal uint SecondTargetId { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        public uint HeldCommandSeq { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal uint AttackCommandSeq { get; private set; }
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal bool ConsumeOnRelease { get; private set; }

        internal void RestoreAttack()
        {
            _abilityIntent = AttackCommandSeq == 0 ? null : new BattleAbilityIntent(AttackCommandSeq,
                BattleCommand.CastAbility(AbilitySlot.BasicAttack, LockedTarget), LockedTarget, ConsumeOnRelease);
        }

        public BattleMoveIntent MoveIntent => new(DirectionX, DirectionY);
        public BattleTarget LockedTarget => TargetId == 0 ? default : SecondTargetId == 0
            ? BattleTarget.FromEntity(new(TargetId)) : BattleTarget.FromEntityPair(new(TargetId), new(SecondTargetId));

        private BattleAbilityIntent? _abilityIntent;
        public BattleAbilityIntent? AbilityIntent
        {
            get => _abilityIntent;
            internal set
            {
                _abilityIntent = value;
                // 预测只处理移动。重放摇杆时不能清除最近一次快照还原的锁定。
                if (Owner.SimulationMode != BattleEntitySimulationMode.Authority)
                {
                    return;
                }
                var intent = value.GetValueOrDefault();
                var target = intent.Target;
                bool locksUnit = target.EntityId.IsValid && ((BattleUnit)Owner).Abilities[intent.Slot].Ability.TargetType != AbilityTargetType.Self;
                LockedSlot = locksUnit ? intent.Slot : default;
                TargetId = locksUnit ? target.EntityId.Value : 0;
                SecondTargetId = target.SecondEntityId.Value;
                AttackCommandSeq = value.HasValue && intent.Slot == AbilitySlot.BasicAttack ? intent.CommandSeq : 0;
                ConsumeOnRelease = intent.ConsumeOnRelease;
                HeldCommandSeq = intent.Type == BattleCommandType.BeginAbility ? intent.BeginCommandSeq : 0;
            }
        }

        internal void SetMove(in BattleMoveIntent move)
        {
            DirectionX = move.DirectionX;
            DirectionY = move.DirectionY;
        }

        internal void Clear()
        {
            SetMove(default);
            AbilityIntent = null;
        }

        protected override void OnUnInit() => Clear();
    }
}
