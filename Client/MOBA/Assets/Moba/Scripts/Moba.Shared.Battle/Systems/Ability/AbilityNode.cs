using System;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    internal enum NodeStatus : byte { Failure, Success, Running }
    internal enum NodeSignal : byte { Released, BindingRemoved, Landed }

    // 每个可挂起的编译位置独占一份。Parallel 最多 128 条连线。
    internal struct NodeRuntime
    {
        internal bool Active, Failed;
        internal int Cursor;
        internal FixedPoint Deadline;
        internal ulong DoneLow, DoneHigh;
    }

    /// <summary>图节点按技能定义共享。定制节点只保存参数和变量索引，实例数据由调用方传入，节点只保留编译后的绑定。</summary>
    internal abstract class GraphNode
    {
        internal readonly AbilityNodeDefinition Data;
        internal readonly GraphNode[] Children;

        protected GraphNode(AbilityNodeDefinition data, int min = 0, int max = 0)
        {
            Data = data;
            if (data.Children.Length < min || data.Children.Length > max)
            {
                throw new InvalidDataException($"需要 {min}～{max} 条子节点连线。");
            }
            Children = new GraphNode[data.Children.Length];
        }

        internal abstract bool Execute(GraphContext context);
        internal virtual NodeStatus Tick(GraphContext context) => Execute(context) ? NodeStatus.Success : NodeStatus.Failure;
        internal virtual void Abort(AbilityContext context) { }
        internal virtual bool CanSuspend => false;

        internal static bool Run(GraphNode[] nodes, GraphContext context, int start, int end)
        {
            for (int i = start; i < end; ++i)
            {
                if (!nodes[i].Execute(context))
                {
                    return false;
                }
            }
            return true;
        }

        internal static GraphNode Create(AbilityNodeDefinition data, GraphSlots slots, bool directional) => data.Kind switch
        {
            AbilityNodeKind.Wait => new WaitNode(data),
            AbilityNodeKind.Sequence => new SequenceNode(data),
            AbilityNodeKind.Selector => new SelectorNode(data),
            AbilityNodeKind.Parallel => new ParallelNode(data),
            AbilityNodeKind.Branch => new BranchNode(data, slots),
            AbilityNodeKind.Loop => new LoopNode(data, slots),
            AbilityNodeKind.CheckTeam => new CheckTeamNode(data, slots),
            AbilityNodeKind.Condition => new ConditionNode(data, slots),
            AbilityNodeKind.Set => new SetNumberNode(data, slots),
            AbilityNodeKind.SetStacks => new SetStacksNode(data, slots),
            AbilityNodeKind.GetTarget => new GetTargetNode(data, slots),
            AbilityNodeKind.ReadAttribute => new ReadAttributeNode(data, slots),
            AbilityNodeKind.ReadPosition => new ReadPositionNode(data, slots),
            AbilityNodeKind.VectorLength => new VectorLengthNode(data, slots),
            AbilityNodeKind.CreateProjectile => new CreateProjectileNode(data, slots, directional),
            AbilityNodeKind.CreateLink => new CreateLinkNode(data, slots),
            AbilityNodeKind.CreateBuff => new CreateBuffNode(data, slots),
            AbilityNodeKind.ReadBuff => new ReadBuffNode(data, slots),
            AbilityNodeKind.RemoveBuff => new RemoveBuffNode(data, slots),
            AbilityNodeKind.SpawnUnit => new SpawnUnitNode(data, slots),
            AbilityNodeKind.CreateArea => new CreateAreaNode(data, slots),
            AbilityNodeKind.Cleanse => new CleanseNode(data, slots),
            AbilityNodeKind.Heal => new HealNode(data, slots),
            AbilityNodeKind.ResetCooldown => new ResetCooldownNode(data, slots),
            AbilityNodeKind.ForEachEnemyInSector or AbilityNodeKind.ForEachEnemyInCircle => new CircleNode(data, slots),
            AbilityNodeKind.Channel => new ChannelNode(data, slots),
            AbilityNodeKind.Blink => new BlinkNode(data, slots),
            AbilityNodeKind.Dash => new DashNode(data, slots, directional),
            AbilityNodeKind.AddAbilityOverride => new AddAbilityOverrideNode(data, slots),
            AbilityNodeKind.RemoveAbilityOverride => new RemoveAbilityOverrideNode(data, slots),
            AbilityNodeKind.AddModifier => new AddModifierNode(data, slots),
            AbilityNodeKind.RemoveModifier => new RemoveModifierNode(data, slots),
            AbilityNodeKind.RemoveSelf => new RemoveSelfNode(data, slots),
            AbilityNodeKind.ResetAttack => new ResetAttackNode(data, slots),
            AbilityNodeKind.Damage => new DamageNode(data, slots),
            AbilityNodeKind.AddBlock => new AddBlockNode(data, slots),
            AbilityNodeKind.Knockback => new KnockbackNode(data, slots),
            AbilityNodeKind.AddShield => new AddShieldNode(data, slots),
            _ => throw new InvalidDataException($"未注册的节点 {data.Kind}。")
        };
    }

    internal abstract class GraphNode<TContext> : GraphNode where TContext : GraphContext
    {
        protected GraphNode(AbilityNodeDefinition data, GraphSlots slots, int children = 0, int? max = null) : base(data, children, max ?? children)
        {
            var contextType = slots.Scope switch
            {
                GraphScope.Ability or GraphScope.WindupEnd or GraphScope.DashHit or GraphScope.ChannelTick
                    or GraphScope.DamageApplied or GraphScope.KillConfirmed or GraphScope.Settlement or GraphScope.AreaCondition or GraphScope.AreaEnter or GraphScope.AreaExit or GraphScope.AreaDestroy => typeof(AbilityContext),
                GraphScope.Projectile or GraphScope.ProjectileDestroy or GraphScope.ProjectileHit or GraphScope.ProjectileSettlement => typeof(ProjectileContext),
                _ => typeof(BuffContext)
            };
            if (contextType != typeof(TContext))
            {
                throw new InvalidDataException($"此节点需要 {typeof(TContext).Name}。");
            }
        }
        internal sealed override bool Execute(GraphContext context) => Execute((TContext)context);
        protected abstract bool Execute(TContext context);
    }

    // 同步入口用栈上临时状态。只有提交主流程中包含挂起点的路径才分配实例槽。
    internal abstract class StatefulNode : GraphNode
    {
        internal int RuntimeIndex = -1;
        internal override bool CanSuspend => RuntimeIndex >= 0;

        protected StatefulNode(AbilityNodeDefinition data, int min = 0, int max = 0) : base(data, min, max) { }

        internal sealed override bool Execute(GraphContext context) => Tick(context) == NodeStatus.Success;

        internal sealed override NodeStatus Tick(GraphContext context)
        {
            if (!CanSuspend)
            {
                NodeRuntime local = default;
                return Step(context, ref local);
            }
            ref var state = ref context.Cast.Instance.Graph.Runtime[RuntimeIndex];
            var result = Step(context, ref state);
            if (result == NodeStatus.Running) state.Active = true;
            else state = default;
            return result;
        }

        protected abstract NodeStatus Step(GraphContext context, ref NodeRuntime state);

        internal sealed override void Abort(AbilityContext context)
        {
            if (!CanSuspend) return;
            ref var state = ref context.Instance.Graph.Runtime[RuntimeIndex];
            if (!state.Active) return;
            state = default;
            foreach (var child in Children) child.Abort(context);
            OnAbort(context);
        }

        internal virtual bool CompletesOn(NodeSignal signal) => false;
        protected virtual void OnAbort(AbilityContext context) { }
    }

    internal sealed class WaitNode : StatefulNode
    {
        internal WaitNode(AbilityNodeDefinition data) : base(data)
        {
            if (data.Duration <= 0 || data.Duration.Raw > int.MaxValue)
                throw new InvalidDataException("Wait 需要正的等待秒数。");
        }

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            if (!state.Active) state.Deadline = context.Battle.Time + Data.Duration;
            return context.Battle.Time < state.Deadline ? NodeStatus.Running : NodeStatus.Success;
        }
    }

    internal sealed class SequenceNode : StatefulNode
    {
        internal SequenceNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            while (state.Cursor < Children.Length)
            {
                var result = Children[state.Cursor].Tick(context);
                if (result != NodeStatus.Success) return result;
                ++state.Cursor;
            }
            return NodeStatus.Success;
        }
    }

    internal sealed class SelectorNode : StatefulNode
    {
        internal SelectorNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            while (state.Cursor < Children.Length)
            {
                var result = Children[state.Cursor].Tick(context);
                if (result != NodeStatus.Failure) return result;
                ++state.Cursor;
            }
            return NodeStatus.Failure;
        }
    }

    internal sealed class ParallelNode : StatefulNode
    {
        internal ParallelNode(AbilityNodeDefinition data) : base(data, 1, 128) { }

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            bool running = false;
            for (int i = 0; i < Children.Length; ++i)
            {
                ref ulong done = ref (i < 64 ? ref state.DoneLow : ref state.DoneHigh);
                ulong bit = 1UL << (i & 63);
                if ((done & bit) != 0) continue;
                var result = Children[i].Tick(context);
                if (result == NodeStatus.Running)
                {
                    running = true;
                    continue;
                }
                done |= bit;
                state.Failed |= result == NodeStatus.Failure;
            }
            return running ? NodeStatus.Running : state.Failed ? NodeStatus.Failure : NodeStatus.Success;
        }
    }

    internal abstract class ExpressionNode : GraphNode
    {
        protected readonly GraphExpression Expression;
        protected ExpressionNode(AbilityNodeDefinition data, GraphSlots slots, int children = 0)
            : base(data, children, children) => Expression = new GraphExpression(data.Expression, slots);
    }

    internal sealed class BranchNode : StatefulNode
    {
        private readonly GraphExpression _condition;
        internal BranchNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, 2, 2) =>
            _condition = new GraphExpression(data.Expression, slots);

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            if (!state.Active)
            {
                if (!_condition.TryEvaluate(context, out var condition)) return NodeStatus.Failure;
                state.Cursor = condition != 0 ? 0 : 1;
            }
            return Children[state.Cursor].Tick(context);
        }
    }

    internal sealed class LoopNode : StatefulNode
    {
        private readonly GraphExpression _condition;
        internal LoopNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, 1, 1)
        {
            if (data.Limit is < 1 or > 64)
                throw new InvalidDataException("循环上限应为 1～64。");
            _condition = new GraphExpression(data.Expression, slots);
        }

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            while (state.Cursor < Data.Limit)
            {
                if (!state.Active)
                {
                    if (!_condition.TryEvaluate(context, out var condition)) return NodeStatus.Failure;
                    if (condition == 0) break;
                }
                var result = Children[0].Tick(context);
                if (result != NodeStatus.Success) return result;
                state.Active = false;
                ++state.Cursor;
            }
            return NodeStatus.Success;
        }
    }

    internal sealed class CheckTeamNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _target;

        internal CheckTeamNode(AbilityNodeDefinition data, GraphSlots slots) : base(data) =>
            _target = slots.Read(data.Source, AbilityVariableType.Target);

        internal override bool Execute(GraphContext context) =>
            context.Resolve(_target(context).Target, out var unit) &&
            BattleTargetRules.IsAlly(context.Caster, unit) == (Data.Team == BattleTargetRelation.Ally);
    }

    internal sealed class ConditionNode : ExpressionNode
    {
        internal ConditionNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots) { }
        internal override bool Execute(GraphContext context) => Expression.TryEvaluate(context, out var result) && result != 0;
    }

    internal sealed class SetNumberNode : ExpressionNode
    {
        private readonly Action<GraphContext, GraphValue> _output;
        internal SetNumberNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots) =>
            _output = slots.Output(data.Output, AbilityVariableType.Number);

        internal override bool Execute(GraphContext context)
        {
            if (!Expression.TryEvaluate(context, out var value))
            {
                return false;
            }
            _output(context, new GraphValue(value));
            return true;
        }
    }

    internal sealed class GetTargetNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _source;
        private readonly Action<GraphContext, GraphValue> _output;

        internal GetTargetNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            _source = data.Source switch
            {
                nameof(AbilityTargetSource.NearestEnemy) => c => new GraphValue(c.Nearest(BattleTargetRelation.Enemy)),
                nameof(AbilityTargetSource.NearestAlly) => c => new GraphValue(c.Nearest(BattleTargetRelation.Ally)),
                _ => slots.Read(data.Source, AbilityVariableType.Target)
            };
            _output = slots.Output(data.Output, AbilityVariableType.Target);
        }

        internal override bool Execute(GraphContext context)
        {
            var target = _source(context);
            _output(context, target);
            return target.Target.IsValid;
        }
    }

    internal sealed class ReadAttributeNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _input;
        private readonly Action<GraphContext, GraphValue> _output;
        private readonly BattleAttributeId _attribute;

        internal ReadAttributeNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            _attribute = AbilityNodeDefinition.Parse<BattleAttributeId>(data.Attribute);
            _input = slots.Read(data.Source, AbilityVariableType.Target);
            _output = slots.Output(data.Output, AbilityVariableType.Number);
        }

        internal override bool Execute(GraphContext context)
        {
            if (!context.Resolve(_input(context).Target, out var subject))
            {
                return false;
            }
            _output(context, new GraphValue(GraphContext.Read(subject.Attributes, _attribute)));
            return true;
        }
    }

    internal sealed class ReadPositionNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _input;
        private readonly Action<GraphContext, GraphValue> _output;

        internal ReadPositionNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            _input = slots.Read(data.Source, AbilityVariableType.Target);
            _output = slots.Output(data.Output, AbilityVariableType.Vector);
        }

        internal override bool Execute(GraphContext context)
        {
            if (!context.Resolve(_input(context).Target, out var subject))
            {
                return false;
            }
            _output(context, new GraphValue(subject.Transform.Position));
            return true;
        }
    }

    internal sealed class VectorLengthNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _input;
        private readonly Action<GraphContext, GraphValue> _output;

        internal VectorLengthNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            _input = slots.Read(data.Source, AbilityVariableType.Vector);
            _output = slots.Output(data.Output, AbilityVariableType.Number);
        }

        internal override bool Execute(GraphContext context)
        {
            _output(context, new GraphValue(_input(context).Vector.Length));
            return true;
        }
    }

    // 在创建节点所在的作用域编译参数，每次执行时只传递值。
    internal sealed class GraphInputs
    {
        private readonly Func<GraphContext, GraphValue?>[] _inputs;

        // 弹道自带输入声明。Buff 以独立定义的顺序绑定，创建节点只覆盖指定名称。
        internal GraphInputs(AbilityNodeDefinition data, GraphSlots slots, Func<GraphContext, GraphValue> owner = null)
        {
            var declarations = data.Buff?.Inputs ?? data.Inputs;
            _inputs = new Func<GraphContext, GraphValue?>[declarations.Length];
            foreach (var input in data.Inputs)
            {
                int index = Array.FindIndex(declarations, p => p.Name == input.Name);
                if (index < 0 || input.Type != declarations[index].Type || _inputs[index] != null)
                {
                    throw new InvalidDataException($"参数「{input.Name}」未声明、类型不符或重复传入。");
                }
                if (input.Type == AbilityVariableType.Number)
                {
                    var expression = new GraphExpression(input.Value, slots);
                    _inputs[index] = c => expression.TryEvaluate(c, out var number) ? new GraphValue(number) : null;
                }
                else
                {
                    var read = slots.Read(input.Value, input.Type);
                    _inputs[index] = c => read(c);
                }
            }
            for (int i = 0; i < declarations.Length; ++i)
            {
                if (_inputs[i] != null)
                {
                    continue;
                }
                var parameter = declarations[i];
                if (parameter.Value == null)
                {
                    throw new InvalidDataException($"未传入 Buff {data.Buff.Id} 的必填参数「{parameter.Name}」。");
                }
                if (parameter.Type == AbilityVariableType.Target)
                {
                    _inputs[i] = parameter.Value == "Owner" ? c => owner(c) : c => new GraphValue(c.Caster.Id);
                }
                else
                {
                    var value = data.Buff.Defaults[i];
                    _inputs[i] = _ => value;
                }
            }
        }

        internal bool TryCapture(GraphContext context, out GraphValue[] inputs)
        {
            inputs = _inputs.Length == 0 ? Array.Empty<GraphValue>() : new GraphValue[_inputs.Length];
            for (int i = 0; i < inputs.Length; ++i)
            {
                if (_inputs[i](context) is not GraphValue value)
                {
                    return false;
                }
                inputs[i] = value;
            }
            return true;
        }
    }

    internal sealed class CreateLinkNode : GraphNode<AbilityContext>
    {
        internal CreateLinkNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            var buff = data.Buff;
            if (slots.Scope != GraphScope.Settlement || buff.MergeSameSource || buff.ControlTag.HasValue ||
                buff.TickCount != 0 || buff.Inputs.Length != 1 || buff.Inputs[0].Name != "Partner" ||
                buff.Inputs[0].Type != AbilityVariableType.Target)
                throw new InvalidDataException("链接需要定时独立的非控制 Buff，声明唯一目标输入 Partner。");
        }

        protected override bool Execute(AbilityContext context) =>
            context.Resolve(context.Target.EntityId, out var first) &&
            context.Resolve(context.Target.SecondEntityId, out var second) &&
            context.Battle.GetSystem<BattleBuffSystem>().CreateLink(this, context, first, second);
    }

    internal sealed class CreateBuffNode : GraphNode
    {
        private readonly GraphInputs _inputs;
        private readonly Func<GraphContext, GraphValue> _owner;

        private readonly bool _inSettlement;

        internal CreateBuffNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            _inSettlement = slots.Scope is GraphScope.Settlement or GraphScope.ProjectileSettlement ||
                slots.Callback == BuffCallback.AfterBasicAttackResultSeq || slots.Scope == GraphScope.Block;
            if (!_inSettlement && slots.Scope != GraphScope.KnockbackHit && slots.Callback != BuffCallback.BuffWallHitSeq && slots.Scope is not (GraphScope.WindupEnd or GraphScope.Projectile
                or GraphScope.ProjectileDestroy or GraphScope.ProjectileHit or GraphScope.DashHit
                or GraphScope.Settlement or GraphScope.ProjectileSettlement or GraphScope.DamageApplied or GraphScope.AreaEnter or GraphScope.AreaDestroy)
                || data.Binding == BuffLifetimeBinding.Area && (slots.Scope != GraphScope.AreaEnter || data.Source != "AreaTarget")
                || data.Binding == BuffLifetimeBinding.Action && slots.Scope is not (GraphScope.WindupEnd or GraphScope.DashHit))
            {
                throw new InvalidDataException("创建 Buff 的入口或绑定无效。区域绑定需要 OnEnter 的 AreaTarget。");
            }
            if (data.Buff.HasKnockback && (slots.Scope is not (GraphScope.WindupEnd or GraphScope.DamageApplied)
                || data.Binding != BuffLifetimeBinding.None))
                throw new InvalidDataException("独立击退只能在技能提交或伤害生效时创建。");
            if (!data.Buff.HasKnockback && data.Buff.ControlTag == BattleTags.State_Control_Knockback &&
                (slots.Scope != GraphScope.DashHit || data.Binding != BuffLifetimeBinding.Action || data.Source != "HitTarget"))
            {
                throw new InvalidDataException("Knockback 需要由 Dash.OnHit 给 HitTarget 创建绑定冲锋的 Buff。");
            }
            _owner = slots.Read(data.Source, AbilityVariableType.Target);
            _inputs = new GraphInputs(data, slots, _owner);
        }

        internal override bool Execute(GraphContext context)
        {
            if (!context.Resolve(_owner(context).Target, out var owner) || !owner.Life.IsAlive ||
                !_inputs.TryCapture(context, out var inputs))
            {
                return false;
            }
            var graph = new BuffGraph(this, context, owner.Id, inputs);
            if (_inSettlement || Data.Binding == BuffLifetimeBinding.Toggle ||
                owner == context.Caster && Data.Buff.Tags.HasTag(BattleTags.State_Untargetable))
            {
                context.Battle.GetSystem<BattleBuffSystem>().Apply(owner, graph, context.Battle.Time);
            }
            else
            {
                context.Battle.GetSystem<BattleSettlementSystem>().Enqueue(owner, graph);
            }
            return true;
        }
    }

    internal sealed class CreateProjectileNode : GraphNode
    {
        internal GraphNode OnLaunch, OnHit, OnDestroy;
        internal bool SettleHit;
        private readonly GraphInputs _inputs;
        private readonly Func<GraphContext, GraphValue> _origin, _direction, _exclude;
        private readonly FixedVector2[] _rotations;

        internal CreateProjectileNode(AbilityNodeDefinition data, GraphSlots slots, bool directional) : base(data)
        {
            bool child = slots.Scope is GraphScope.ProjectileHit or GraphScope.ProjectileSettlement or GraphScope.ProjectileDestroy;
            if (slots.Scope != GraphScope.WindupEnd && !child)
                throw new InvalidDataException("请在前摇结束、弹道命中或销毁时创建弹道。");
            if (child && data.Projectile.Type != ProjectileType.Linear)
                throw new InvalidDataException("子弹道需要使用直线弹。");
            if (data.Projectile.Type == ProjectileType.Tracking ? data.OnHit == 0 :
                !directional && !child && data.Direction == null)
                throw new InvalidDataException("追踪弹需要单体目标和 OnHit，直线弹和回旋弹需要方向。");

            _inputs = new GraphInputs(data, slots);
            if (data.Origin != null) _origin = slots.Read(data.Origin, AbilityVariableType.Vector);
            if (data.Direction != null) _direction = slots.Read(data.Direction, AbilityVariableType.Vector);
            if (data.Exclude != null) _exclude = slots.Read(data.Exclude, AbilityVariableType.Target);
            if (data.AngleDegrees == 0) return;

            // 和扇形技能一样，加载时量化角度，战斗中只做定点旋转。整圆不重复首尾方向。
            _rotations = new FixedVector2[data.Count];
            int intervals = data.AngleDegrees == 360 ? data.Count : data.Count - 1;
            for (int i = 0; i < data.Count; ++i)
            {
                double radians = data.AngleDegrees * (i / (double)intervals - 0.5) * Math.PI / 180;
                _rotations[i] = new FixedVector2((FixedPoint)Math.Round(Math.Cos(radians), 4), (FixedPoint)Math.Round(Math.Sin(radians), 4));
            }
        }

        internal FixedVector2 Rotate(FixedVector2 direction, int index)
        {
            if (_rotations == null) return direction;
            var r = _rotations[index];
            return new FixedVector2(direction.X * r.X - direction.Y * r.Y, direction.X * r.Y + direction.Y * r.X).Normalized;
        }

        internal override bool Execute(GraphContext context)
        {
            var cast = context.Cast;
            bool tracking = Data.Projectile.Type == ProjectileType.Tracking;
            if (tracking && context.Battle.Time != context.Origin.CommitTime &&
                (!context.Resolve(cast.Target.EntityId, out var target) || !BattleTargetRules.IsSelectable(target)))
                return false;

            var parent = context as ProjectileContext;
            var origin = _origin != null ? _origin(context).Vector : parent == null ? context.Caster.Transform.Position :
                parent.HitTarget.IsValid ? parent.HitPosition : parent.EndPosition;
            var direction = parent?.TravelDirection ?? (tracking ? context.Caster.Transform.Direction : cast.Target.Vector);
            if (_direction != null && !FixedVector2.TryNormalize(_direction(context).Vector, out direction)) return false;
            var exclude = _exclude == null ? default : _exclude(context).Target;
            return BattleMovementCodec.InMap(origin) && _inputs.TryCapture(context, out var inputs) &&
                context.Battle.GetSystem<BattleProjectileSystem>().CreateProjectile(cast, this, inputs, origin, direction, exclude);
        }
    }

    internal abstract class BuffLookupNode : GraphNode
    {
        private readonly Func<GraphContext, GraphValue> _owner, _caster;

        protected BuffLookupNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            if (slots.Scope is not (GraphScope.Settlement or GraphScope.ProjectileSettlement) &&
                slots.Callback is not (BuffCallback.BeforeBasicAttackResultSeq or BuffCallback.AfterBasicAttackResultSeq))
            {
                throw new InvalidDataException($"{data.Kind} 需要结算入口或普攻结算回调。");
            }
            _owner = slots.Read(data.Source, AbilityVariableType.Target);
            _caster = slots.Read(data.Caster ?? "Caster", AbilityVariableType.Target);
        }

        internal sealed override bool Execute(GraphContext context)
        {
            if (!context.Resolve(_owner(context).Target, out var owner) || !owner.Life.IsAlive ||
                !context.Resolve(_caster(context).Target, out var caster))
            {
                return false;
            }
            return Apply(context, owner.Buffs.Find(caster, Data.LookupBuffId));
        }

        protected abstract bool Apply(GraphContext context, BuffInstance buff);
    }

    internal sealed class ReadBuffNode : BuffLookupNode
    {
        private readonly Action<GraphContext, GraphValue> _output;

        internal ReadBuffNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (data.Attribute != nameof(BuffAttribute.StackCount))
            {
                throw new InvalidDataException("ReadBuff 目前仅支持 StackCount。");
            }
            _output = slots.Output(data.Output, AbilityVariableType.Number);
        }

        protected override bool Apply(GraphContext context, BuffInstance buff)
        {
            _output(context, new GraphValue((FixedPoint)(buff?.Context.StackCount ?? 0)));
            return true;
        }
    }

    internal sealed class RemoveBuffNode : BuffLookupNode
    {
        internal RemoveBuffNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots) { }

        protected override bool Apply(GraphContext context, BuffInstance buff) =>
            buff == null || context.Battle.GetSystem<BattleBuffSystem>().Remove(buff.Id, BuffRemoveReason.Consumed);
    }

    internal sealed class CreateAreaNode : GraphNode<AbilityContext>
    {
        internal GraphNode Condition, OnEnter, OnExit, OnDestroy;

        internal CreateAreaNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.WindupEnd)
            {
                throw new InvalidDataException("CreateArea 需要前摇结束入口。");
            }
        }

        protected override bool Execute(AbilityContext context) => context.Battle.GetSystem<BattleAreaSystem>().Create(this, context);
    }

    internal sealed class CircleNode : GraphNode<AbilityContext>
    {
        private readonly Action<GraphContext, GraphValue> _output;

        private readonly Func<GraphContext, GraphValue> _center, _exclude;
        private readonly Action<GraphContext, GraphValue> _distance;
        private readonly bool _inSettlement;

        internal CircleNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots, 1)
        {
            _inSettlement = slots.Scope is GraphScope.Settlement or GraphScope.AreaDestroy or GraphScope.AreaEnter;
            if (!_inSettlement && slots.Scope is not (GraphScope.WindupEnd or GraphScope.ChannelTick))
            {
                throw new InvalidDataException("范围查询需要前摇结束、引导周期、区域进入或结束入口。");
            }
            if (data.DistanceOutput != null)
            {
                _distance = slots.Output(data.DistanceOutput, AbilityVariableType.Number);
            }
            _center = data.Center == null ? null : slots.Read(data.Center, AbilityVariableType.Vector);
            _exclude = data.Exclude == null ? null : slots.Read(data.Exclude, AbilityVariableType.Target);
            _output = slots.Output(data.Output, AbilityVariableType.Target);
        }

        protected override bool Execute(AbilityContext context)
        {
            // 区域到期和结算均已完成本帧移动，原地查询以保留当前回调上下文。
            if (_inSettlement)
            {
                Resolve(context);
            }
            else
            {
                context.Battle.GetSystem<BattleAreaSystem>().Enqueue(this, context);
            }
            return true;
        }

        internal void Resolve(AbilityContext context)
        {
            bool sector = Data.Kind == AbilityNodeKind.ForEachEnemyInSector;
            var center = _center != null ? _center(context).Vector : sector ? context.Caster.Transform.Position :
                context.Spec.Ability.TargetType == AbilityTargetType.Self ? context.Caster.Transform.Position : context.Target.Vector;
            var exclude = _exclude != null ? _exclude(context).Target : default;
            var radius = Data.Radius > 0 ? Data.Radius : sector ? context.Spec.CastRange :
                context.Area?.Definition.Radius ?? context.Spec.Ability.Shape.Radius;
            foreach (var entity in context.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleUnit unit || unit.Id == exclude ||
                    !unit.Life.IsAlive || !BattleTargetRules.IsEnemy(context.Caster, unit) ||
                    !BattleTargetRules.IsWithinRange(center, unit.Transform.Position, radius))
                {
                    continue;
                }
                if (sector || _distance != null)
                {
                    var delta = unit.Transform.Position - center;
                    var distance = delta.Length;
                    if (sector && FixedVector2.Dot(delta, context.Target.Vector) < distance * context.Spec.Ability.Shape.HalfAngleCos)
                    {
                        continue;
                    }
                    _distance?.Invoke(context, new GraphValue(distance));
                }
                _output(context, new GraphValue(unit.Id));
                context.Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, unit.Id, 0,
                    context.Caster.Id, context.Instance.ActionSequence, context.Spec.Slot, _center == null ? unit.Transform.Position : center,
                    abilityId: context.Spec.AbilityId));
                Children[0].Execute(context);
            }
        }
    }

    // 按住技能沿用原来的自身动作 Buff 配置。松手、盾破和到期都结束同一次等待。
    internal sealed class HoldNode : StatefulNode
    {
        private readonly CreateBuffNode _create;
        internal HoldNode(CreateBuffNode create) : base(create.Data) => _create = create;
        internal override bool CompletesOn(NodeSignal signal) => signal is NodeSignal.Released or NodeSignal.BindingRemoved;

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            var cast = context.Cast;
            var graph = cast.Instance.Graph;
            if (!state.Active)
            {
                if (!_create.Execute(cast))
                {
                    cast.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(cast.Caster, cast.Instance.CommandSeq);
                    return NodeStatus.Failure;
                }
                graph.PhaseNode = this;
                cast.Caster.Action.ChangePhase(AbilityPhase.Holding, cast.Battle.Time, Data.Buff.Duration);
                return NodeStatus.Running;
            }
            if (graph.PhaseNode != null) return NodeStatus.Running;
            cast.Battle.GetSystem<BattleIntentSystem>().OnAbilityActivated(cast.Caster, cast.Instance.CommandSeq);
            cast.Battle.GetSystem<BattleBuffSystem>().EndAction(cast);
            return NodeStatus.Success;
        }

        protected override void OnAbort(AbilityContext context) =>
            context.Battle.GetSystem<BattleBuffSystem>().EndAction(context);
    }

    internal sealed class ChannelNode : StatefulNode
    {
        internal GraphNode OnStart, OnTick, OnComplete, OnInterrupt;
        internal readonly FixedPoint Duration;

        internal ChannelNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            if (slots.Scope != GraphScope.WindupEnd || data.TickCount <= 0 || data.OnTick == 0 ||
                data.TickInterval < FixedPoint.FromRatio(1, BattleInstance.FrameRate))
            {
                throw new InvalidDataException("Channel 需要前摇结束入口、正数 tickCount、至少一帧的 tickInterval 和 OnTick。");
            }
            Duration = data.TickInterval * data.TickCount;
            if (Duration.Raw > int.MaxValue)
            {
                throw new InvalidDataException("引导总时长超出阶段时间范围。");
            }
        }

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            var cast = context.Cast;
            var graph = cast.Instance.Graph;
            var now = cast.Battle.Time;
            if (!state.Active)
            {
                var action = cast.Caster.Action;
                graph.PhaseNode = this;
                cast.ChannelTicks = 0;
                action.ChangePhase(AbilityPhase.Channeling, now, Duration,
                    cast.Spec.Ability.TargetType == AbilityTargetType.Point ? cast.Target.Vector : default);
                OnStart?.Execute(cast);
                state.Deadline = now + Data.TickInterval;
            }
            // 从引导起点累计固定间隔，逻辑帧取整不会推迟下一跳。
            while (now >= state.Deadline)
            {
                ++cast.ChannelTicks;
                OnTick.Execute(cast);
                if (cast.ChannelTicks == Data.TickCount)
                {
                    graph.PhaseNode = null;
                    OnComplete?.Execute(cast);
                    return NodeStatus.Success;
                }
                state.Deadline += Data.TickInterval;
            }
            return NodeStatus.Running;
        }

        protected override void OnAbort(AbilityContext context) => OnInterrupt?.Execute(context);
    }

    internal sealed class BlinkNode : GraphNode<AbilityContext>
    {
        private readonly Func<GraphContext, GraphValue> _destination;

        internal BlinkNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.WindupEnd)
            {
                throw new InvalidDataException("Blink 仅支持前摇结束入口。");
            }
            _destination = slots.Read(data.Source, AbilityVariableType.Vector);
        }

        protected override bool Execute(AbilityContext context)
        {
            var unit = context.Caster;
            var end = BattleTargetRules.DisplacementEnd(unit, _destination(context).Vector);
            unit.Movement.Stop();
            unit.Transform.SetPosition(end);
            unit.Abilities.LastBlink = unit.Action.Current.ActionSequence;
            return true;
        }
    }

    internal sealed class DashNode : StatefulNode
    {
        internal GraphNode OnStart, OnHit;
        internal override bool CompletesOn(NodeSignal signal) => signal == NodeSignal.Landed;

        internal DashNode(AbilityNodeDefinition data, GraphSlots slots, bool directional) : base(data, 0, 1)
        {
            if (!directional || slots.Scope != GraphScope.WindupEnd || data.Speed <= 0)
            {
                throw new InvalidDataException("Dash 需要方向目标、正位移速度和前摇结束入口。");
            }
        }

        internal static bool TryEndpoint(BattleUnit unit, FixedVector2 direction, FixedPoint range, out FixedVector2 end)
        {
            var start = unit.Transform.Position;
            end = BattleTargetRules.DisplacementEnd(unit, start + direction * range);
            return end != start;
        }

        protected override NodeStatus Step(GraphContext context, ref NodeRuntime state)
        {
            var cast = context.Cast;
            var graph = cast.Instance.Graph;
            if (state.Active)
            {
                if (graph.PhaseNode != null) return NodeStatus.Running;
                if (Children.Length > 0) Children[0].Execute(cast);
                cast.Battle.GetSystem<BattleBuffSystem>().EndAction(cast);
                return NodeStatus.Success;
            }

            var unit = cast.Caster;
            // 首节点的落点已在提交扣费前复核。组合流程与循环中的冲刺按本次进入时的位置取落点。
            var end = cast.DashEnd;
            if (!cast.Spec.Ability.Graph.StartsWithDash && !TryEndpoint(unit, cast.Target.Vector, cast.Spec.CastRange, out end))
                return NodeStatus.Failure;
            graph.PhaseNode = this;
            cast.DashEnd = end;
            cast.DashTarget = default;
            cast.Push = null;
            var duration = FixedVector2.Distance(unit.Transform.Position, end) / Data.Speed;
            unit.Action.ChangePhase(AbilityPhase.Dashing, cast.Battle.Time,
                FixedMath.Max(duration, FixedPoint.FromRatio(1, BattleInstance.FrameRate)), end);
            OnStart?.Execute(cast);
            return NodeStatus.Running;
        }

        protected override void OnAbort(AbilityContext context) =>
            context.Battle.GetSystem<BattleBuffSystem>().EndAction(context);
    }

    internal sealed class ResetAttackNode : GraphNode<AbilityContext>
    {
        internal ResetAttackNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.WindupEnd)
            {
                throw new InvalidDataException("重置普攻需要已提交的技能。");
            }
        }

        protected override bool Execute(AbilityContext context)
        {
            context.Caster.Abilities.NextAttackTime = context.Battle.Time;
            return true;
        }
    }

    internal sealed class AddAbilityOverrideNode : GraphNode<BuffContext>
    {
        internal AddAbilityOverrideNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback == BuffCallback.BuffRemoveSeq)
            {
                throw new InvalidDataException("OnRemove 中的 Buff 已经移除，不能再添加技能覆盖。");
            }
        }

        protected override bool Execute(BuffContext context) =>
            context.Instance.Owner.Abilities.AddAbilityOverride(context.Instance, Data.Slot, Data.AbilityId);
    }

    internal sealed class RemoveAbilityOverrideNode : GraphNode<BuffContext>
    {
        internal RemoveAbilityOverrideNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback == BuffCallback.BuffRemoveSeq)
            {
                throw new InvalidDataException("进入 OnRemove 前已撤销技能覆盖，不能再执行 RemoveAbilityOverride。");
            }
        }

        protected override bool Execute(BuffContext context) => context.Instance.Owner.Abilities.RemoveAbilityOverride(context.Instance, Data.Slot);
    }

    internal sealed class AddModifierNode : GraphNode<BuffContext>
    {
        private readonly BattleAttributeId _attribute;
        private readonly BattleModifierOp _operation;
        private readonly GraphExpression _magnitude;

        internal AddModifierNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback == BuffCallback.BuffRemoveSeq)
            {
                throw new InvalidDataException("OnRemove 中的 Buff 已经移除，不能再添加属性修正。");
            }
            _attribute = AbilityNodeDefinition.Parse<BattleAttributeId>(data.Attribute);
            _operation = AbilityNodeDefinition.Parse<BattleModifierOp>(data.Operation);
            if (!BattleEntityAttributeComponent.IsValidModifier(_attribute, _operation))
            {
                throw new InvalidDataException($"{_attribute} 不支持 {_operation}。");
            }
            _magnitude = new GraphExpression(data.Expression, slots);
        }

        protected override bool Execute(BuffContext context)
        {
            if (!_magnitude.TryEvaluate(context, out var value))
            {
                return false;
            }
            try
            {
                context.Instance.AddModifier(new BattleAttributeModifier(_attribute, _operation, value, Data.Key));
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                // 动态数值或聚合结果越界时，属性组件未提交，保留原修正。
                return false;
            }
        }
    }

    internal sealed class RemoveModifierNode : GraphNode<BuffContext>
    {
        internal RemoveModifierNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback == BuffCallback.BuffRemoveSeq)
            {
                throw new InvalidDataException("进入 OnRemove 前已撤销全部修正，不能再执行 RemoveModifier。");
            }
        }

        protected override bool Execute(BuffContext context)
        {
            try
            {
                return context.Instance.RemoveModifier(Data.Key);
            }
            catch (Exception ex) when (ex is ArgumentException or OverflowException)
            {
                // 撤销一项后，其余修正的合计值也可能越界。
                return false;
            }
        }
    }

    internal sealed class SetStacksNode : GraphNode<BuffContext>
    {
        private readonly GraphExpression _stacks;
        private readonly bool _applying;

        internal SetStacksNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback is BuffCallback.BuffStackChangedSeq or BuffCallback.BuffRemoveSeq)
                throw new InvalidDataException("OnStackChanged 和 OnRemove 中不能执行 SetStacks。");
            _stacks = new GraphExpression(data.Expression, slots);
            _applying = slots.Callback is BuffCallback.BuffCreateSeq or BuffCallback.BuffApplySeq;
        }

        protected override bool Execute(BuffContext context)
        {
            if (!_stacks.TryEvaluate(context, out var value) || value < 1 || value > int.MaxValue ||
                value.Raw % FixedPoint.Scale != 0) return false;
            return context.Instance.Graph.SetStacks(value.ToInt(), _applying);
        }
    }

    internal sealed class RemoveSelfNode : GraphNode<BuffContext>
    {
        internal RemoveSelfNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback == BuffCallback.BuffRemoveSeq)
            {
                throw new InvalidDataException("OnRemove 中的 Buff 已经移除，不能再执行 RemoveSelf。");
            }
        }

        protected override bool Execute(BuffContext context)
        {
            // 等当前回调执行完再移除，避免 OnRemove 重入正在执行的节点序列。
            context.RemoveRequested = true;
            return true;
        }
    }

    internal sealed class AddBlockNode : GraphNode<BuffContext>
    {
        /// <summary>格挡条件及成功回调共用 Attacker、IncomingDirection（受击时指向攻击者）、IsHero、IsBasicAttack、IsDerived 和 RawDamage。</summary>
        internal GraphNode[] Condition, OnBlock;

        internal AddBlockNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback != BuffCallback.BuffCreateSeq)
                throw new InvalidDataException("AddBlock 需要 Buff 的 OnCreate 入口。");
        }

        protected override bool Execute(BuffContext context)
        {
            context.Instance.Block = this;
            return true;
        }
    }

    internal sealed class KnockbackNode : GraphNode<BuffContext>
    {
        /// <summary>每个沿途敌人最多触发一次，HitTarget 指向该敌人，Owner 为被击退者。</summary>
        internal GraphNode[] OnHit;

        internal KnockbackNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback != BuffCallback.BuffCreateSeq)
                throw new InvalidDataException("Knockback 需要 Buff 的 OnCreate 入口。");
        }

        protected override bool Execute(BuffContext context)
        {
            context.Instance.Motion = new KnockbackMotion(context.Instance, this);
            return true;
        }
    }

    internal sealed class AddShieldNode : GraphNode<BuffContext>
    {
        private readonly BattleShieldType _type;
        private readonly GraphExpression _amount;
        /// <summary>护盾吸收时提供 Attacker（Target）、IncomingDirection（Vector）、AbsorbedDamage（Number），以及取值 0 或 1 的 IsBasicAttack 和 IsDerived（Number）。</summary>
        internal GraphNode[] OnAbsorb;
        /// <summary>本盾耗尽时执行。沿用 Buff 通用上下文，不带 OnAbsorb 的参数。</summary>
        internal GraphNode[] OnBreak;

        internal AddShieldNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Callback != BuffCallback.BuffCreateSeq)
            {
                throw new InvalidDataException("AddShield 需要 Buff 图的 OnCreate 入口。");
            }
            _type = AbilityNodeDefinition.Parse<BattleShieldType>(data.ShieldType);
            _amount = new GraphExpression(data.Expression, slots);
        }

        protected override bool Execute(BuffContext context)
        {
            var buff = context.Instance;
            if (buff.ShieldHandle != 0 || !_amount.TryEvaluate(context, out var amount) || amount < 1 || amount > int.MaxValue)
            {
                return false;
            }
            buff.ShieldHandle = buff.Owner.Shield.Replace(context.Origin, _type, amount.ToInt(), buff.End);
            buff.ShieldNode = this;
            return true;
        }
    }

    internal sealed class CleanseNode : GraphNode<AbilityContext>
    {
        private readonly Func<GraphContext, GraphValue> _target;

        internal CleanseNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.Settlement)
                throw new InvalidDataException("Cleanse 需要主动技能的结算入口。");
            _target = slots.Read(data.Source, AbilityVariableType.Target);
        }

        protected override bool Execute(AbilityContext context)
        {
            if (!context.Resolve(_target(context).Target, out var target) || !target.Life.IsAlive ||
                !BattleTargetRules.IsAlly(context.Caster, target)) return false;
            context.Battle.GetSystem<BattleBuffSystem>().Cleanse(target);
            return true;
        }
    }

    internal sealed class HealNode : ExpressionNode
    {
        private readonly Func<GraphContext, GraphValue> _target, _hitTarget;

        internal HealNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            _target = slots.Read(data.Source, AbilityVariableType.Target);
            if (slots.Callback == BuffCallback.AfterBasicAttackResultSeq)
            {
                _hitTarget = slots.Read("HitTarget", AbilityVariableType.Target);
            }
        }

        internal override bool Execute(GraphContext context)
        {
            if (!Expression.TryEvaluate(context, out var amount) || amount < 0 || amount > int.MaxValue ||
                !context.Resolve(_target(context).Target, out var target) || !target.Life.IsAlive ||
                !BattleTargetRules.IsAlly(context.Caster, target))
            {
                return false;
            }
            if (amount > 0)
            {
                BattleEvent? hit = null;
                if (_hitTarget != null && context.Cast != null && context.Resolve(_hitTarget(context).Target, out var enemy))
                {
                    hit = new BattleEvent(BattleEventType.SkillHit, enemy.Id, 0, context.Caster.Id, context.Origin.ActionSequence,
                        context.Cast.Spec.Slot, enemy.Transform.Position, abilityId: context.Origin.AbilityId);
                }
                context.Battle.GetSystem<BattleSettlementSystem>().Enqueue(new BattleHealRequest(context.Origin, target.Id, amount), hit, Data);
            }
            return true;
        }
    }

    internal sealed class ResetCooldownNode : GraphNode<AbilityContext>
    {
        internal ResetCooldownNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.KillConfirmed)
            {
                throw new InvalidDataException("重置自身冷却需要连接到 Damage.OnKill。");
            }
        }

        protected override bool Execute(AbilityContext context)
        {
            var spec = context.Spec;
            var now = context.Battle.Time;
            if (now < spec.NextResetTime || spec.CooldownEnd <= now)
            {
                return false;
            }
            spec.CooldownEnd = now;
            spec.NextResetTime = now + Data.MinInterval;
            return true;
        }
    }

    internal sealed class DamageNode : ExpressionNode
    {
        internal GraphNode OnApplied, OnKill;
        private static readonly BattleTagContainer ReflectTags = new(BattleTags.Damage_Derived_Reflect);
        private readonly bool _reflect, _inSettlement;
        private readonly GraphExpression _bonus;
        private static readonly BattleTagContainer PeriodicTags = new(BattleTags.Damage_Source_Ability, BattleTags.Damage_Periodic);
        private static readonly BattleTagContainer DerivedTags = new(BattleTags.Damage_Source_Ability, BattleTags.Damage_Derived);
        private static readonly BattleTagContainer SkillTags = new(BattleTags.Damage_Source_Ability);
        private static readonly BattleTagContainer AttackTags = new(BattleTags.Damage_Source_BasicAttack);
        private readonly Func<GraphContext, GraphValue> _input;
        private readonly BattleDamageType _type;

        private void Applied(AbilityContext cast, BattleDamageResult result, BattleUnit target)
        {
            // 同一范围查询共用变量槽。按本笔结果取命中者，不能读取遍历结束时的最后一个目标。
            void Dispatch(GraphNode child)
            {
                var previous = cast.DamageTarget;
                cast.DamageTarget = result.Request.Target;
                try { child.Execute(cast); }
                finally { cast.DamageTarget = previous; }
            }
            if (OnApplied != null)
            {
                Dispatch(OnApplied);
            }
            if (result.Lethal && OnKill != null && target.Life.State == BattleLifeState.PendingDeath)
            {
                result.ConfirmedKill = () => Dispatch(OnKill);
            }
        }

        internal DamageNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.Ability)
            {
                throw new InvalidDataException("施法动作的伤害需要在提交、冲锋命中或引导 OnTick 中触发。");
            }
            if (data.BonusExpression != null)
            {
                if (!slots.BasicAttack) throw new InvalidDataException("仅普攻可以配置附伤表达式。");
                _bonus = new GraphExpression(data.BonusExpression, slots);
            }
            _reflect = slots.Scope == GraphScope.ShieldAbsorb;
            _inSettlement = slots.Scope is GraphScope.Settlement or GraphScope.ProjectileSettlement;
            _input = slots.Read(data.Source, AbilityVariableType.Target);
            _type = AbilityNodeDefinition.Parse<BattleDamageType>(data.DamageType);
            if (data.Penetration < 0)
            {
                throw new InvalidDataException("穿透不能为负数。");
            }
        }

        internal override bool Execute(GraphContext context)
        {
            if (!Expression.TryEvaluate(context, out var amount) || amount <= 0 || amount > int.MaxValue ||
                !context.Resolve(_input(context).Target, out var target) || !target.Life.IsAlive || !BattleTargetRules.IsEnemy(context.Caster, target))
            {
                return false;
            }
            if (context is AbilityContext attack &&
                (attack.Spec.Ability.AttackType == BasicAttackType.Melee || attack.Spec.Ability.Graph.UsesKnockback))
            {
                context.Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, target.Id, 0, attack.Caster.Id,
                    attack.Instance.ActionSequence, attack.Spec.Slot, target.Transform.Position, abilityId: attack.Spec.AbilityId));
            }
            bool basic = context is not BuffContext && context.Cast.Spec.Slot == AbilitySlot.BasicAttack;
            var tags = _reflect ? ReflectTags : basic ? AttackTags : Data.DamageKind switch
            {
                DamageKind.Periodic => PeriodicTags,
                DamageKind.Derived => DerivedTags,
                _ => SkillTags
            };
            FixedVector2 incoming = default;
            if (context is ProjectileContext shot)
            {
                incoming = -shot.TravelDirection;
            }
            else if (basic)
            {
                FixedVector2.TryNormalize(context.Caster.Transform.Position - target.Transform.Position, out incoming);
            }
            FixedPoint bonus = 0;
            if (_bonus != null && (!_bonus.TryEvaluate(context, out bonus) || bonus < 0 || bonus > int.MaxValue - amount)) return false;
            var request = new BattleDamageRequest(context.Origin, target.Id, _type, amount, Data.Penetration, tags, incoming, bonus);
            context.Battle.GetSystem<BattleSettlementSystem>().SubmitDamage(request, _inSettlement,
                OnApplied == null && OnKill == null ? null : result => Applied(context.Cast, result, target));
            return true;
        }
    }
}
