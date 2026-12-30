namespace Moba.Battle
{
    // 1、2 已废弃，保留现有移动报文的编号。
    public enum BattleCommandType : byte
    {
        MoveDirection = 3,
        CastAbility = 4,
        BeginAbility = 5,
        ReleaseAbility = 6,
        CancelAbility = 7
    }

    public enum BattleCommandResult
    {
        Accepted, InvalidCommand, InvalidExecutor, InvalidAbility, InvalidTarget, StaleOperation, ConflictRejected
    }

    /// <summary>单次业务请求。执行者取自主控绑定，调度帧和输入序号由调用方提供。</summary>
    public readonly struct BattleCommand
    {
        public BattleCommandType Type { get; }
        public BattleMoveIntent Movement { get; }
        public AbilitySlot Slot { get; }
        public BattleTarget Target { get; }
        public uint BeginCommandSeq { get; }
        public uint OverrideBuffInstanceId { get; }

        private BattleCommand(BattleCommandType type, AbilitySlot slot = default, BattleTarget target = default,
            uint beginCommandSeq = 0, BattleMoveIntent movement = default, uint overrideBuffInstanceId = 0)
        {
            Type = type;
            Slot = slot;
            Target = target;
            BeginCommandSeq = beginCommandSeq;
            Movement = movement;
            OverrideBuffInstanceId = overrideBuffInstanceId;
        }

        public static BattleCommand MoveDirection(sbyte x, sbyte y) =>
            new(BattleCommandType.MoveDirection, movement: new BattleMoveIntent(x, y));

        public static BattleCommand CastAbility(AbilitySlot slot, BattleTarget target = default, uint overrideBuffInstanceId = 0) =>
            new(BattleCommandType.CastAbility, slot, target, overrideBuffInstanceId: overrideBuffInstanceId);

        public static BattleCommand BeginAbility(AbilitySlot slot, BattleTarget target = default, uint overrideBuffInstanceId = 0) =>
            new(BattleCommandType.BeginAbility, slot, target, overrideBuffInstanceId: overrideBuffInstanceId);

        public static BattleCommand ReleaseAbility(AbilitySlot slot, uint beginCommandSeq, BattleTarget target = default) =>
            new(BattleCommandType.ReleaseAbility, slot, target, beginCommandSeq);

        public static BattleCommand CancelAbility(AbilitySlot slot, uint beginCommandSeq) =>
            new(BattleCommandType.CancelAbility, slot, beginCommandSeq: beginCommandSeq);

        internal BattleCommandResult Validate(uint sequence)
        {
            if (sequence == 0)
            {
                return BattleCommandResult.InvalidCommand;
            }
            if (Type == BattleCommandType.MoveDirection)
            {
                return Movement.IsValid ? BattleCommandResult.Accepted : BattleCommandResult.InvalidCommand;
            }
            if (Slot < AbilitySlot.BasicAttack || Slot > AbilitySlot.Skill3)
            {
                return BattleCommandResult.InvalidAbility;
            }
            if (!Target.IsValid)
            {
                return BattleCommandResult.InvalidTarget;
            }
            return Type switch
            {
                BattleCommandType.CastAbility or BattleCommandType.BeginAbility => BattleCommandResult.Accepted,
                BattleCommandType.ReleaseAbility or BattleCommandType.CancelAbility =>
                    BeginCommandSeq != 0 && BeginCommandSeq < sequence
                        ? BattleCommandResult.Accepted : BattleCommandResult.InvalidCommand,
                _ => BattleCommandResult.InvalidCommand
            };
        }
    }
}
