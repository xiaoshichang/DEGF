using System;
using System.IO;

namespace Moba.Battle
{
    /// <summary>图节点按技能定义共享。定制节点只保存参数和变量索引，执行状态必须写入 graph.Context。</summary>
    internal abstract class AbilityNode
    {
        internal readonly AbilityNodeDefinition Data;
        internal readonly AbilityNode[] Children;

        protected AbilityNode(AbilityNodeDefinition data, int min = 0, int max = 0)
        {
            Data = data;
            if (data.Children.Length < min || data.Children.Length > max)
                throw new InvalidDataException($"需要 {min}～{max} 条子节点连线。");
            Children = new AbilityNode[data.Children.Length];
        }

        internal abstract bool Execute(AbilityGraph graph);

        internal static AbilityNode Create(AbilityNodeDefinition data, AbilityVariableSlots slots, bool directional) => data.Kind switch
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
            AbilityNodeKind.LaunchLinear => new LaunchLinearNode(data, directional),
            AbilityNodeKind.Damage => new DamageNode(data, slots),
            _ => throw new InvalidDataException($"未注册的节点 {data.Kind}。")
        };
    }

    internal sealed class SequenceNode : AbilityNode
    {
        internal SequenceNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        internal override bool Execute(AbilityGraph graph)
        {
            foreach (var child in Children) if (!child.Execute(graph)) return false;
            return true;
        }
    }

    internal sealed class SelectorNode : AbilityNode
    {
        internal SelectorNode(AbilityNodeDefinition data) : base(data, 1, 128) { }
        internal override bool Execute(AbilityGraph graph)
        {
            foreach (var child in Children) if (child.Execute(graph)) return true;
            return false;
        }
    }

    internal sealed class ParallelNode : AbilityNode
    {
        internal ParallelNode(AbilityNodeDefinition data) : base(data, 1, 128) { }

        // 本步启动全部分支，任何一支失败也不短路。写入顺序由子节点连线决定，发出的弹道独立运行。
        internal override bool Execute(AbilityGraph graph)
        {
            bool success = true;
            foreach (var child in Children) success &= child.Execute(graph);
            return success;
        }
    }

    internal abstract class ExpressionNode : AbilityNode
    {
        protected readonly AbilityExpression Expression;
        protected ExpressionNode(AbilityNodeDefinition data, AbilityVariableSlots slots, int children = 0)
            : base(data, children, children) => Expression = new AbilityExpression(data.Expression, slots);
    }

    internal sealed class BranchNode : ExpressionNode
    {
        internal BranchNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data, slots, 2) { }
        internal override bool Execute(AbilityGraph graph) => Expression.TryEvaluate(graph.Context.Locals, out var condition) &&
            Children[condition != 0 ? 0 : 1].Execute(graph);
    }

    internal sealed class LoopNode : ExpressionNode
    {
        internal LoopNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data, slots, 1)
        {
            if (data.Limit is < 1 or > 64) throw new InvalidDataException("循环上限应为 1～64。");
        }

        internal override bool Execute(AbilityGraph graph)
        {
            for (int i = 0; i < Data.Limit; ++i)
            {
                if (!Expression.TryEvaluate(graph.Context.Locals, out var condition)) return false;
                if (condition == 0) break;
                if (!Children[0].Execute(graph)) return false;
            }
            return true;
        }
    }

    internal sealed class ConditionNode : ExpressionNode
    {
        internal ConditionNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data, slots) { }
        internal override bool Execute(AbilityGraph graph) => Expression.TryEvaluate(graph.Context.Locals, out var result) && result != 0;
    }

    internal sealed class SetNumberNode : ExpressionNode
    {
        private readonly int _output;
        internal SetNumberNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data, slots) =>
            _output = slots.Require(data.Output, AbilityVariableType.Number);

        internal override bool Execute(AbilityGraph graph)
        {
            if (!Expression.TryEvaluate(graph.Context.Locals, out var value)) return false;
            graph.Context.Locals[_output].Number = value;
            return true;
        }
    }

    internal sealed class GetTargetNode : AbilityNode
    {
        private readonly AbilityTargetSource _source;
        private readonly int _output;

        internal GetTargetNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data)
        {
            _source = AbilityNodeDefinition.Parse<AbilityTargetSource>(data.Source);
            _output = slots.Require(data.Output, AbilityVariableType.Target);
        }

        internal override bool Execute(AbilityGraph graph)
        {
            var id = graph.Context.Find(_source);
            graph.Context.Locals[_output].Target = id;
            return id.IsValid;
        }
    }

    internal sealed class ReadAttributeNode : AbilityNode
    {
        private readonly int _input, _output;
        private readonly BattleAttributeId _attribute;

        internal ReadAttributeNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data)
        {
            _attribute = AbilityNodeDefinition.Parse<BattleAttributeId>(data.Attribute);
            _input = slots.Require(data.Source, AbilityVariableType.Target);
            _output = slots.Require(data.Output, AbilityVariableType.Number);
        }

        internal override bool Execute(AbilityGraph graph)
        {
            if (!graph.Context.Resolve(_input, out var subject)) return false;
            graph.Context.Locals[_output].Number = AbilityContext.Read(subject.Attributes, _attribute);
            return true;
        }
    }

    internal sealed class ReadPositionNode : AbilityNode
    {
        private readonly int _input, _output;

        internal ReadPositionNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data)
        {
            _input = slots.Require(data.Source, AbilityVariableType.Target);
            _output = slots.Require(data.Output, AbilityVariableType.Vector);
        }

        internal override bool Execute(AbilityGraph graph)
        {
            if (!graph.Context.Resolve(_input, out var subject)) return false;
            graph.Context.Locals[_output].Vector = subject.Transform.Position;
            return true;
        }
    }

    internal sealed class VectorLengthNode : AbilityNode
    {
        private readonly int _input, _output;

        internal VectorLengthNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data)
        {
            _input = slots.Require(data.Source, AbilityVariableType.Vector);
            _output = slots.Require(data.Output, AbilityVariableType.Number);
        }

        internal override bool Execute(AbilityGraph graph)
        {
            var locals = graph.Context.Locals;
            locals[_output].Number = locals[_input].Vector.Length;
            return true;
        }
    }

    internal sealed class LaunchLinearNode : AbilityNode
    {
        internal AbilityNode OnLaunch, OnHit, OnDestroy;

        internal LaunchLinearNode(AbilityNodeDefinition data, bool directional) : base(data)
        {
            if (!directional || data.Speed <= 0 || data.Limit is < 1 or > BattleSeat.Capacity)
                throw new InvalidDataException("直线弹需要方向目标、有效宽度、正弹速与 1～10 个命中名额。");
        }

        internal override bool Execute(AbilityGraph graph)
        {
            if (!graph.Context.Caster.Battle.GetSystem<BattleProjectileSystem>().LaunchLinear(graph, this)) return false;
            OnLaunch?.Execute(graph);
            return true;
        }

        internal void Hit(AbilityGraph graph, BattleEntityId target)
        {
            graph.Context.Hit = target;
            try { OnHit?.Execute(graph); }
            finally { graph.Context.Hit = default; }
        }
    }

    internal sealed class DamageNode : ExpressionNode
    {
        private static readonly BattleTagContainer Tags = new(BattleTags.Damage_Source_Ability);
        private readonly int _input;
        private readonly BattleDamageType _type;

        internal DamageNode(AbilityNodeDefinition data, AbilityVariableSlots slots) : base(data, slots)
        {
            _input = slots.Require(data.Source, AbilityVariableType.Target);
            _type = AbilityNodeDefinition.Parse<BattleDamageType>(data.DamageType);
            if (data.Penetration < 0) throw new InvalidDataException("穿透不能为负数。");
        }

        internal override bool Execute(AbilityGraph graph)
        {
            var context = graph.Context;
            if (!Expression.TryEvaluate(context.Locals, out var amount) || amount <= 0 || amount > int.MaxValue ||
                !context.Resolve(_input, out var target) || !target.Life.IsAlive || !BattleTargetRules.IsEnemy(context.Caster, target)) return false;
            var request = new BattleDamageRequest(context.Origin, target.Id, _type, amount, Data.Penetration, Tags);
            context.Caster.Battle.GetSystem<BattleSettlementSystem>().Enqueue(request);
            return true;
        }
    }
}
