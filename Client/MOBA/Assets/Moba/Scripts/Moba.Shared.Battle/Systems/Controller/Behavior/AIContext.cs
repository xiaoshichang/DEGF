using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅在本次决策中使用。行为可以查询意图、槽位和目标，无权直接修改单位或启动技能。</summary>
    public readonly struct AIContext
    {
        private readonly BattleUnit _unit;
        private readonly BattleTargetingSystem _targeting;

        internal AIContext(BattleUnit unit, ulong frameId)
        {
            _unit = unit;
            _targeting = unit.Battle.GetSystem<BattleTargetingSystem>();
            FrameID = frameId;
        }

        public ulong FrameID { get; }
        public FixedPoint Time => _unit.Battle.Time;
        public BattleEntityId SelfId => _unit.Id;
        public FixedVector2 Position => _unit.Transform.Position;
        public BattleAbilityIntent? Intent => _unit.Intent.AbilityIntent;
        public bool IsActing => _unit.Action.Current.ActionSequence != 0;
        public bool HasMoveIntent => !_unit.Intent.MoveIntent.IsZero;

        public bool TryGetRange(AbilitySlot slot, out FixedPoint range)
        {
            var spec = _unit.Abilities[slot];
            range = spec?.CastRange ?? default;
            return spec != null;
        }

        public bool IsBlockedByControl(AbilitySlot slot)
        {
            var spec = _unit.Abilities[slot];
            return spec != null && _unit.Controls.Restriction(_unit.Definition.ConflictRules.Operation(spec.Ability), spec.Ability.Tags).HasValue;
        }

        public bool TryFindEnemy(FixedPoint radius, out BattleEntityId id) =>
            _targeting.TryFindTarget(new BattleTargetQuery(SelfId, Position, radius, BattleTargetRelation.Enemy), out id);

        public bool IsValidTarget(AbilitySlot slot, in BattleTarget target) =>
            _unit.Abilities[slot] is AbilitySpec spec && _targeting.ValidateTarget(_unit, spec, target).Status != BattleTargetStatus.Invalid;

        public BattleCommand CastAbility(AbilitySlot slot, BattleTarget target) =>
            BattleCommand.CastAbility(slot, target, _unit.Abilities[slot].OverrideBuffInstanceId);
    }
}
