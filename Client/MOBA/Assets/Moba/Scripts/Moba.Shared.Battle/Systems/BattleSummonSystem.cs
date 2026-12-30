using System.Collections.Generic;
using FixedNumerics;
using FixedTick;

namespace Moba.Battle
{
    /// <summary>在结算后提交增删，避免在遍历单位、命中或 Buff 回调期间改动实体列表。</summary>
    public sealed class BattleSummonSystem : BattleSystem
    {
        public const int Capacity = BattleSeat.Capacity;
        private BattleEntitySystem _entities;
        private readonly List<BattleSummon> _units = new();
        private readonly List<BattleSummon> _pending = new();
        private readonly HashSet<BattleEntityId> _remove = new();

        protected override void OnInit() => _entities = Battle.GetSystem<BattleEntitySystem>();

        internal bool Spawn(BattleHero owner, SummonDefinition definition, BattleEntityAttributeValues initial,
            FixedVector2 point, AbilityNodeDefinition node)
        {
            // CastVector 已在目标校验阶段检查。图中计算的其他坐标在这里检查。
            if (node.Position != "CastVector" && !Battle.GetSystem<BattleNavigationSystem>().CanStand(point, definition.PathingRadius))
            {
                return false;
            }
            int count = 0;
            BattleSummon oldest = null;
            foreach (var unit in _units)
            {
                if (unit.OwnerId == owner.Id && unit.Definition.Id == definition.Id && !_remove.Contains(unit.Id))
                {
                    oldest ??= unit;
                    ++count;
                }
            }
            foreach (var unit in _pending)
            {
                if (unit.OwnerId == owner.Id && unit.Definition.Id == definition.Id)
                {
                    oldest ??= unit;
                    ++count;
                }
            }
            if (count >= node.MaxCount)
            {
                if (!_pending.Remove(oldest)) _remove.Add(oldest.Id);
            }
            else if (_units.Count - _remove.Count + _pending.Count >= Capacity)
            {
                return false;
            }
            _pending.Add(new BattleSummon(_entities.Ids.Allocate(), owner, definition, initial, point, owner.Transform.Direction,
                Battle.Time, Battle.Time + node.Duration, node.RemoveOnOwnerDeath));
            return true;
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            if (Battle.Events == null) return;
            foreach (var unit in _units)
            {
                if (Battle.Time >= unit.ExpireTime)
                {
                    Retire(unit);
                }
            }
        }

        private void Retire(BattleSummon unit)
        {
            _remove.Add(unit.Id);
            unit.Life.Retire();
            Battle.GetSystem<BattleBuffSystem>().RemoveOnDeath(unit.Id);
            Battle.GetSystem<BattleSettlementSystem>().ClearUnit(unit);
        }

        internal void OwnerDied(BattleEntityId id)
        {
            foreach (var unit in _units)
            {
                if (unit.OwnerId == id && unit.RemoveOnOwnerDeath && unit.Life.IsAlive && !_remove.Contains(unit.Id))
                {
                    Retire(unit);
                }
            }
        }

        internal void PrepareSettlement()
        {
            foreach (var unit in _units)
            {
                if (_remove.Contains(unit.Id) && unit.Life.IsAlive)
                {
                    Retire(unit);
                }
            }
        }

        internal void Commit()
        {
            for (int i = _units.Count - 1; i >= 0; --i)
            {
                var unit = _units[i];
                if (unit.Life.IsAlive && !_remove.Contains(unit.Id)) continue;
                Battle.GetSystem<BattleWorldSnapshotSystem>().Depart(unit);
                Battle.GetSystem<BattleAreaSystem>().ForgetMember(unit.Id);
                _entities.DestroyEntity(unit.Id);
                _units.RemoveAt(i);
            }
            _remove.Clear();
            foreach (var unit in _pending)
            {
                if (unit.RemoveOnOwnerDeath && !((BattleHero)_entities.GetEntity(unit.OwnerId)).Life.IsAlive) continue;
                _units.Add(unit);
                _entities.AddUnit(unit);
                var behavior = ((SummonDefinition)unit.Definition).Behavior;
                if (behavior != null)
                {
                    Battle.GetSystem<BattleControllerSystem>().Bind(unit.Id, new AIController(behavior.Create()));
                }
            }
            _pending.Clear();
        }

        internal void Publish(Dictionary<uint, BattleSummonState> summons)
        {
            summons.Clear();
            foreach (var unit in _units) summons.Add(unit.Id.Value, new BattleSummonState(unit));
        }

        protected override void OnUnInit()
        {
            _units.Clear();
            _pending.Clear();
            _remove.Clear();
            _entities = null;
        }

        internal void ApplyProxy(in BattleWorldState world)
        {
            for (int i = _units.Count - 1; i >= 0; --i)
            {
                if (world.TrySummon(_units[i].Id.Value, out _)) continue;
                _entities.DestroyEntity(_units[i].Id);
                _units.RemoveAt(i);
            }
            for (int i = 0; i < world.SummonCount; ++i)
            {
                var state = world.SummonAt(i);
                var id = new BattleEntityId(state.EntityId);
                if (_entities.TryGetEntity(id, out _)) continue;
                var owner = (BattleHero)_entities.GetEntity(new BattleEntityId(state.OwnerId));
                var definition = owner.Definition.Summons[state.DefinitionId];
                var unit = new BattleSummon(id, owner, definition, definition.Attributes, state.Position, state.Direction,
                    state.SpawnTime, state.ExpireTime, false);
                _entities.AddUnit(unit);
                _units.Add(unit);
            }
        }
    }
}
