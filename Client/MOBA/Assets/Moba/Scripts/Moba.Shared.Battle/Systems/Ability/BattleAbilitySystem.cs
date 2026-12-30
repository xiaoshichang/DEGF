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
        public event Action<BattleHero, AbilityInstance> Released;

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
                if (entities[i] is not BattleHero hero || !hero.Life.IsAlive)
                {
                    continue;
                }
                hero.Controls.UpdateBehavior();
                if (_handler.Advance(hero, now) is AbilityInstance released)
                {
                    Released?.Invoke(hero, released);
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
        [BattleProperty] public uint Id;
        [BattleProperty] public int NodeId;
        [BattleProperty] public AbilitySlot Slot;
        [BattleProperty] public int AbilityId;
        [BattleProperty] public FixedVector2 Center;
        [BattleProperty] public FixedPoint Start;
        [BattleProperty] public FixedPoint End;
    }

    internal sealed class BattleArea
    {
        internal readonly BattleAreaState State;
        internal readonly AbilityContext Cast;
        private readonly CreateAreaNode _node;
        internal int Members { get; private set; }
        // 免控只拒绝本次施加。留在圈内时只重试被拒绝的绑定，不重复执行 OnEnter。
        internal readonly List<(BattleHero Owner, BuffGraph Graph)> Pending = new();

        internal BattleArea(uint id, CreateAreaNode node, AbilityContext cast)
        {
            Cast = cast;
            _node = node;
            State = new BattleAreaState
            {
                Id = id, NodeId = node.Data.Id, Slot = cast.Spec.Slot, AbilityId = cast.Spec.AbilityId,
                Center = cast.Spec.Ability.TargetType == AbilityTargetType.Self ? cast.Caster.Transform.Position : cast.Target.Vector,
                Start = cast.Battle.Time, End = cast.Battle.Time + node.Data.Duration
            };
        }

        internal bool Update()
        {
            bool expired = Cast.Battle.Time >= State.End;
            Cast.Area = this;
            if (_node.OnEnter != null || _node.OnExit != null)
            {
                UpdateMembers(expired);
            }
            if (expired)
            {
                _node.OnDestroy?.Execute(Cast);
            }
            Cast.Area = null;
            return !expired;
        }

        private void UpdateMembers(bool expired)
        {
            foreach (var entity in Cast.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleHero hero || !BattleTargetRules.IsEnemy(Cast.Caster, hero))
                {
                    continue;
                }
                int bit = 1 << (hero.Seat.SeatId - 1);
                bool inside = !expired && hero.Life.IsAlive &&
                    BattleTargetRules.IsWithinRange(State.Center, hero.Transform.Position, Cast.Spec.Ability.Shape.Radius);
                if (inside == ((Members & bit) != 0))
                {
                    continue;
                }
                Cast.AreaTarget = hero.Id;
                Members ^= bit;
                if (inside)
                {
                    _node.OnEnter?.Execute(Cast);
                }
                else
                {
                    Cast.Battle.GetSystem<BattleBuffSystem>().ExitArea(this, hero);
                    _node.OnExit?.Execute(Cast);
                }
            }
            Cast.AreaTarget = default;
            for (int i = Pending.Count - 1; i >= 0; --i)
            {
                var (owner, graph) = Pending[i];
                if ((Members & (1 << (owner.Seat.SeatId - 1))) != 0)
                {
                    if (owner.Controls.IsImmune)
                    {
                        continue;
                    }
                    Cast.Battle.GetSystem<BattleSettlementSystem>().Enqueue(owner, graph);
                }
                Pending.RemoveAt(i);
            }
        }
    }

    /// <summary>所有英雄移动后，按本步提交顺序处理落点范围。仅权威模拟注册。</summary>
    internal sealed class BattleAreaSystem : BattleSystem
    {
        private readonly List<(CircleNode Node, AbilityContext Context)> _circles = new();

        internal const int MaxPerHero = 8;
        internal readonly List<BattleArea> Active = new();
        internal uint LastId { get; private set; }

        internal bool Create(CreateAreaNode node, AbilityContext cast)
        {
            var areas = cast.Caster.Abilities.Areas;
            if (areas.Count >= MaxPerHero)
            {
                return false;
            }
            var area = new BattleArea(checked(++LastId), node, cast);
            areas.Add(area.State);
            Active.Add(area);
            return true;
        }

        internal void Enqueue(CircleNode node, AbilityContext context) => _circles.Add((node, context));

        public override void FixedTick(in FixedFrameContext context)
        {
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
                area.Cast.Caster.Abilities.Areas.RemoveAll(state => state.Id == area.State.Id);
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
