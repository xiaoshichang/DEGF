using System;
using System.Collections.Generic;
using FixedTick;
using FixedNumerics;

namespace Moba.Battle
{
    /// <summary>仅权威模拟注册。在本步全部指令处理后、常规移动前推进主动作。</summary>
    public sealed class BattleAbilitySystem : BattleSystem
    {
        private BattleEntitySystem _entities;
        private AbilityInstanceHandler _handler;

        /// <summary>每次出手提交后通知一次，命中和伤害结果由结算系统交付。</summary>
        public event Action<BattleUnit, AbilityInstance> Released;

        protected override void OnInit()
        {
            _entities = Battle.GetSystem<BattleEntitySystem>();
            _handler = new AbilityInstanceHandler(Battle.GetSystem<BattleTargetingSystem>());
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            var now = Battle.Time;
            var entities = _entities.Entities;
            for (int i = 0; i < entities.Count; ++i)
            {
                if (entities[i] is not BattleUnit unit || !unit.Life.IsAlive)
                {
                    continue;
                }
                unit.Controls.UpdateBehavior();
                if (_handler.Advance(unit, now) is AbilityInstance released)
                {
                    Released?.Invoke(unit, released);
                }
            }
        }

        protected override void OnUnInit()
        {
            Released = null;
            _handler = null;
            _entities = null;
        }
    }

    public struct BattleAreaState
    {
        public uint Id;
        [BattleProperty] public uint SourceId;
        [BattleProperty] public int AreaDefId;
        [BattleProperty] internal byte SlotIndex;
        public AbilitySlot Slot { get => (AbilitySlot)SlotIndex; set => SlotIndex = (byte)value; }
        [BattleProperty] public int AbilityId;
        [BattleProperty] public FixedVector2 Center;
        // 点目标保留完整的发射向量，可由 Center - Direction 恢复起点。自身区域保留施法朝向。
        [BattleProperty] public FixedVector2 Direction;
        [BattleProperty] public FixedPoint Start;
        [BattleProperty] public FixedPoint End;
    }

    internal sealed class BattleArea
    {
        internal readonly BattleAreaState State;
        internal readonly AbilityContext Cast;
        private readonly CreateAreaNode _node;
        internal AreaDefinition Definition => _node.Data.Area;
        internal readonly List<BattleEntityId> Members = new();
        // 免控只拒绝本次施加。留在圈内时只重试被拒绝的绑定，不重复执行 OnEnter。
        internal readonly List<(BattleUnit Owner, BuffGraph Graph)> Pending = new();

        internal BattleArea(uint id, CreateAreaNode node, AbilityContext cast)
        {
            Cast = cast;
            _node = node;
            State = new BattleAreaState
            {
                Id = id, SourceId = cast.Caster.Id.Value,
                Direction = cast.Spec.Ability.TargetType == AbilityTargetType.Point
                    ? cast.Target.Vector - cast.Caster.Transform.Position : cast.Caster.Transform.Direction,
                AreaDefId = node.Data.Area.Id, Slot = cast.Spec.Slot, AbilityId = cast.Spec.AbilityId,
                Center = cast.Spec.Ability.TargetType == AbilityTargetType.Self ? cast.Caster.Transform.Position : cast.Target.Vector,
                Start = cast.Battle.Time, End = cast.Battle.Time + node.Data.Area.Duration
            };
        }

        internal bool Update(bool replaced = false)
        {
            var now = Cast.Battle.Time;
            bool expired = replaced || now >= State.End;
            if (!expired && now < State.Start + Definition.ActivationDelay) return true;
            Cast.Area = this;
            if (_node.OnEnter != null || _node.OnExit != null)
            {
                expired |= UpdateMembers(expired);
            }
            if (expired)
            {
                _node.OnDestroy?.Execute(Cast);
            }
            Cast.Area = null;
            return !expired;
        }

        private bool UpdateMembers(bool expired)
        {
            foreach (var entity in Cast.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleUnit unit)
                {
                    continue;
                }
                Cast.AreaTarget = unit.Id;
                bool inside = !expired && unit.Life.IsAlive &&
                    BattleTargetRules.IsWithinRange(State.Center, unit.Transform.Position, Definition.Radius) &&
                    (_node.Condition == null || _node.Condition.Execute(Cast));
                if (inside == Members.Contains(unit.Id))
                {
                    continue;
                }
                if (inside)
                {
                    if (Definition.DestroyOnEnter)
                    {
                        _node.OnEnter.Execute(Cast);
                        Cast.AreaTarget = default;
                        return true;
                    }
                    Members.Add(unit.Id);
                    _node.OnEnter?.Execute(Cast);
                }
                else
                {
                    Members.Remove(unit.Id);
                    Cast.Battle.GetSystem<BattleBuffSystem>().ExitArea(this, unit);
                    _node.OnExit?.Execute(Cast);
                }
            }
            Cast.AreaTarget = default;
            for (int i = Pending.Count - 1; i >= 0; --i)
            {
                var (owner, graph) = Pending[i];
                if (Members.Contains(owner.Id))
                {
                    if (graph.Definition.Control is BattleStatusKind control && owner.Controls.Rejects(control))
                    {
                        continue;
                    }
                    Cast.Battle.GetSystem<BattleSettlementSystem>().Enqueue(owner, graph);
                }
                Pending.RemoveAt(i);
            }
            return false;
        }
    }

    /// <summary>所有单位移动后，按本步提交顺序处理落点范围。仅权威模拟注册。</summary>
    internal sealed class BattleAreaSystem : BattleSystem
    {
        private readonly List<(CircleNode Node, AbilityContext Context)> _circles = new();

        internal const int Capacity = 48;
        internal const int MaxPerUnit = AreaDefinition.MaxPerUnit;
        internal readonly List<BattleArea> Active = new();
        internal uint LastId { get; private set; }

        internal bool Create(CreateAreaNode node, AbilityContext cast)
        {
            int count = 0, same = 0, oldest = -1;
            var definition = node.Data.Area;
            for (int i = 0; i < Active.Count; ++i)
            {
                var state = Active[i].State;
                if (state.SourceId != cast.Caster.Id.Value) continue;
                ++count;
                if (state.AreaDefId != definition.Id) continue;
                if (same == 0) oldest = i;
                ++same;
            }
            if (definition.MaxCount > 0 && same >= definition.MaxCount)
            {
                var replaced = Active[oldest];
                Active.RemoveAt(oldest);
                replaced.Update(replaced: true);
            }
            else if (Active.Count >= Capacity || count >= MaxPerUnit) return false;
            Active.Add(new BattleArea(checked(++LastId), node, cast));
            return true;
        }

        // 成员在移动后、结算前确定。第一笔致死立即消耗最早创建的有效区域。
        internal AreaDefinition ConsumeRevival(BattleHero hero)
        {
            for (int i = 0; i < Active.Count; ++i)
            {
                var area = Active[i];
                if (area.Definition.ReviveDelay == 0 || !area.Members.Contains(hero.Id)) continue;
                Active.RemoveAt(i);
                area.Update(replaced: true);
                return area.Definition;
            }
            return null;
        }

        internal void Publish(Dictionary<uint, BattleAreaState> areas)
        {
            areas.Clear();
            foreach (var area in Active) areas.Add(area.State.Id, area.State);
        }

        internal void ForgetMember(BattleEntityId id)
        {
            foreach (var area in Active)
            {
                area.Members.Remove(id);
                area.Pending.RemoveAll(entry => entry.Owner.Id == id);
            }
        }

        private ulong _resolvedFrame;

        internal void Enqueue(CircleNode node, AbilityContext context)
        {
            // 结算时盾破或冲刺提前落地会续跑技能图，此时本步移动与范围查询已经完成。
            if (_resolvedFrame > Battle.CurrentFrameID) node.Resolve(context);
            else _circles.Add((node, context));
        }

        public override void FixedTick(in FixedFrameContext context)
        {
            _resolvedFrame = context.FrameID;
            for (int i = 0; i < _circles.Count; ++i)
            {
                _circles[i].Node.Resolve(_circles[i].Context);
            }
            _circles.Clear();
            for (int i = 0; i < Active.Count;)
            {
                var area = Active[i];
                if (area.Update())
                {
                    ++i;
                    continue;
                }
                Active.RemoveAt(i);
            }
        }

        protected override void OnUnInit()
        {
            _circles.Clear();
            Active.Clear();
        }
    }
}
