using FixedNumerics;

namespace Moba.Battle
{
    public enum BattleTargetKind : byte { None, Direction, Point, Entity, EntityPair }

    /// <summary>操作提交的目标参数。阵营和距离约束由槽位定义提供。</summary>
    public readonly struct BattleTarget
    {
        public BattleTargetKind Kind { get; }
        public FixedVector2 Vector { get; }
        public BattleEntityId EntityId { get; }
        public BattleEntityId SecondEntityId { get; }

        private BattleTarget(BattleTargetKind kind, FixedVector2 vector = default,
            BattleEntityId first = default, BattleEntityId second = default)
        {
            Kind = kind;
            Vector = vector;
            EntityId = first;
            SecondEntityId = second;
        }

        public static BattleTarget None => default;
        public static BattleTarget FromDirection(FixedVector2 direction) => new(BattleTargetKind.Direction, direction);
        public static BattleTarget FromPoint(FixedVector2 point) => new(BattleTargetKind.Point, point);
        public static BattleTarget FromEntity(BattleEntityId id) => new(BattleTargetKind.Entity, first: id);
        public static BattleTarget FromEntityPair(BattleEntityId first, BattleEntityId second) =>
            new(BattleTargetKind.EntityPair, first: first, second: second);

        // 与向量的万分位 Int32 编码保持一致。这里只检查数据形状，不查找目标实体。
        internal bool IsValid => Kind switch
        {
            BattleTargetKind.None => true,
            BattleTargetKind.Direction => Vector != FixedVector2.Zero
                && Vector.X.Raw is >= int.MinValue and <= int.MaxValue
                && Vector.Y.Raw is >= int.MinValue and <= int.MaxValue,
            BattleTargetKind.Point => BattleMovementCodec.InMap(Vector),
            BattleTargetKind.Entity => EntityId.IsValid,
            BattleTargetKind.EntityPair => EntityId.IsValid && SecondEntityId.IsValid && EntityId != SecondEntityId,
            _ => false
        };
    }
}
