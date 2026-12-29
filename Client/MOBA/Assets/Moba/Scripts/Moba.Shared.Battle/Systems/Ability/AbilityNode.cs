using System;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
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

        internal static GraphNode Create(AbilityNodeDefinition data, GraphSlots slots, bool directional) => data.Kind switch
        {
            AbilityNodeKind.Sequence => new SequenceNode(data),
            AbilityNodeKind.Selector => new SelectorNode(data),
            AbilityNodeKind.Parallel => new ParallelNode(data),
            AbilityNodeKind.Branch => new BranchNode(data, slots),
            AbilityNodeKind.Loop => new LoopNode(data, slots),
            AbilityNodeKind.Condition => new ConditionNode(data, slots),
            AbilityNodeKind.Set => new SetNumberNode(data, slots),
            AbilityNodeKind.GetTarget => new GetTargetNode(data, slots),
            AbilityNodeKind.ReadAttribute => new ReadAttributeNode(data, slots),
            AbilityNodeKind.ReadPosition => new ReadPositionNode(data, slots),
            AbilityNodeKind.VectorLength => new VectorLengthNode(data, slots),
            AbilityNodeKind.CreateProjectile => new CreateProjectileNode(data, slots, directional),
            AbilityNodeKind.CreateBuff => new CreateBuffNode(data, slots),
            AbilityNodeKind.ForEachEnemyInCircle => new CircleNode(data, slots),
            AbilityNodeKind.Channel => new ChannelNode(data, slots),
            AbilityNodeKind.Dash => new DashNode(data, slots, directional),
            AbilityNodeKind.AddBasicAttackOverride => new AddBasicAttackOverrideNode(data, slots),
            AbilityNodeKind.RemoveBasicAttackOverride => new RemoveBasicAttackOverrideNode(data, slots),
            AbilityNodeKind.AddModifier => new AddModifierNode(data, slots),
            AbilityNodeKind.RemoveModifier => new RemoveModifierNode(data, slots),
            AbilityNodeKind.RemoveSelf => new RemoveSelfNode(data, slots),
            AbilityNodeKind.ResetAttack => new ResetAttackNode(data, slots),
            AbilityNodeKind.Damage => new DamageNode(data, slots),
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
                GraphScope.Ability or GraphScope.WindupEnd or GraphScope.DashHit or GraphScope.ChannelTick => typeof(AbilityContext),
                GraphScope.Projectile or GraphScope.ProjectileHit => typeof(ProjectileContext),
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

    internal sealed class SequenceNode : GraphNode
    {
        internal SequenceNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        internal override bool Execute(GraphContext context)
        {
            foreach (var child in Children)
            {
                if (!child.Execute(context))
                {
                    return false;
                }
            }
            return true;
        }
    }

    internal sealed class SelectorNode : GraphNode
    {
        internal SelectorNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        internal override bool Execute(GraphContext context)
        {
            foreach (var child in Children)
            {
                if (child.Execute(context))
                {
                    return true;
                }
            }
            return false;
        }
    }

    internal sealed class ParallelNode : GraphNode
    {
        internal ParallelNode(AbilityNodeDefinition data) : base(data, 1, 128) { }

        // 本步启动全部分支，任何一支失败也不短路。写入顺序由子节点连线决定，发出的弹道独立运行。
        internal override bool Execute(GraphContext context)
        {
            bool success = true;
            foreach (var child in Children)
            {
                success &= child.Execute(context);
            }
            return success;
        }
    }

    internal abstract class ExpressionNode : GraphNode
    {
        protected readonly GraphExpression Expression;
        protected ExpressionNode(AbilityNodeDefinition data, GraphSlots slots, int children = 0)
            : base(data, children, children) => Expression = new GraphExpression(data.Expression, slots);
    }

    internal sealed class BranchNode : ExpressionNode
    {
        internal BranchNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots, 2) { }
        internal override bool Execute(GraphContext context) => Expression.TryEvaluate(context, out var condition) &&
            Children[condition != 0 ? 0 : 1].Execute(context);
    }

    internal sealed class LoopNode : ExpressionNode
    {
        internal LoopNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots, 1)
        {
            if (data.Limit is < 1 or > 64)
            {
                throw new InvalidDataException("循环上限应为 1～64。");
            }
        }

        internal override bool Execute(GraphContext context)
        {
            for (int i = 0; i < Data.Limit; ++i)
            {
                if (!Expression.TryEvaluate(context, out var condition))
                {
                    return false;
                }
                if (condition == 0)
                {
                    break;
                }
                if (!Children[0].Execute(context))
                {
                    return false;
                }
            }
            return true;
        }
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

    internal sealed class CreateBuffNode : GraphNode
    {
        private readonly GraphInputs _inputs;
        private readonly Func<GraphContext, GraphValue> _owner;

        internal CreateBuffNode(AbilityNodeDefinition data, GraphSlots slots) : base(data)
        {
            if (slots.Scope is not (GraphScope.WindupEnd or GraphScope.Projectile or GraphScope.ProjectileHit or GraphScope.DashHit or GraphScope.WallHit))
            {
                throw new InvalidDataException("请在提交、弹道、冲锋命中或撞墙事件中创建 Buff。");
            }
            if (data.Buff.Control == BattleStatusKind.Knockback &&
                (slots.Scope != GraphScope.DashHit || !data.BindToAction || data.Source != "HitTarget"))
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
            var graph = new BuffGraph(this, context.Cast, owner.Id, inputs);
            context.Battle.GetSystem<BattleSettlementSystem>().Enqueue(owner, graph);
            return true;
        }
    }

    internal sealed class CreateProjectileNode : GraphNode<AbilityContext>
    {
        internal GraphNode OnLaunch, OnHit, OnDestroy;
        private readonly GraphInputs _inputs;

        internal CreateProjectileNode(AbilityNodeDefinition data, GraphSlots slots, bool directional) : base(data, slots)
        {
            if (slots.Scope != GraphScope.WindupEnd)
            {
                throw new InvalidDataException("请在技能前摇结束入口创建弹道。");
            }
            if (data.ProjectileType == ProjectileType.Tracking)
            {
                if (data.Speed <= 0 || data.Range != 0 || data.Width != 0 || data.OnHit == 0 ||
                    (data.BounceRadius > 0 ? data.Limit is < 2 or > BattleSeat.Capacity : data.Limit != 0))
                {
                    throw new InvalidDataException("Tracking 需要正弹速和 OnHit，射程与宽度为零。弹射半径和命中上限须一起配置，上限含首个目标。");
                }
            }
            else if (!directional || data.Speed <= 0 || data.Range <= 0 || data.Width.Raw < 2 || data.Limit is < 1 or > BattleSeat.Capacity)
            {
                throw new InvalidDataException("直线弹需要方向目标、正射程、有效宽度、正弹速与 1～10 个命中名额。");
            }
            _inputs = new GraphInputs(data, slots);
        }

        protected override bool Execute(AbilityContext context) =>
            _inputs.TryCapture(context, out var inputs) &&
            context.Battle.GetSystem<BattleProjectileSystem>().CreateProjectile(context, this, inputs);
    }

    // 施法时保留落点和本次上下文，所有单位完成移动后才按中心距离选敌。
    internal sealed class CircleNode : GraphNode<AbilityContext>
    {
        private readonly Action<GraphContext, GraphValue> _output;

        internal CircleNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots, 1)
        {
            if (slots.Scope is not (GraphScope.WindupEnd or GraphScope.ChannelTick))
            {
                throw new InvalidDataException("范围查询需要前摇结束或引导 OnTick 入口。");
            }
            _output = slots.Output(data.Output, AbilityVariableType.Target);
        }

        protected override bool Execute(AbilityContext context)
        {
            context.Battle.GetSystem<BattleAreaSystem>().Enqueue(this, context);
            return true;
        }

        internal void Resolve(AbilityContext context)
        {
            var center = context.Spec.Ability.TargetType == AbilityTargetType.Self ? context.Caster.Transform.Position : context.Target.Vector;
            var query = new BattleTargetQuery(context.Caster.Id, center,
                context.Spec.Ability.Shape.Radius, BattleTargetRelation.Enemy);
            foreach (var entity in context.Battle.GetSystem<BattleEntitySystem>().Entities)
            {
                if (entity is not BattleHero hero ||
                    !BattleTargetRules.TryGetCandidateDistance(context.Caster, hero, query, out _))
                {
                    continue;
                }
                _output(context, new GraphValue(hero.Id));
                context.Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, hero.Id, 0,
                    context.Caster.Id, context.Instance.ActionSequence, context.Spec.Slot, hero.Transform.Position, abilityId: context.Spec.AbilityId));
                Children[0].Execute(context);
            }
        }
    }

    internal sealed class ChannelNode : GraphNode<AbilityContext>
    {
        internal GraphNode OnStart, OnTick, OnComplete, OnInterrupt;
        internal readonly FixedPoint Duration;

        internal ChannelNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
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

        protected override bool Execute(AbilityContext context)
        {
            var action = context.Caster.Action;
            action.ChangePhase(AbilityPhase.Channeling, context.Battle.Time, Duration, action.Current.Point);
            OnStart?.Execute(context);
            return true;
        }

        internal void Advance(AbilityContext context, FixedPoint now)
        {
            // 从出手时刻计算每一跳的截止时间，避免逐次取整累积误差。
            if (now < context.Origin.CommitTime + Data.TickInterval * (context.ChannelTicks + 1))
            {
                return;
            }
            ++context.ChannelTicks;
            OnTick.Execute(context);
            if (context.ChannelTicks == Data.TickCount)
            {
                OnComplete?.Execute(context);
                AbilityInstanceHandler.Recover(context.Caster, context.Instance, now);
            }
        }
    }

    internal sealed class DashNode : GraphNode<AbilityContext>
    {
        internal GraphNode OnStart, OnHit;

        internal DashNode(AbilityNodeDefinition data, GraphSlots slots, bool directional) : base(data, slots, 0, 1)
        {
            if (!directional || slots.Scope != GraphScope.WindupEnd || data.Speed <= 0 || data.Children.Length == 0 && data.OnHit == 0)
            {
                throw new InvalidDataException("Dash 需要方向目标、正位移速度和前摇结束入口，至少连接 OnLand 或 OnHit。");
            }
        }

        internal static bool TryEndpoint(BattleHero hero, FixedVector2 direction, FixedPoint range, out FixedVector2 end)
        {
            var start = hero.Transform.Position;
            var query = hero.Battle.GetSystem<BattleNavigationSystem>().Query(hero.Definition.PathingRadius);
            end = start + direction * range;
            if (!query.TraceSegment(new NavPoint(start), new NavPoint(end), out var hit))
            {
                end = hit.Position.Position;
            }
            return end != start;
        }

        protected override bool Execute(AbilityContext context)
        {
            var hero = context.Caster;
            var duration = FixedVector2.Distance(hero.Transform.Position, context.DashEnd) / Data.Speed;
            hero.Action.ChangePhase(AbilityPhase.Dashing, context.Battle.Time,
                FixedMath.Max(duration, FixedPoint.FromRatio(1, BattleInstance.FrameRate)), context.DashEnd);
            OnStart?.Execute(context);
            return true;
        }

        internal void Land(AbilityContext context)
        {
            if (Children.Length != 0)
            {
                Children[0].Execute(context);
            }
        }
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

    internal sealed class AddBasicAttackOverrideNode : GraphNode<BuffContext>
    {
        internal AddBasicAttackOverrideNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.BuffRemove)
            {
                throw new InvalidDataException("OnRemove 中的 Buff 已经移除，不能再添加普攻覆盖。");
            }
        }

        protected override bool Execute(BuffContext context) =>
            context.Instance.AddBasicAttackOverride(Data.AbilityId);
    }

    internal sealed class RemoveBasicAttackOverrideNode : GraphNode<BuffContext>
    {
        internal RemoveBasicAttackOverrideNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.BuffRemove)
            {
                throw new InvalidDataException("进入 OnRemove 前已撤销普攻覆盖，不能再执行 RemoveBasicAttackOverride。");
            }
        }

        protected override bool Execute(BuffContext context) => context.Instance.TryRemoveBasicAttackOverride();
    }

    internal sealed class AddModifierNode : GraphNode<BuffContext>
    {
        private readonly BattleAttributeId _attribute;
        private readonly BattleModifierOp _operation;
        private readonly GraphExpression _magnitude;

        internal AddModifierNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.BuffRemove)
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
            if (slots.Scope == GraphScope.BuffRemove)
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

    internal sealed class RemoveSelfNode : GraphNode<BuffContext>
    {
        internal RemoveSelfNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.BuffRemove)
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

    internal sealed class AddShieldNode : GraphNode<BuffContext>
    {
        private readonly BattleShieldType _type;
        private readonly GraphExpression _amount;
        internal GraphNode OnAbsorb, OnBreak;

        internal AddShieldNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope != GraphScope.BuffApply)
            {
                throw new InvalidDataException("AddShield 需要 Buff 图的 OnApply 入口。");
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
            buff.ShieldHandle = buff.Owner.Shield.Add(context.Origin, _type, amount.ToInt(), buff.End);
            buff.ShieldNode = this;
            return true;
        }
    }

    internal sealed class DamageNode : ExpressionNode
    {
        private static readonly BattleTagContainer ReflectTags = new(BattleTags.Damage_Derived_Reflect);
        private readonly bool _reflect;
        private static readonly BattleTagContainer SkillTags = new(BattleTags.Damage_Source_Ability);
        private static readonly BattleTagContainer AttackTags = new(BattleTags.Damage_Source_BasicAttack);
        private readonly Func<GraphContext, GraphValue> _input;
        private readonly BattleDamageType _type;

        internal DamageNode(AbilityNodeDefinition data, GraphSlots slots) : base(data, slots)
        {
            if (slots.Scope == GraphScope.Ability)
            {
                throw new InvalidDataException("施法动作的伤害需要在提交、冲锋命中或引导 OnTick 中触发。");
            }
            _reflect = slots.Scope == GraphScope.ShieldAbsorb;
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
            if (context is AbilityContext attack && attack.Spec.Ability.AttackType == BasicAttackType.Melee)
            {
                context.Battle.Events.Add(new BattleEvent(BattleEventType.SkillHit, target.Id, 0, attack.Caster.Id,
                    attack.Instance.ActionSequence, attack.Spec.Slot, target.Transform.Position, abilityId: attack.Spec.AbilityId));
            }
            bool basic = context is not BuffContext && context.Cast.Spec.Slot == AbilitySlot.BasicAttack;
            var tags = _reflect ? ReflectTags : basic ? AttackTags : SkillTags;
            FixedVector2 incoming = default;
            if (context is ProjectileContext shot)
            {
                incoming = -shot.TravelDirection;
            }
            else if (basic)
            {
                FixedVector2.TryNormalize(context.Caster.Transform.Position - target.Transform.Position, out incoming);
            }
            var request = new BattleDamageRequest(context.Origin, target.Id, _type, amount, Data.Penetration, tags, incoming);
            context.Battle.GetSystem<BattleSettlementSystem>().Enqueue(request);
            return true;
        }
    }
}
