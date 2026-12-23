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

        internal BattleAbilityIntent(uint sequence, in BattleCommand command, BattleTarget resolved)
        {
            CommandSeq = sequence;
            Type = command.Type;
            Slot = command.Slot;
            Target = command.Target.Kind == BattleTargetKind.Point ? command.Target : resolved;
            BeginCommandSeq = command.Type == BattleCommandType.BeginAbility ? sequence : command.BeginCommandSeq;
        }
    }

    /// <summary>每个单位最多保留一个移动意图和一个能力意图。只同步预测需要的手动方向。</summary>
    public sealed partial class BattleIntentComponent : BattleComponent
    {
        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionX { get; private set; }

        [BattleProperty(BattlePropertyFlag.Sync)]
        internal sbyte DirectionY { get; private set; }

        public BattleMoveIntent MoveIntent => new(DirectionX, DirectionY);
        public BattleAbilityIntent? AbilityIntent { get; internal set; }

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
