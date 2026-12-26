using System;
using System.Collections.Generic;
using System.IO;
using FixedNumerics;

namespace Moba.Battle
{
    public enum AbilityCallback
    {
        AbilityInitSeq, AbilityWindupStartSeq, AbilityWindupEndSeq, AbilityRecoveryStartSeq, AbilityRecoveryEndSeq, AbilityAbortSeq
    }

    public enum AbilityVariableType { Number, Vector, Target }

    public readonly struct AbilityVariableDefinition
    {
        public readonly string Name;
        public readonly AbilityVariableType Type;

        public AbilityVariableDefinition(string name, AbilityVariableType type)
        {
            Name = name;
            Type = type;
        }
    }

    // 图加载时一次性解析变量名，所有类型共用声明顺序和同一套索引。
    internal sealed class AbilityVariableSlots
    {
        private readonly Dictionary<string, (int Index, AbilityVariableType Type)> _slots = new(StringComparer.Ordinal);

        internal AbilityVariableSlots(AbilityVariableDefinition[] variables)
        {
            if (variables.Length > 64) throw new InvalidDataException("局部变量总数不能超过 64。");
            for (int i = 0; i < variables.Length; ++i)
            {
                var variable = variables[i];
                string name = variable.Name;
                if (string.IsNullOrEmpty(name) || name.Length > 32 || char.IsDigit(name[0]) || _slots.ContainsKey(name))
                    throw new InvalidDataException($"变量「{name}」无效或重复。");
                foreach (char ch in name)
                    if (!(char.IsLetterOrDigit(ch) || ch == '_')) throw new InvalidDataException($"变量「{name}」包含非法字符。");
                if (!Enum.IsDefined(typeof(AbilityVariableType), variable.Type)) throw new InvalidDataException($"变量「{name}」类型无效。");
                _slots.Add(name, (i, variable.Type));
            }
        }

        internal int Require(string name, AbilityVariableType type)
        {
            if (name == null || !_slots.TryGetValue(name, out var slot)) throw new InvalidDataException($"未声明 {type} 变量「{name}」。");
            if (slot.Type != type) throw new InvalidDataException($"变量「{name}」为 {slot.Type}，此处需要 {type}。");
            return slot.Index;
        }
    }

    public enum AbilityNodeKind
    {
        Sequence, Selector, Parallel, Branch, Loop, Condition,
        Set, GetTarget, ReadAttribute, ReadPosition, VectorLength, LaunchLinear, Damage
    }

    public enum AbilityTargetSource { Caster, Target1, Target2, Hit, NearestEnemy, NearestAlly }

    /// <summary>节点只保存执行参数。坐标和编辑器选择不参与对局摘要。</summary>
    public sealed class AbilityNodeDefinition
    {
        internal readonly int Id, Limit, Penetration, OnLaunch, OnHit, OnDestroy;
        internal readonly AbilityNodeKind Kind;
        internal readonly FixedPoint Speed;
        internal readonly int[] Children;
        internal readonly string Output, Source, Attribute, Expression, DamageType;

        internal static T Parse<T>(string text) where T : struct, Enum
        {
            if (!Enum.TryParse<T>(text, out var value) || Enum.GetName(typeof(T), value) != text)
                throw new InvalidDataException($"未知的 {typeof(T).Name} 值「{text}」。");
            return value;
        }

        public AbilityNodeDefinition(int id, string type, int[] children, string output, string source, string attribute,
            string expression, int limit, FixedPoint speed, string damageType, int penetration, int onLaunch, int onHit, int onDestroy)
        {
            Id = id;
            Kind = Parse<AbilityNodeKind>(type);
            Children = children == null ? Array.Empty<int>() : (int[])children.Clone();
            Output = output;
            Source = source;
            Attribute = attribute;
            Expression = expression;
            Limit = limit;
            Speed = speed;
            DamageType = damageType;
            Penetration = penetration;
            OnLaunch = onLaunch;
            OnHit = onHit;
            OnDestroy = onDestroy;
        }
    }

    /// <summary>按技能编译一次。回调序列按声明顺序执行，可复用其他分支的子图。</summary>
    public sealed class AbilityGraphDefinition
    {
        private readonly AbilityNode[][] _sequences;
        private readonly AbilityVariableDefinition[] _variables;
        private readonly AbilityNodeDefinition[] _nodes;
        internal FixedPoint MaxLinearSpeed { get; }
        internal ReadOnlySpan<AbilityVariableDefinition> Variables => _variables;
        internal ReadOnlySpan<AbilityNode> Sequence(AbilityCallback entry) => _sequences[(int)entry];

        public AbilityGraphDefinition(AbilityVariableDefinition[] variables, int[][] sequences, AbilityNodeDefinition[] nodes, bool directional)
        {
            _variables = (AbilityVariableDefinition[])variables.Clone();
            var slots = new AbilityVariableSlots(_variables);
            _nodes = (AbilityNodeDefinition[])nodes.Clone();
            Array.Sort(_nodes, (a, b) => a.Id.CompareTo(b.Id));
            var byId = new Dictionary<int, AbilityNode>();
            foreach (var data in _nodes)
            {
                if (data.Id <= 0 || byId.ContainsKey(data.Id)) throw new InvalidDataException($"节点 ID {data.Id} 无效或重复。");
                AbilityNode node;
                try { node = AbilityNode.Create(data, slots, directional); }
                catch (InvalidDataException ex) { throw new InvalidDataException($"节点 {data.Id} ({data.Kind})：{ex.Message}", ex); }
                if (data.Kind == AbilityNodeKind.LaunchLinear) MaxLinearSpeed = FixedMath.Max(MaxLinearSpeed, data.Speed);
                byId.Add(data.Id, node);
                if (node is not LaunchLinearNode && (data.OnLaunch != 0 || data.OnHit != 0 || data.OnDestroy != 0))
                    throw new InvalidDataException($"节点 {data.Id} 不支持弹道事件。");
            }
            if (sequences[(int)AbilityCallback.AbilityWindupEndSeq] is not { Length: > 0 })
                throw new InvalidDataException("请在 AbilityGraphConfig 的 AbilityWindupEndSeq 序列中连接技能效果。");
            var seen = new HashSet<int>();
            var stack = new HashSet<int>();
            int budget = 0;

            AbilityNode Resolve(int from, int id)
            {
                if (!byId.TryGetValue(id, out var child))
                    throw new InvalidDataException($"节点 {from} 指向不存在的节点 {id}。");
                return child;
            }

            void Link(AbilityNode n, Scope scope, int multiplier)
            {
                var data = n.Data;
                if (!stack.Add(data.Id)) throw new InvalidDataException($"节点 {data.Id} 形成环，请使用 Loop。");
                seen.Add(data.Id);
                budget += multiplier;
                if (budget > 512 || stack.Count > 32) throw new InvalidDataException("图超过 512 次访问或 32 层深度。");
                if (n is GetTargetNode && data.Source == nameof(AbilityTargetSource.Hit) && scope != Scope.Hit)
                    throw new InvalidDataException("Hit 目标仅在发射节点的 OnHit 子流程中可用。");
                if (n is DamageNode && scope == Scope.Lifecycle)
                    throw new InvalidDataException("伤害只能在前摇结束入口或弹道事件中结算。");
                if (n is LaunchLinearNode launch)
                {
                    if (scope != Scope.WindupEnd) throw new InvalidDataException("请在前摇结束入口发射弹道。");
                    AbilityNode Callback(int id, Scope source)
                    {
                        if (id == 0) return null;
                        var child = Resolve(data.Id, id);
                        Link(child, source, multiplier);
                        return child;
                    }
                    launch.OnLaunch = Callback(data.OnLaunch, Scope.Projectile);
                    launch.OnHit = Callback(data.OnHit, Scope.Hit);
                    launch.OnDestroy = Callback(data.OnDestroy, Scope.Projectile);
                }
                for (int i = 0; i < n.Children.Length; ++i)
                {
                    var child = Resolve(data.Id, data.Children[i]);
                    n.Children[i] = child;
                    Link(child, scope, n is LoopNode ? multiplier * data.Limit : multiplier);
                }
                stack.Remove(data.Id);
            }
            _sequences = new AbilityNode[sequences.Length][];
            for (int i = 0; i < sequences.Length; ++i)
            {
                var ids = sequences[i] ?? Array.Empty<int>();
                var callback = (AbilityCallback)i;
                var sequence = _sequences[i] = new AbilityNode[ids.Length];
                for (int j = 0; j < ids.Length; ++j)
                {
                    if (!byId.TryGetValue(ids[j], out var child))
                        throw new InvalidDataException($"{callback} 指向不存在的节点 {ids[j]}。");
                    sequence[j] = child;
                    Link(child, callback == AbilityCallback.AbilityWindupEndSeq ? Scope.WindupEnd : Scope.Lifecycle, 1);
                }
            }
            if (seen.Count != nodes.Length) throw new InvalidDataException("存在未连接到入口的节点。");
        }

        private enum Scope { Lifecycle, WindupEnd, Projectile, Hit }

        internal void Hash(Action<long> add)
        {
            void Text(string s)
            {
                add(s?.Length ?? 0);
                if (s != null) foreach (char c in s) add(c);
            }
            add(_variables.Length);
            foreach (var variable in _variables)
            {
                Text(variable.Name);
                add((int)variable.Type);
            }
            foreach (var sequence in _sequences)
            {
                add(sequence.Length);
                foreach (var node in sequence) add(node.Data.Id);
            }
            add(_nodes.Length);
            foreach (var n in _nodes)
            {
                add(n.Id);
                add((int)n.Kind);
                add(n.Children.Length);
                foreach (int child in n.Children) add(child);
                Text(n.Output);
                Text(n.Source);
                Text(n.Attribute);
                Text(n.Expression);
                Text(n.DamageType);
                add(n.Speed.Raw);
                add(n.Limit);
                add(n.Penetration);
                add(n.OnLaunch);
                add(n.OnHit);
                add(n.OnDestroy);
            }
        }
    }
}
