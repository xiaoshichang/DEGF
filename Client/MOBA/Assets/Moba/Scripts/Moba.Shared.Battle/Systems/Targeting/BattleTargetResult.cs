namespace Moba.Battle
{
    public enum BattleTargetStatus { Invalid, Ready, RequiresChase }

    public enum BattleTargetFailure
    {
        None, InvalidTargetType, TargetNotFound, TargetDead, InvalidTeam, TargetNotVisible,
        TargetNotSelectable, DuplicateTarget, OutOfRange, InvalidPosition, InvalidDirection, NoCandidate
    }

    /// <summary>Ready 只表示目标条件满足。法力、冷却和施法权限由后续能力系统判定。</summary>
    public readonly struct BattleTargetResult
    {
        public BattleTargetStatus Status { get; }
        public BattleTargetFailure Failure { get; }
        public BattleTarget Target { get; }

        private BattleTargetResult(BattleTargetStatus status, BattleTargetFailure failure, BattleTarget target)
        {
            Status = status;
            Failure = failure;
            Target = target;
        }

        internal static BattleTargetResult Invalid(BattleTargetFailure failure) => new(BattleTargetStatus.Invalid, failure, default);
        internal static BattleTargetResult Ready(BattleTarget target) => new(BattleTargetStatus.Ready, BattleTargetFailure.None, target);
        internal static BattleTargetResult Chase(BattleTarget target) => new(BattleTargetStatus.RequiresChase, BattleTargetFailure.None, target);
    }
}
