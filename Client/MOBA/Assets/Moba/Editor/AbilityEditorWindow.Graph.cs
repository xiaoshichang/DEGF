using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;

namespace Moba.Editor
{
    public abstract class GraphEditorWindow : EditorWindow
    {
        private Vector2 _graphPan;
        internal readonly EditorColumns Columns = new();
        private int _selectedNode;
        private float _graphZoom = 1;
        private Vector2 _dragStart, _dragOffset;
        private Outlet _dragPort;
        private bool _pullInput, _zooming;
        protected static string DataRoot => HeroEditorWindow.DataRoot;
        protected virtual AbilityConfig Skill => null;
        protected virtual BuffConfig Buff => null;
        protected abstract void SetDirty(bool dirty);
        protected abstract string ValidateDraft();

        protected SortedList<int, BuffConfig> Buffs { get; private set; } = new();
        protected Dictionary<int, BuffGraphDefinition> BuffDefinitions { get; private set; }
        protected SkillObjectDefinitions Objects { get; private set; }
        protected string ReferenceError { get; private set; }

        protected void ReadGraphReferences()
        {
            try
            {
                Buffs = BuffConfigLoader.LoadAll(DataRoot);
                BuffDefinitions = BuffConfig.CompileAll(Buffs);
                Objects = SkillObjectDefinitions.Load(DataRoot);
                ReferenceError = null;
            }
            catch (Exception ex)
            {
                ReferenceError = ex.Message;
            }
        }

        private AbilityGraphConfig _emptyGraph = new();
        private BuffGraphConfig _emptyBuffGraph = new();
        private AbilityGraphConfig Graph => Skill.Graph ?? _emptyGraph;
        private BuffGraphConfig Effect => Buff.Graph ?? _emptyBuffGraph;
        private ref AbilityNodeConfig[] Nodes => ref (Buff == null ? ref Graph.Nodes : ref Effect.Nodes);
        private ref AbilityVariableConfig[] Variables => ref (Buff == null ? ref Graph.Variables : ref Effect.Variables);
        private static readonly string[] SkillEvents = Enum.GetNames(typeof(AbilityCallback));
        private static readonly string[] BuffEvents = Enum.GetNames(typeof(BuffCallback))
            .Select(name => name.Substring(0, name.Length - 3))
            .Select(name => name.StartsWith("Buff", StringComparison.Ordinal) ? "On" + name.Substring(4) : name).ToArray();
        private string[] Callbacks => Buff == null ? SkillEvents : BuffEvents;
        private string GraphTitle => Buff == null ? nameof(AbilityGraphConfig) : nameof(BuffGraphConfig);

        private ref int[] Sequence(int index)
        {
            if (Buff != null)
            {
                return ref Effect.Sequence((BuffCallback)index);
            }
            return ref Graph.Sequence((AbilityCallback)index);
        }

        // Unity 的 EnumPopup 会拆开复合名称，技能配置直接使用持久化枚举名。
        protected static string EnumName(GUIContent label, Type type, string current, params GUILayoutOption[] options)
        {
            string[] names = Enum.GetNames(type);
            if (type == typeof(BuffLifetimeBinding)) names = names.Where(n => n != nameof(BuffLifetimeBinding.Ability)).ToArray();
            int index = current == null ? 0 : Array.IndexOf(names, current);
            int next = label == null ? EditorGUILayout.Popup(index, names, options)
                : EditorGUILayout.Popup(label, index, names.Select(name => new GUIContent(name)).ToArray(), options);
            return names[next];
        }

        protected static T EnumField<T>(string label, T value, params GUILayoutOption[] options) where T : struct, Enum =>
            Enum.Parse<T>(EnumName(label == null ? null : new GUIContent(label, typeof(T).Name), typeof(T), value.ToString(), options));

        // 反射只在首次遇到该节点类型时执行。面板、卡片占位符和事件端口共用字段定义。
        private sealed class NodeSchema
        {
            internal readonly List<(FieldInfo Field, NodeFieldAttribute Options, GUIContent Label)> Fields = new();
            internal readonly List<(FieldInfo Field, string Hint)> Ports = new();
            internal bool HasChildren;

            internal NodeSchema(AbilityNodeKind kind)
            {
                foreach (var field in typeof(AbilityNodeConfig).GetFields(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (field.Name is nameof(AbilityNodeConfig.Id) or nameof(AbilityNodeConfig.Type)
                        or nameof(AbilityNodeConfig.X) or nameof(AbilityNodeConfig.Y))
                    {
                        continue;
                    }
                    var rules = field.GetCustomAttributes<NodeFieldAttribute>().ToArray();
                    var options = rules.Length == 0 ? new NodeFieldAttribute(field.Name)
                        : rules.FirstOrDefault(r => r.Kinds.Length == 0 || r.Kinds.Contains(kind));
                    if (options == null)
                    {
                        continue;
                    }
                    string key = field.GetCustomAttribute<DataMemberAttribute>()?.Name ?? field.Name;
                    string type = options.Choices?.Name ?? options.Variable?.ToString() ?? field.FieldType.Name;
                    Fields.Add((field, options, new GUIContent(key, $"{type} · {options.Label}")));
                    if (options.Port)
                    {
                        Ports.Add((field, options.Label));
                    }
                    if (field.Name == nameof(AbilityNodeConfig.Children))
                    {
                        HasChildren = true;
                    }
                }
            }
        }

        private static readonly Dictionary<AbilityNodeKind, NodeSchema> Schemas = new();
        private static NodeSchema Schema(AbilityNodeConfig node)
        {
            var kind = Kind(node);
            if (!Schemas.TryGetValue(kind, out var schema))
            {
                Schemas.Add(kind, schema = new NodeSchema(kind));
            }
            return schema;
        }

        protected void ResetGraphView()
        {
            _selectedNode = 0;
            _emptyGraph = new AbilityGraphConfig();
            _emptyBuffGraph = new BuffGraphConfig();
            _dragPort = null;
            Columns.ResetInspector();
            _graphPan = new Vector2(20, 20);
            _graphZoom = 1;
        }

        private AbilityNodeConfig FindNode(int id) => Nodes.FirstOrDefault(n => n.Id == id);
        protected static AbilityNodeKind Kind(AbilityNodeConfig n) => Enum.Parse<AbilityNodeKind>(n.Type);
        private static bool ReferencesBuff(AbilityNodeConfig node) =>
            Kind(node) is AbilityNodeKind.CreateLink or AbilityNodeKind.CreateBuff or AbilityNodeKind.ReadBuff or AbilityNodeKind.RemoveBuff;

        private static int[] Edges(AbilityNodeConfig n) => n.Children ?? Array.Empty<int>();
        protected static string NodeTitle(AbilityNodeConfig n) => $"#{n.Id:D2} [{n.Type}]";
        private static string EdgeText(int[] ids) => string.Join("  ", ids.Select(id => $"→ #{id:D2}"));

        protected void DrawPages(ref int tab, string[] tabs, int graphTab, Action main, Action inspector, Action<int> onTabChanged = null)
        {
            using var content = new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true));
            int next = GUILayout.Toolbar(tab, tabs);
            if (next != tab)
            {
                tab = next;
                Columns.ResetContent();
                onTabChanged?.Invoke(tab);
                GUIUtility.ExitGUI();
            }
            if (tab == graphTab)
            {
                DrawGraph();
                return;
            }
            using var row = new EditorGUILayout.HorizontalScope();
            Columns.Main(main);
            Columns.Inspector(position.width, inspector);
        }

        private void DrawGraph()
        {
            string error = ValidateDraft();
            if (error != null)
            {
                EditorGUILayout.HelpBox(error, MessageType.Warning);
            }
            using var row = new EditorGUILayout.HorizontalScope();
            var rect = GUILayoutUtility.GetRect(100, 100, GUILayout.ExpandHeight(true), GUILayout.ExpandWidth(true));
            GUI.BeginGroup(rect);
            DrawCanvas(new Rect(Vector2.zero, rect.size));
            GUI.EndGroup();
            Columns.Inspector(position.width, DrawGraphInspector);
        }

        private void DrawGraphInspector()
        {
            EditorGUI.BeginChangeCheck();
            if (FindNode(_selectedNode) is AbilityNodeConfig selected)
            {
                InspectNode(selected);
            }
            else
            {
                InspectGraph();
            }
            if (EditorGUI.EndChangeCheck())
            {
                SetDirty(true);
            }
        }

        private void SelectNode(int id)
        {
            if (id != _selectedNode)
            {
                Columns.ResetInspector();
            }
            _selectedNode = id;
        }

        private void GraphChanged()
        {
            if (Buff != null)
            {
                Buff.Graph = Effect;
            }
            else
            {
                Skill.Graph = Graph;
            }
            SetDirty(true);
            Repaint();
        }

        private void InspectGraph()
        {
            EditorGUILayout.LabelField(GraphTitle, EditorStyles.boldLabel);
            EditorGUILayout.LabelField("悬停回调名称或连线点，查看触发时机和参数。", EditorStyles.wordWrappedMiniLabel);
            if (Buff != null)
            {
                InspectParameters();
            }
            InspectDeclarations("variables", ref Variables);
        }

        protected void InspectParameters()
        {
            EditorGUILayout.HelpBox("参数通过 Input.名称 读取。留空表示创建时必填。数值使用常量，向量填写 x,y，目标选择施加者或持有者。", MessageType.None);
            InspectDeclarations("自定义参数", ref Effect.Inputs);
        }

        private void InspectDeclarations<T>(string label, ref T[] items, AbilityNodeConfig creator = null) where T : AbilityVariableConfig, new()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(label, EditorStyles.miniBoldLabel);
                if (GUILayout.Button("+", GUILayout.Width(28)))
                {
                    items ??= Array.Empty<T>();
                    ArrayUtility.Add(ref items, new T { Name = "" });
                    GraphChanged();
                    GUIUtility.ExitGUI();
                }
            }
            for (int i = 0; i < (items?.Length ?? 0); ++i)
            {
                var variable = items[i];
                using (new EditorGUILayout.HorizontalScope())
                {
                    variable.Name = EditorGUILayout.TextField(variable.Name, GUILayout.MinWidth(48));
                    variable.Type = EnumField(null, variable.Type, GUILayout.Width(86));
                    if (GUILayout.Button("−", GUILayout.Width(28)))
                    {
                        ArrayUtility.RemoveAt(ref items, i);
                        GraphChanged();
                        GUIUtility.ExitGUI();
                    }
                }
                if (variable is BuffInputConfig parameter)
                {
                    string value = parameter.Type == AbilityVariableType.Target
                        ? VariableChoice(new GUIContent("默认目标"), parameter.DefaultValue, new[] { "Caster", "Owner" })
                        : EditorGUILayout.TextField("默认值", parameter.DefaultValue ?? "");
                    parameter.DefaultValue = string.IsNullOrWhiteSpace(value) ? null : value;
                }
                if (variable is GraphInputConfig input)
                {
                    InspectInput(creator, input);
                }
            }
        }

        private void InspectInput(AbilityNodeConfig creator, GraphInputConfig input)
        {
            var choices = Choices(creator, input.Type, false);
            if (input.Type == AbilityVariableType.Number)
            {
                input.Value = EditorGUILayout.TextField("value", input.Value ?? "");
                string names = string.Join(", ", choices);
                if (names.Length > 0)
                {
                    EditorGUILayout.HelpBox("Number   " + names, MessageType.None);
                }
            }
            else
            {
                input.Value = VariableChoice(new GUIContent("value"), input.Value, choices);
            }
        }

        private void InspectBuffReference(AbilityNodeConfig node)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            var rect = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), new GUIContent("buffId"));
            bool known = Buffs.TryGetValue(node.BuffId, out var buff);
            if (GUI.Button(rect, known ? $"{buff.Id} · {buff.Name}" : "选择 Buff"))
            {
                var choices = Buffs.Values.Where(b => b.Id != Buff?.Id && !b.Passive);
                AbilityPicker.Show(rect, choices, node.BuffId, id =>
                {
                    if (id != node.BuffId)
                    {
                        node.BuffId = id;
                        node.Inputs = null;
                        GraphChanged();
                    }
                });
            }
            using (new EditorGUI.DisabledScope(!known))
            {
                if (GUILayout.Button("编辑", GUILayout.Width(48)))
                {
                    BuffEditorWindow.Open(node.BuffId);
                    GUIUtility.ExitGUI();
                }
            }
        }

        private void InspectBuffArguments(AbilityNodeConfig node)
        {
            if (!Buffs.TryGetValue(node.BuffId, out var buff))
            {
                return;
            }
            var parameters = buff.Graph?.Inputs ?? Array.Empty<BuffInputConfig>();
            var inputs = node.Inputs ?? Array.Empty<GraphInputConfig>();
            foreach (var p in parameters)
            {
                var current = inputs.FirstOrDefault(i => i.Name == p.Name && i.Type == p.Type);
                string hint = p.DefaultValue == null ? "必填" : $"默认 {p.DefaultValue}";
                bool pass = EditorGUILayout.ToggleLeft($"{p.Name}   ·   {p.Type}   ·   {hint}", current != null);
                if (pass != (current != null))
                {
                    node.Inputs = pass
                        ? inputs.Append(new GraphInputConfig
                        {
                            Name = p.Name, Type = p.Type, Value = p.Type == AbilityVariableType.Number ? p.DefaultValue : null
                        }).ToArray()
                        : inputs.Where(i => i != current).ToArray();
                    GraphChanged();
                    GUIUtility.ExitGUI();
                }
                if (current != null)
                {
                    InspectInput(node, current);
                }
            }
            foreach (var input in inputs.Where(i => !parameters.Any(p => p.Name == i.Name && p.Type == i.Type)))
            {
                if (GUILayout.Button($"移除失效参数 {input.Name} · {input.Type}"))
                {
                    node.Inputs = inputs.Where(i => i != input).ToArray();
                    GraphChanged();
                    GUIUtility.ExitGUI();
                }
            }
        }

        // 画布上的一条线对应原配置中的一个位置。顺序线从上一节点引出，实际仍属于原序列。
        private sealed class Outlet
        {
            internal AbilityNodeConfig Owner, From, To;
            internal int Callback;
            internal FieldInfo Event;
            internal string Hint;
            internal int Index;
            internal string Label;
            internal Vector2 Start, End;
            internal bool Serial => Owner == null || Kind(Owner) == AbilityNodeKind.Sequence;
            internal Color Tint => Event != null ? Color.yellow : From == null ? RootTint : Color.cyan;
        }

        private readonly List<Outlet> _outlets = new();
        private readonly Dictionary<int, float> _heights = new();
        private Vector2 RootSize => new(240, 62 + Callbacks.Length * 32);
        private Rect RootBox => new(_graphPan, RootSize * _graphZoom);
        private Rect Box(AbilityNodeConfig n) => new(new Vector2(n.X, n.Y) * _graphZoom + _graphPan, new Vector2(208, _heights[n.Id]) * _graphZoom);
        private Rect EditBuffRect(Rect card) => new(card.xMax - 71 * _graphZoom, card.y + 4 * _graphZoom, 66 * _graphZoom, 21 * _graphZoom);
        private Vector2 RootPort(int callback) => new(RootBox.xMax, RootBox.y + (70 + (int)callback * 32) * _graphZoom);
        private Vector2 Input(AbilityNodeConfig n) => new(Box(n).xMin, Box(n).y + 44 * _graphZoom);

        private void AddSequence(AbilityNodeConfig owner, int callback, int[] ids)
        {
            var from = owner;
            for (int i = 0; i <= (ids?.Length ?? 0); ++i)
            {
                var to = ids != null && i < ids.Length ? FindNode(ids[i]) : null;
                _outlets.Add(new Outlet
                {
                    Owner = owner, Callback = callback, Index = i, From = from, To = to,
                    Label = i == 0 && owner != null ? nameof(AbilityNodeKind.Sequence) : null
                });
                from = to;
            }
        }

        private void BuildPorts()
        {
            _outlets.Clear();
            _heights.Clear();
            for (int callback = 0; callback < Callbacks.Length; ++callback)
            {
                AddSequence(null, callback, Sequence(callback));
            }
            foreach (var n in Nodes)
            {
                if (Kind(n) == AbilityNodeKind.Sequence)
                {
                    AddSequence(n, default, Edges(n));
                }
            }

            foreach (var n in Nodes)
            {
                var kind = Kind(n);
                var schema = Schema(n);
                if (!_outlets.Any(p => p.From == n && p.Label == null))
                {
                    if (kind == AbilityNodeKind.Sequence)
                    {
                        _outlets.First(p => p.Owner == n && p.Index == 0).Label = null;
                    }
                    else
                    {
                        _outlets.Add(new Outlet { Owner = n, From = n, Index = -1 });
                    }
                }

                if (schema.HasChildren && kind != AbilityNodeKind.Sequence)
                {
                    var ids = Edges(n);
                    int count = kind switch
                    {
                        AbilityNodeKind.Branch => 2,
                        AbilityNodeKind.Loop or AbilityNodeKind.ForEachEnemyInCircle or AbilityNodeKind.ForEachEnemyInSector or AbilityNodeKind.Dash => 1,
                        _ => Math.Min(ids.Length + 1, 128)
                    };
                    for (int i = 0; i < count; ++i)
                    {
                        string label = kind switch
                        {
                            AbilityNodeKind.Branch => i == 0 ? "true" : "false",
                            AbilityNodeKind.Loop => nameof(AbilityNodeKind.Loop),
                            AbilityNodeKind.ForEachEnemyInCircle or AbilityNodeKind.ForEachEnemyInSector => "OnTarget",
                            AbilityNodeKind.Dash => "OnLand",
                            _ => i == ids.Length ? "+" : (i + 1).ToString()
                        };
                        _outlets.Add(new Outlet { Owner = n, From = n, Index = i, Label = label, To = i < ids.Length ? FindNode(ids[i]) : null });
                    }
                }
                foreach (var (field, hint) in schema.Ports)
                {
                    _outlets.Add(new Outlet { Owner = n, From = n, Event = field, Label = field.Name, Hint = hint, To = FindNode((int)field.GetValue(n)) });
                }
            }

            foreach (var port in _outlets)
            {
                if (port.From == null)
                {
                    port.Start = RootPort(port.Callback);
                }
            }
            foreach (var n in Nodes)
            {
                var origin = new Vector2(n.X, n.Y) * _graphZoom + _graphPan;
                var inputs = _outlets.Where(p => p.To == n).ToArray();
                int rows = 0;
                bool main = false;
                foreach (var port in _outlets.Where(p => p.From == n))
                {
                    if (port.Label == null && main)
                    {
                        port.Label = port.Owner == null ? Callbacks[port.Callback] : $"Sequence #{port.Owner.Id:D2}";
                    }
                    if (port.Label == null)
                    {
                        main = true;
                    }
                    port.Start = origin + new Vector2(208, port.Label == null ? 44 : 99 + 24 * rows++) * _graphZoom;
                }
                _heights[n.Id] = Mathf.Max(88 + rows * 24, 64 + (inputs.Length - 1) * 24);
                for (int i = 0; i < inputs.Length; ++i)
                {
                    inputs[i].End = origin + new Vector2(0, 44 + i * 24) * _graphZoom;
                }
            }
        }

        private ref int[] Links(Outlet port)
        {
            if (port.Owner == null)
            {
                return ref Sequence(port.Callback);
            }
            return ref port.Owner.Children;
        }

        private void Disconnect(Outlet port)
        {
            if (port.Event != null)
            {
                port.Event.SetValue(port.Owner, 0);
            }
            else
            {
                ref var ids = ref Links(port);
                if (port.Owner != null && Kind(port.Owner) == AbilityNodeKind.Branch)
                {
                    ids[port.Index] = 0;
                }
                else
                {
                    ArrayUtility.RemoveAt(ref ids, port.Index);
                }
            }
        }

        private void Connect(Outlet port, AbilityNodeConfig node)
        {
            if (port.Event != null)
            {
                port.Event.SetValue(port.Owner, node.Id);
            }
            else if (port.Index == -1)
            {
                // 单个事件或分支只有一个子节点槽。继续串联时用现有 Sequence 承载这段流程。
                var first = port.From;
                var sequence = AddNode(AbilityNodeKind.Sequence, new Vector2(first.X, first.Y - 130));
                sequence.Children = new[] { first.Id, node.Id };
                foreach (var input in _outlets.Where(p => p.To == first))
                {
                    if (input.Event != null)
                    {
                        input.Event.SetValue(input.Owner, sequence.Id);
                    }
                    else
                    {
                        Links(input)[input.Index] = sequence.Id;
                    }
                }
            }
            else
            {
                ref var ids = ref Links(port);
                ids ??= Array.Empty<int>();
                int index = port.Index;
                if (port.Serial)
                {
                    int previous = Array.IndexOf(ids, node.Id);
                    if (previous >= 0)
                    {
                        ArrayUtility.RemoveAt(ref ids, previous);
                        if (previous < index)
                        {
                            --index;
                        }
                    }
                    Array.Resize(ref ids, ids.Length + 1);
                    Array.Copy(ids, index, ids, index + 1, ids.Length - index - 1);
                }
                else if (index >= ids.Length)
                {
                    Array.Resize(ref ids, index + 1);
                }
                ids[index] = node.Id;
            }
        }

        private AbilityNodeConfig AddNode(AbilityNodeKind kind, Vector2 point)
        {
            var node = new AbilityNodeConfig
            {
                Id = Nodes.Length == 0 ? 1 : Nodes.Max(n => n.Id) + 1,
                Type = kind.ToString(), X = Mathf.RoundToInt(point.x), Y = Mathf.RoundToInt(point.y)
            };
            while (Nodes.Any(n => n.X == node.X && n.Y == node.Y)) { node.X += 26; node.Y += 26; }
            if (kind == AbilityNodeKind.GetTarget)
            {
                node.Source = nameof(GraphContext.Caster);
            }
            if (kind is AbilityNodeKind.ReadAttribute or AbilityNodeKind.AddModifier)
            {
                node.Attribute = nameof(BattleAttributeId.AttackDamage);
            }
            if (kind == AbilityNodeKind.AddModifier)
            {
                node.Operation = nameof(BattleModifierOp.AddBase);
            }
            if (kind == AbilityNodeKind.Damage)
            {
                node.DamageType = nameof(BattleDamageType.Physical);
            }
            if (kind == AbilityNodeKind.AddShield)
            {
                node.ShieldType = nameof(BattleShieldType.Universal);
            }
            if (kind == AbilityNodeKind.Loop)
            {
                node.Limit = 8;
            }
            if (kind == AbilityNodeKind.Blink)
            {
                node.Source = "CastVector";
            }
            if (kind is AbilityNodeKind.AddAbilityOverride or AbilityNodeKind.RemoveAbilityOverride)
            {
                node.Slot = nameof(AbilitySlot.BasicAttack);
            }
            if (kind == AbilityNodeKind.SpawnUnit)
            {
                node.Position = "CastVector";
                node.Duration = 15;
                node.MaxCount = 1;
                node.RemoveOnOwnerDeath = true;
            }
            if (kind is AbilityNodeKind.ReadBuff or AbilityNodeKind.RemoveBuff)
            {
                node.Source = Buff == null ? "Target1" : "HitTarget";
                if (kind == AbilityNodeKind.ReadBuff)
                {
                    node.Attribute = nameof(BuffAttribute.StackCount);
                }
            }
            if (kind == AbilityNodeKind.SetStacks)
            {
                node.Expression = "1";
            }
            if (kind == AbilityNodeKind.CheckTeam)
            {
                node.Source = Buff == null ? "AreaTarget" : "Owner";
                node.Team = nameof(BattleTargetRelation.Enemy);
            }
            if (kind == AbilityNodeKind.Cleanse)
            {
                node.Source = "Target1";
            }
            if (kind == AbilityNodeKind.Wait)
            {
                node.Duration = 0.2;
            }
            if (kind == AbilityNodeKind.Channel)
            {
                node.TickInterval = 0.4;
                node.TickCount = 6;
            }
            if (kind == AbilityNodeKind.Dash)
            {
                node.Speed = 20;
            }
            if (kind == AbilityNodeKind.CreateBuff)
            {
                node.Source = Buff == null ? nameof(GraphContext.Caster) : nameof(BuffContext.Owner);
            }
            ArrayUtility.Add(ref Nodes, node);
            return node;
        }

        private void NodeMenu(Vector2 mouse, Outlet source = null)
        {
            var menu = new GenericMenu();
            var point = (mouse - _graphPan) / _graphZoom;
            if (source == null)
            {
                menu.AddItem(new GUIContent("自动排列"), false, Arrange);
            }
            else
            {
                point.y -= 44;
            }
            if (RootBox.Contains(mouse))
            {
                point.x = RootSize.x + 60;
            }
            foreach (AbilityNodeKind kind in Enum.GetValues(typeof(AbilityNodeKind)))
            {
                if (Buff != null && kind is AbilityNodeKind.CreateLink or AbilityNodeKind.Wait or AbilityNodeKind.Channel or AbilityNodeKind.Dash or AbilityNodeKind.CreateProjectile
                    or AbilityNodeKind.ForEachEnemyInCircle or AbilityNodeKind.ForEachEnemyInSector or AbilityNodeKind.ResetCooldown or AbilityNodeKind.ResetAttack or AbilityNodeKind.CreateArea
                    or AbilityNodeKind.Cleanse or AbilityNodeKind.Blink)
                {
                    continue;
                }
                if (Buff == null && kind is AbilityNodeKind.AddBlock or AbilityNodeKind.Knockback or AbilityNodeKind.AddModifier or AbilityNodeKind.RemoveModifier or AbilityNodeKind.AddShield
                    or AbilityNodeKind.AddAbilityOverride or AbilityNodeKind.RemoveAbilityOverride or AbilityNodeKind.RemoveSelf or AbilityNodeKind.SetStacks)
                {
                    continue;
                }
                string prefix = source == null ? "添加节点/" : "";
                menu.AddItem(new GUIContent(prefix + kind), false, () =>
                {
                    var node = AddNode(kind, point);
                    if (source != null)
                    {
                        Connect(source, node);
                    }
                    if (kind == AbilityNodeKind.CreateBuff &&
                        Choices(node, AbilityVariableType.Target, false).Contains(nameof(ProjectileContext.HitTarget)))
                    {
                        node.Source = nameof(ProjectileContext.HitTarget);
                    }
                    if (kind == AbilityNodeKind.CreateBuff && Choices(node, AbilityVariableType.Target, false).Contains("AreaTarget"))
                    {
                        node.Source = "AreaTarget";
                        node.LifetimeBinding = nameof(BuffLifetimeBinding.Area);
                    }
                    SelectNode(node.Id);
                    GraphChanged();
                });
            }
            if (source == null && FindNode(_selectedNode) is AbilityNodeConfig selected)
            {
                menu.AddItem(new GUIContent("删除节点"), false, () => DeleteNode(selected));
            }
            menu.ShowAsContext();
        }

        private void Arrange()
        {
            var placed = new HashSet<int>();
            int y = 24;
            void Place(AbilityNodeConfig node, int column)
            {
                if (node == null || !placed.Add(node.Id))
                {
                    return;
                }
                node.X = 304 + 268 * column;
                node.Y = y;
                foreach (var port in _outlets.Where(p => p.From == node && p.To != null).OrderBy(p => p.Start.y))
                {
                    if (placed.Contains(port.To.Id))
                    {
                        continue;
                    }
                    if (port.Label != null)
                    {
                        y = Math.Max(y, node.Y + (int)_heights[node.Id] + 38);
                    }
                    Place(port.To, column + 1);
                }
                y = Math.Max(y, node.Y + (int)_heights[node.Id] + 38);
            }
            foreach (var port in _outlets)
            {
                if (port.From == null)
                {
                    Place(port.To, 0);
                }
            }
            foreach (var n in Nodes)
            {
                if (!_outlets.Any(p => p.To == n))
                {
                    Place(n, 0);
                }
            }
            foreach (var n in Nodes)
            {
                Place(n, 0);
            }
            _graphPan = new Vector2(20, 20);
            if (placed.Count != 0)
            {
                GraphChanged();
            }
        }

        private static void Wire(Vector2 from, Vector2 to, Color color)
        {
            float dx = Mathf.Max(35, Mathf.Abs(to.x - from.x) * .45f);
            Handles.DrawBezier(from, to, from + Vector2.right * dx, to - Vector2.right * dx, color, null, 2);
        }

        private void PaintCanvas(Rect rect, Vector2 mouse)
        {
            EditorGUI.DrawRect(rect, new Color(.105f, .12f, .15f));
            var grid = new Color(1, 1, 1, .045f);
            float interval = 32 * _graphZoom;
            for (float x = _graphPan.x % interval; x < rect.width; x += interval)
            {
                EditorGUI.DrawRect(new Rect(x, 0, 1, rect.height), grid);
            }
            for (float y = _graphPan.y % interval; y < rect.height; y += interval)
            {
                EditorGUI.DrawRect(new Rect(0, y, rect.width, 1), grid);
            }
            foreach (var port in _outlets)
            {
                if (port.To != null && !(_pullInput && port == _dragPort))
                {
                    Wire(port.Start, port.End, port.Tint);
                }
            }
            if (_dragPort != null)
            {
                Wire(_dragPort.Start, mouse, Color.yellow);
            }
            DrawRoot();
            foreach (var n in Nodes)
            {
                DrawCard(n);
            }
        }

        private void ZoomCanvas(Vector2 anchor, float factor)
        {
            float zoom = Mathf.Clamp(_graphZoom * factor, .35f, 1.5f);
            if (zoom == _graphZoom)
            {
                return;
            }
            // 缩放前后，锚点下的图坐标保持不变。
            _graphPan = anchor - (anchor - _graphPan) * (zoom / _graphZoom);
            _graphZoom = zoom;
        }

        private void DrawCanvas(Rect rect)
        {
            var ev = Event.current;
            var mouse = ev.mousePosition;
            int control = GUIUtility.GetControlID(FocusType.Passive, rect);
            if (ev.type == EventType.Repaint)
            {
                if (GUIUtility.hotControl != control)
                {
                    _dragPort = null;
                }
                if (_dragPort == null)
                {
                    BuildPorts();
                }
                PaintCanvas(rect, mouse);
                return;
            }

            if (ev.type == EventType.ScrollWheel && rect.Contains(mouse) && GUIUtility.hotControl == 0)
            {
                ZoomCanvas(mouse, Mathf.Pow(1.05f, -ev.delta.y));
                ev.Use();
                Repaint();
                return;
            }

            float radius = Mathf.Min(12, 12 * _graphZoom);
            if (ev.type == EventType.MouseDown && rect.Contains(mouse) && GUIUtility.hotControl == 0)
            {
                if (ev.button != 0 && ev.button != 1)
                {
                    return;
                }
                GUI.FocusControl(null);
                BuildPorts();
                var node = Nodes.LastOrDefault(n => Box(n).Contains(mouse));
                if (ev.button == 0 && node != null && ReferencesBuff(node)
                    && Buffs.ContainsKey(node.BuffId) && (ev.clickCount == 2 || EditBuffRect(Box(node)).Contains(mouse)))
                {
                    ev.Use();
                    BuffEditorWindow.Open(node.BuffId);
                    GUIUtility.ExitGUI();
                }
                if (ev.button == 1)
                {
                    if (node != null)
                    {
                        SelectNode(node.Id);
                    }
                    NodeMenu(mouse);
                    ev.Use();
                    return;
                }

                GUIUtility.hotControl = control;
                _dragStart = mouse;
                _dragPort = _outlets.LastOrDefault(p => Vector2.Distance(p.Start, mouse) <= radius);
                _pullInput = false;
                if (_dragPort == null)
                {
                    _dragPort = _outlets.LastOrDefault(p => p.To != null && Vector2.Distance(p.End, mouse) <= radius);
                    _pullInput = _dragPort != null;
                }
                if (_dragPort == null)
                {
                    SelectNode(node?.Id ?? 0);
                    _zooming = node == null && ev.alt;
                    _dragOffset = node == null ? mouse - _graphPan : mouse - Box(node).position;
                }
                ev.Use();
                Repaint();
                return;
            }

            if (GUIUtility.hotControl != control)
            {
                return;
            }
            if (ev.type == EventType.MouseDrag && ev.button == 0)
            {
                if (_dragPort == null)
                {
                    if (_selectedNode != 0)
                    {
                        var n = FindNode(_selectedNode);
                        var pos = (mouse - _dragOffset - _graphPan) / _graphZoom;
                        n.X = Mathf.RoundToInt(pos.x);
                        n.Y = Mathf.RoundToInt(pos.y);
                        GraphChanged();
                    }
                    else if (_zooming)
                    {
                        ZoomCanvas(_dragStart, Mathf.Pow(1.01f, -ev.delta.y));
                    }
                    else
                    {
                        _graphPan = mouse - _dragOffset;
                    }
                }
                ev.Use();
                Repaint();
                return;
            }

            if (ev.type != EventType.MouseUp || ev.button != 0)
            {
                return;
            }
            GUIUtility.hotControl = 0;
            var source = _dragPort;
            _dragPort = null;
            if (source != null && rect.Contains(mouse) && Vector2.Distance(mouse, _dragStart) > 4)
            {
                var target = Nodes.LastOrDefault(n => Box(n).Contains(mouse) || Vector2.Distance(Input(n), mouse) <= radius);
                if (target != null && target != source.From && target != source.Owner && target != source.To)
                {
                    if (_pullInput && source.Serial)
                    {
                        Disconnect(source);
                    }
                    Connect(source, target);
                    GraphChanged();
                }
                else if (target == null && !RootBox.Contains(mouse) && !_outlets.Any(p => Vector2.Distance(p.Start, mouse) <= radius))
                {
                    if (_pullInput)
                    {
                        Disconnect(source);
                        GraphChanged();
                    }
                    else
                    {
                        NodeMenu(mouse, source);
                    }
                }
            }
            ev.Use();
            Repaint();
        }

        private static readonly Color RootTint = new(.30f, .85f, .68f);

        private GUIStyle DrawHeader(Rect r, string title, Color tint, bool selected, float reservedWidth = 0)
        {
            if (selected)
            {
                EditorGUI.DrawRect(new Rect(r.x - 2, r.y - 2, r.width + 4, r.height + 4), new Color(1, .79f, .32f));
            }
            EditorGUI.DrawRect(r, new Color(.18f, .21f, .26f));
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 29 * _graphZoom), tint * .72f);
            var style = new GUIStyle(EditorStyles.whiteLabel)
            {
                fontSize = Mathf.Max(7, Mathf.RoundToInt(12 * _graphZoom)), alignment = TextAnchor.MiddleLeft
            };
            GUI.Label(new Rect(r.x + 6 * _graphZoom, r.y, r.width - 8 * _graphZoom - reservedWidth, 29 * _graphZoom), title, style);
            return style;
        }

        private static void DrawPort(Vector2 point, Color tint) =>
            EditorGUI.DrawRect(new Rect(point.x - 4, point.y - 4, 8, 8), tint);

        private void DrawRoot()
        {
            var r = RootBox;
            var style = DrawHeader(r, GraphTitle, RootTint, _selectedNode == 0);
            GUI.Label(new Rect(r.x + 6, r.y + 30 * _graphZoom, r.width - 10, 21 * _graphZoom),
                $"variables  {Variables?.Length ?? 0}", style);
            for (int callback = 0; callback < Callbacks.Length; ++callback)
            {
                var point = RootPort(callback);
                int count = Sequence(callback)?.Length ?? 0;
                style.normal.textColor = count > 0 ? Color.white : new Color(.7f, .74f, .8f);
                var row = new Rect(r.x + 6, point.y - 14 * _graphZoom, r.width - 12, 28 * _graphZoom);
                GUI.Label(row, $"{Callbacks[callback]}   ({count})", style);
                var (scope, entry) = RootScope(callback);
                DrawContextHint(row, point, scope, entry, RootTiming(callback));
                DrawPort(point, RootTint);
            }
        }

        private string Brief(AbilityNodeConfig node)
        {
            string text = node.Summary;
            if (string.IsNullOrWhiteSpace(text))
            {
                text = Kind(node) switch
                {
                    AbilityNodeKind.Set => "{Output} = {Expression}",
                    AbilityNodeKind.SetStacks => "StackCount = {Expression}",
                    AbilityNodeKind.GetTarget => "{Output} ← {Source}",
                    AbilityNodeKind.ReadAttribute => "{Output} ← {Source}.{Attribute}",
                    AbilityNodeKind.ReadPosition => "{Output} ← {Source}.Position",
                    AbilityNodeKind.VectorLength => "{Output} ← {Source}.Length",
                    AbilityNodeKind.ForEachEnemyInSector => "CastVector → {Output} · {DistanceOutput}",
                    AbilityNodeKind.ResetCooldown => "自身 · 间隔 {MinInterval} s",
                    AbilityNodeKind.Cleanse => "净化 · {Source}",
                    AbilityNodeKind.Heal => "{Source} · 治疗\n{Expression}",
                    AbilityNodeKind.Damage => "{Source} · {DamageType}\n{Expression}",
                    AbilityNodeKind.AddShield => "{ShieldType} · {Expression}",
                    AbilityNodeKind.CreateBuff when Buffs.TryGetValue(node.BuffId, out var buff) =>
                        $"{buff.Name} · {(buff.TickCount > 0 ? buff.TickCount + " 跳" : buff.Duration + " s")}\n{{Source}} → {buff.Id}",
                    AbilityNodeKind.ReadBuff => "{Source} · {BuffId}\n{Attribute} → {Output}",
                    AbilityNodeKind.RemoveBuff => "{Source} · {BuffId}",
                    AbilityNodeKind.CheckTeam => "{Source} · {Team}",
                    AbilityNodeKind.CreateArea => "区域 · {AreaId}",
                    AbilityNodeKind.Blink => "→ {Source}",
                    AbilityNodeKind.Dash => "{Speed} m/s",
                    AbilityNodeKind.Wait => "等待 {Duration} s",
                    AbilityNodeKind.Channel => "{TickCount} 次 × {TickInterval} s",
                    AbilityNodeKind.ResetAttack => "Reset NextAttackTime",
                    AbilityNodeKind.ForEachEnemyInCircle when node.Center != null => "{Center} → {Output}",
                    AbilityNodeKind.ForEachEnemyInCircle => "CastVector → {Output}",
                    AbilityNodeKind.AddAbilityOverride => "{Slot} → {AbilityId}",
                    AbilityNodeKind.RemoveAbilityOverride => "撤销 {Slot} 覆盖",
                    AbilityNodeKind.AddModifier => (string.IsNullOrWhiteSpace(node.Key) ? "" : "{Key}\n") + "{Attribute} · {Operation}\n{Expression}",
                    AbilityNodeKind.RemoveModifier => "移除修正 · {Key}",
                    AbilityNodeKind.RemoveSelf => "移除当前 Buff",
                    AbilityNodeKind.CreateLink => "双目标链接 · Buff {BuffId} · {LinkRange} m",
                    AbilityNodeKind.CreateBuff => "{Source} → Buff {BuffId}",
                    AbilityNodeKind.CreateProjectile when node.Count > 1 => "弹道 · {ProjectileId} × {Count} · {AngleDegrees}°",
                    AbilityNodeKind.CreateProjectile => "弹道 · {ProjectileId}",
                    AbilityNodeKind.Loop => "{Expression} · 最多 {Limit} 次",
                    AbilityNodeKind.Branch or AbilityNodeKind.Condition => "{Expression}",
                    _ => "{Children}"
                };
            }
            foreach (var (field, _, _) in Schema(node).Fields)
            {
                if (field.Name == nameof(AbilityNodeConfig.Summary))
                {
                    continue;
                }
                string key = "{" + field.Name + "}";
                if (!text.Contains(key))
                {
                    continue;
                }
                string value = field.FieldType == typeof(int[]) ? EdgeText(Edges(node)) : field.GetValue(node)?.ToString();
                text = text.Replace(key, value ?? "…");
            }
            return text;
        }

        private void DrawCard(AbilityNodeConfig n)
        {
            var r = Box(n);
            var kind = Kind(n);
            var tint = kind <= AbilityNodeKind.Condition ? new Color(.48f, .42f, .86f) : new Color(.19f, .53f, .77f);
            bool referencesBuff = ReferencesBuff(n);
            var style = DrawHeader(r, NodeTitle(n), tint, _selectedNode == n.Id || _dragPort?.From == n, referencesBuff ? 71 * _graphZoom : 0);
            if (referencesBuff)
            {
                var button = EditBuffRect(r);
                bool known = Buffs.TryGetValue(n.BuffId, out var buff);
                using var disabled = new EditorGUI.DisabledScope(!known);
                if (known)
                {
                    EditorGUIUtility.AddCursorRect(button, MouseCursor.Link);
                }
                var label = new GUIContent(_graphZoom < .65f ? "编辑" : "编辑 Buff", known ? $"打开 {buff.Name}（{buff.Id}）" : "请先选择 Buff");
                var buttonStyle = new GUIStyle(EditorStyles.miniButton) { fontSize = style.fontSize, fixedHeight = 0, padding = new RectOffset() };
                GUI.Label(button, label, buttonStyle);
            }
            style.wordWrap = true;
            GUI.Label(new Rect(r.x + 6, r.y + 30 * _graphZoom, r.width - 13, 54 * _graphZoom), Brief(n), style);
            style.alignment = TextAnchor.MiddleRight;
            bool connected = false;
            foreach (var port in _outlets)
            {
                if (port.To == n)
                {
                    DrawPort(port.End, port.Tint);
                    connected = true;
                }
                if (port.From != n)
                {
                    continue;
                }
                if (port.Label != null)
                {
                    var row = new Rect(r.x, port.Start.y - 12 * _graphZoom, r.width - 10, 24 * _graphZoom);
                    GUI.Label(row, port.Label, style);
                    if (port.Event != null)
                    {
                        DrawContextHint(row, port.Start, PortScope(kind, port.Event.Name), null, port.Hint);
                    }
                    else if (port.Label == "OnLand")
                    {
                        DrawContextHint(row, port.Start, GraphScope.WindupEnd, null, "冲刺落地，沿用前摇结束时的上下文。");
                    }
                    else if (port.Label == "OnTarget")
                    {
                        row.xMax = port.Start.x + 5;
                        string text = $"对每个符合条件的敌人执行，沿用上游上下文。\n{n.Output ?? "Output"} (Target)  当前敌人";
                        if (!string.IsNullOrEmpty(n.DistanceOutput)) text += $"\n{n.DistanceOutput} (Number)  到查询中心的距离";
                        GUI.Label(row, new GUIContent("", text), GUIStyle.none);
                    }
                }
                DrawPort(port.Start, port.Tint);
            }
            if (!connected)
            {
                DrawPort(Input(n), Color.cyan);
            }
        }

        // 提示和变量下拉列表共用入口判定。同名端口在不同节点上提供的参数可能不同。
        private (GraphScope Scope, BuffCallback? Callback) RootScope(int index)
        {
            if (Buff != null) return (GraphScope.Buff, (BuffCallback)index);
            return ((AbilityCallback)index == AbilityCallback.AbilityWindupEndSeq ? GraphScope.WindupEnd : GraphScope.Ability, null);
        }

        private static GraphScope PortScope(AbilityNodeKind kind, string port) => kind switch
        {
            AbilityNodeKind.Damage => port == nameof(AbilityNodeConfig.OnKill) ? GraphScope.KillConfirmed : GraphScope.DamageApplied,
            AbilityNodeKind.Channel => port == nameof(AbilityNodeConfig.OnTick) ? GraphScope.ChannelTick : GraphScope.Ability,
            AbilityNodeKind.Dash => port == nameof(AbilityNodeConfig.OnHit) ? GraphScope.DashHit : GraphScope.WindupEnd,
            AbilityNodeKind.AddBlock => port == nameof(AbilityNodeConfig.Condition) ? GraphScope.BlockCondition : GraphScope.Block,
            AbilityNodeKind.Knockback => GraphScope.KnockbackHit,
            AbilityNodeKind.AddShield => port == nameof(AbilityNodeConfig.OnAbsorb) ? GraphScope.ShieldAbsorb : GraphScope.Buff,
            AbilityNodeKind.CreateArea => port switch
            {
                nameof(AbilityNodeConfig.Condition) => GraphScope.AreaCondition,
                nameof(AbilityNodeConfig.OnEnter) => GraphScope.AreaEnter,
                nameof(AbilityNodeConfig.OnExit) => GraphScope.AreaExit,
                _ => GraphScope.AreaDestroy
            },
            AbilityNodeKind.CreateProjectile => port switch
            {
                nameof(AbilityNodeConfig.OnHit) => GraphScope.ProjectileHit,
                nameof(AbilityNodeConfig.OnLaunch) => GraphScope.Projectile,
                _ => GraphScope.ProjectileDestroy
            },
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        private string RootTiming(int index) => Buff != null ? (BuffCallback)index switch
        {
            BuffCallback.BuffCreateSeq => "首次登记实例，初始层数为 1。",
            BuffCallback.BuffApplySeq => "每次施加后触发，包含满层重施。",
            BuffCallback.BuffStackChangedSeq => "层数实际改变后触发，初始赋层除外。",
            BuffCallback.BuffTickSeq => "每满一个周期触发一次。",
            BuffCallback.BuffRemoveSeq => "实例移除时触发，仍可读最后的层数。",
            BuffCallback.BuffBasicAttackRecoveryStartSeq => "普攻出手后、进入后摇前触发，不等待命中。",
            BuffCallback.BuffWallHitSeq => "推行中撞墙时触发，Owner 为被推者。",
            BuffCallback.BeforeBasicAttackResultSeq => "普攻通过免疫与格挡后、减伤前触发。可修改基础伤害倍率与附伤。",
            BuffCallback.AfterBasicAttackResultSeq => "持有者的普攻结算后触发，包含护盾全额吸收。",
            BuffCallback.BuffAbilityCommitSeq => "持有者提交技能后、执行效果前触发。",
            BuffCallback.OnOwnerDeathSeq => "持有者死亡时、清理 Buff 前触发一次。复起和撤离不触发。用 SetStacks 修改层数，用 Set 重置局部变量。",
            BuffCallback.OnDamageTakenSeq => "持有者受伤结算后触发，包含护盾全额吸收。",
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        } : (AbilityCallback)index switch
        {
            AbilityCallback.AbilityInitSeq => "创建技能实例时初始化。",
            AbilityCallback.AbilityWindupStartSeq => "开始前摇。",
            AbilityCallback.AbilityWindupEndSeq => "前摇结束并成功提交，开始执行技能主体。",
            AbilityCallback.AbilityRecoveryStartSeq => "技能主体执行完毕，进入后摇。",
            AbilityCallback.AbilityRecoveryEndSeq => "后摇自然结束。",
            AbilityCallback.AbilityAbortSeq => "动作失败或中断。",
            _ => throw new ArgumentOutOfRangeException(nameof(index))
        };

        private static string ParameterMeaning(string name) => name switch
        {
            "Caster" => "施法者或 Buff 施加者",
            "Owner" => "Buff 持有者",
            "StackCount" => "当前层数",
            "Killer" => "本次致死伤害的来源，可能无效",
            "PreviousStackCount" => "变化前的层数",
            "TickIndex" => "周期序号，从 1 开始",
            "RemoveReason" => "移除原因（BuffRemoveReason）",
            "IsOverride" => "本次使用当前 Buff 的覆盖时为 1，否则为 0",
            "AbilityId" => "本次提交的技能 ID",
            "Attacker" => "伤害来源",
            "HealthLost" => "实际扣除的生命值",
            "IsDirect" => "周期或派生伤害为 0，其他伤害为 1",
            "HitTarget" => "本次命中的目标",
            "RawDamage" => "结算前的原始伤害",
            "ShieldAbsorbed" => "本次伤害被护盾吸收的总量",
            "AttackTarget" => "普攻目标",
            "AttackDamage" => "普攻出手时的攻击力",
            "IncomingDirection" => "格挡按受击时的位置指向攻击者，护盾按伤害来向",
            "IsHero" => "攻击者为英雄时取 1",
            "BaseDamage" => "出手锁定的基础伤害",
            "BaseDamageMultiplier" => "基础伤害倍率，初始为 1",
            "BonusDamage" => "不参与倍率的附加伤害",
            "AbsorbedDamage" => "本盾实际吸收量",
            "IsBasicAttack" => "普攻为 1，否则为 0",
            "IsDerived" => "派生伤害为 1，否则为 0",
            "Target1" => "第一施法目标",
            "Target2" => "第二施法目标",
            "CastVector" => "瞄准方向或落点",
            "ChargeSeconds" => "蓄力秒数",
            "ChargeRatio" => "蓄力比例",
            "InnerRadius" => "技能内半径",
            "HalfAngleCos" => "技能扇形半角的余弦值，用于方向点积判断",
            "AreaTarget" => "当前判定或进出区域的单位",
            "AreaCenter" => "区域中心",
            "Direction" => "弹道发射方向",
            "TravelDirection" => "弹道当前飞行方向",
            "IsReturning" => "返程时为 1，否则为 0",
            "HitPosition" => "命中时的弹心位置",
            "HitIndex" => "本枚弹道的命中序号，从 0 开始",
            "EndPosition" => "弹道销毁位置",
            _ => ""
        };

        private void DrawContextHint(Rect row, Vector2 point, GraphScope scope, BuffCallback? callback, string timing)
        {
            // 同时覆盖文字和连线点，保持原有的拖线命中区域。
            row.xMax = point.x + 5;
            if (!row.Contains(Event.current.mousePosition)) return;

            var lines = new List<string> { timing };
            void Add(string name, AbilityVariableType type) => lines.Add($"{name} ({type})  {ParameterMeaning(name)}");
            if (scope is GraphScope.Buff or GraphScope.ShieldAbsorb or GraphScope.Block or GraphScope.BlockCondition or GraphScope.KnockbackHit)
            {
                var parameters = BuffGraphDefinition.CallbackVariables(callback, scope);
                lines.Add(parameters.Count == 0 ? "本次回调无额外参数" : "本次回调参数（默认只读）");
                foreach (var parameter in parameters)
                {
                    Add(parameter.Name, parameter.Type);
                    if (BuffGraphDefinition.IsWritable(callback, parameter.Name)) lines[lines.Count - 1] += "  [可读写]";
                }
                if (callback == BuffCallback.BuffRemoveSeq)
                {
                    foreach (BuffRemoveReason reason in Enum.GetValues(typeof(BuffRemoveReason)))
                        lines.Add($"    {(int)reason} = {reason}");
                }
            }
            lines.Add("上下文属性（只读）");
            foreach (var property in GraphProperty.For(scope, Skill?.IsBasicAttack == true)) Add(property.Name, property.Type);
            GUI.Label(row, new GUIContent("", string.Join("\n", lines)), GUIStyle.none);
        }

        // 对未保存、尚未连完的图也提供候选。复用子图只列出所有入口都可用的名称。
        private IEnumerable<(AbilityNodeConfig Creator, GraphScope Scope, BuffCallback? Callback)> Scopes(int id)
        {
            bool ReachesNode(int start, int target) => Reaches(start, new(), target);
            bool Reaches(int start, HashSet<int> visited, int target)
            {
                if (start == target)
                {
                    return true;
                }
                if (start == 0 || !visited.Add(start) || FindNode(start) is not AbilityNodeConfig node)
                {
                    return false;
                }
                return Edges(node).Any(child => Reaches(child, visited, target));
            }

            for (int callback = 0; callback < Callbacks.Length; ++callback)
            {
                if (Sequence(callback)?.Any(start => ReachesNode(start, id)) == true)
                {
                    var (scope, entry) = RootScope(callback);
                    yield return (null, scope, entry);
                }
            }
            foreach (var node in Nodes)
            {
                foreach (var (port, _) in Schema(node).Ports)
                {
                    if (!ReachesNode((int)port.GetValue(node), id))
                    {
                        continue;
                    }
                    var kind = Kind(node);
                    yield return (kind == AbilityNodeKind.CreateProjectile ? node : null, PortScope(kind, port.Name), null);
                }
            }
        }

        private IEnumerable<string> Names(AbilityNodeConfig creator, GraphScope scope, BuffCallback? callback,
            AbilityVariableType type, bool output)
        {
            var locals = creator == null ? Variables : creator.Variables;
            foreach (var v in locals ?? Array.Empty<AbilityVariableConfig>())
            {
                if (v.Type == type)
                {
                    yield return v.Name;
                }
            }
            if (creator != null)
            {
                foreach (var v in Variables ?? Array.Empty<AbilityVariableConfig>())
                {
                    if (v.Type == type)
                    {
                        yield return "OwnerAbility." + v.Name;
                    }
                }
                if (!output)
                {
                    foreach (var v in creator.Inputs ?? Array.Empty<GraphInputConfig>())
                    {
                        if (v.Type == type)
                        {
                            yield return "Input." + v.Name;
                        }
                    }
                }
            }
            if (output)
            {
                foreach (var p in BuffGraphDefinition.CallbackVariables(callback, scope))
                    if (p.Type == type && BuffGraphDefinition.IsWritable(callback, p.Name)) yield return p.Name;
                yield break;
            }
            if (Buff != null)
            {
                foreach (var p in Effect.Inputs ?? Array.Empty<BuffInputConfig>())
                {
                    if (p.Type == type)
                    {
                        yield return "Input." + p.Name;
                    }
                }
            }
            if (Skill != null && creator == null && scope is GraphScope.Ability or GraphScope.WindupEnd)
            {
                var sources = Buffs.Values.Where(b => b.Graph?.Nodes?.Any(node =>
                    node.Type == nameof(AbilityNodeKind.AddAbilityOverride) && node.AbilityId == Skill.Id) == true);
                foreach (var grant in sources)
                {
                    foreach (var p in grant.Graph.Inputs ?? Array.Empty<BuffInputConfig>())
                    {
                        if (p.Type == type)
                        {
                            yield return "OverrideBuff.Input." + p.Name;
                        }
                    }
                }
            }
            foreach (var parameter in BuffGraphDefinition.CallbackVariables(callback, scope))
            {
                if (parameter.Type == type)
                {
                    yield return parameter.Name;
                }
            }
            foreach (var property in GraphProperty.For(scope, Skill?.IsBasicAttack == true))
            {
                if (property.Type == type)
                {
                    yield return property.Name;
                }
            }
        }

        private IEnumerable<string> Choices(AbilityNodeConfig node, AbilityVariableType type, bool output)
        {
            var scopes = Scopes(node.Id).DefaultIfEmpty((null, Buff == null ? GraphScope.Ability : GraphScope.Buff, (BuffCallback?)null));
            var names = scopes.Select(s => Names(s.Item1, s.Item2, s.Item3, type, output)).Aggregate((a, b) => a.Intersect(b));
            if (!output && Kind(node) == AbilityNodeKind.GetTarget)
            {
                names = names.Concat(Enum.GetNames(typeof(AbilityTargetSource)));
            }
            return names;
        }

        protected static string VariableChoice(GUIContent label, string current, IEnumerable<string> choices)
        {
            var names = choices.Where(name => !string.IsNullOrWhiteSpace(name)).ToList();
            if (current != null && !names.Contains(current))
            {
                if (current.StartsWith("Variables.", StringComparison.Ordinal) && names.Contains(current.Substring(10)))
                {
                    names.Add(current);
                }
                else if (names.Contains("Input." + current))
                {
                    names.Add(current);
                }
            }
            int index = names.IndexOf(current) + 1;
            names.Insert(0, index == 0 && !string.IsNullOrEmpty(current) ? $"{current}（无效）" : "请选择");
            int choice = EditorGUILayout.Popup(label, index, names.Select(name => new GUIContent(name)).ToArray());
            return choice == index ? current : choice == 0 ? null : names[choice];
        }

        protected void DrawNodeBindings(AbilityNodeConfig node)
        {
            PresentationCueEditorWindow.DrawBindings(node.Presentation, binding =>
            {
                node.Presentation = binding;
                GraphChanged();
            }, node.Type);
        }

        private void InspectField(AbilityNodeConfig n, FieldInfo field, NodeFieldAttribute options, GUIContent label)
        {
            if (field.Name is nameof(AbilityNodeConfig.SummonId) or nameof(AbilityNodeConfig.ProjectileId) or nameof(AbilityNodeConfig.AreaId))
            {
                using var row = new EditorGUILayout.HorizontalScope();
                int id = (int)field.GetValue(n);
                if (GUILayout.Button(id == 0 ? $"选择{label.text}" : $"{label.text} {id}"))
                {
                    var menu = new GenericMenu();
                    IEnumerable<(int Id, string Name)> choices = field.Name switch
                    {
                        nameof(n.ProjectileId) => ProjectileConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name)),
                        nameof(n.AreaId) => AreaConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name)),
                        _ => SummonConfigLoader.LoadAll(DataRoot).Values.Select(v => (v.Id, v.Name))
                    };
                    foreach (var item in choices)
                    {
                        menu.AddItem(new GUIContent($"{item.Id} · {item.Name}"), id == item.Id, () =>
                        {
                            field.SetValue(n, item.Id);
                            GraphChanged();
                        });
                    }
                    menu.ShowAsContext();
                }
                using var disabled = new EditorGUI.DisabledScope(id == 0);
                if (GUILayout.Button("编辑", GUILayout.Width(48)))
                {
                    if (field.Name == nameof(n.ProjectileId)) ProjectileEditorWindow.Open(id);
                    else if (field.Name == nameof(n.AreaId)) AreaEditorWindow.Open(id);
                    else SummonEditorWindow.Open(id);
                }
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.AttributeOverrides))
            {
                EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                var items = n.AttributeOverrides ?? Array.Empty<SpawnAttributeConfig>();
                foreach (var item in items)
                {
                    using var row = new EditorGUILayout.HorizontalScope();
                    item.Attribute = EnumName(GUIContent.none, typeof(SpawnAttribute), item.Attribute);
                    item.Expression = EditorGUILayout.TextField(item.Expression);
                    if (GUILayout.Button("−", GUILayout.Width(24)))
                    {
                        n.AttributeOverrides = items.Length == 1 ? null : items.Where(x => x != item).ToArray();
                    }
                }
                if (GUILayout.Button("添加属性覆盖"))
                {
                    n.AttributeOverrides = items.Append(new SpawnAttributeConfig
                    {
                        Attribute = nameof(SpawnAttribute.AttackDamage), Expression = "0"
                    }).ToArray();
                }
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.BonusExpression) && Skill?.IsBasicAttack != true) return;
            if (field.Name == nameof(AbilityNodeConfig.BuffId))
            {
                InspectBuffReference(n);
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.AbilityId))
            {
                var rect = EditorGUILayout.GetControlRect();
                rect = EditorGUI.PrefixLabel(rect, label);
                if (GUI.Button(rect, n.AbilityId == 0 ? "选择技能" : $"{n.AbilityId} · 选择技能"))
                {
                    var choices = AbilityConfigLoader.LoadAll(DataRoot).Values.Where(skill =>
                        skill.Graph != null && skill.IsBasicAttack == (n.Slot == nameof(AbilitySlot.BasicAttack)));
                    AbilityPicker.Show(rect, choices, n.AbilityId, id =>
                    {
                        n.AbilityId = id;
                        GraphChanged();
                    });
                }
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.Presentation))
            {
                EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
                DrawNodeBindings(n);
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.Inputs))
            {
                if (Kind(n) == AbilityNodeKind.CreateBuff)
                {
                    InspectBuffArguments(n);
                    return;
                }
                EditorGUILayout.HelpBox("inputs 在创建时从当前上下文取值，实例内只读。variables 每个实例独立。用 OwnerAbility.变量名 共享原施法的数据。", MessageType.None);
                InspectDeclarations("inputs", ref n.Inputs, n);
                return;
            }
            if (field.Name == nameof(AbilityNodeConfig.Variables))
            {
                InspectDeclarations("variables", ref n.Variables);
                return;
            }
            object value = field.GetValue(n);
            EditorGUI.BeginChangeCheck();
            if (options.Variable.HasValue)
            {
                string current = (string)value ?? (field.Name == nameof(AbilityNodeConfig.Caster) ? "Caster" : null);
                value = VariableChoice(label, current,
                    Choices(n, options.Variable.Value, field.Name is nameof(AbilityNodeConfig.Output) or nameof(AbilityNodeConfig.DistanceOutput)));
            }
            else if (field.Name == nameof(AbilityNodeConfig.Key))
            {
                string key = EditorGUILayout.TextField(label, n.Key ?? "");
                value = string.IsNullOrWhiteSpace(key) ? null : key;
                EditorGUILayout.HelpBox(Kind(n) == AbilityNodeKind.RemoveModifier
                    ? "填写当前 Buff 内要移除的 key，区分大小写。找不到对应修正时节点返回失败。"
                    : "留空时每次独立添加。同一 Buff 内遇到相同的 key 时，先移除旧修正再添加新修正。Buff 移除时一并撤销。", MessageType.None);
            }
            else if (field.Name == nameof(AbilityNodeConfig.Slot))
            {
                value = EnumName(label, typeof(AbilitySlot), (string)value);
                if ((string)value != n.Slot)
                {
                    n.AbilityId = 0;
                }
            }
            else if (options.Choices != null)
            {
                value = EnumName(label, options.Choices, (string)value);
            }
            else if (field.FieldType == typeof(int))
            {
                value = EditorGUILayout.IntField(label, (int)value);
            }
            else if (field.FieldType == typeof(double))
            {
                value = EditorGUILayout.DoubleField(label, (double)value);
            }
            else if (field.FieldType == typeof(bool))
            {
                value = EditorGUILayout.Toggle(label, (bool)value);
            }
            else if (field.FieldType.IsEnum)
            {
                value = Enum.Parse(field.FieldType, EnumName(label, field.FieldType, value.ToString()));
            }
            else if (field.FieldType == typeof(string))
            {
                EditorGUILayout.LabelField(label);
                value = EditorGUILayout.TextArea((string)value ?? "", GUILayout.MinHeight(42));
                if (field.Name is nameof(AbilityNodeConfig.Expression) or nameof(AbilityNodeConfig.BonusExpression))
                {
                    string names = string.Join(", ", Choices(n, AbilityVariableType.Number, false));
                    if (names.Length > 0)
                    {
                        EditorGUILayout.HelpBox("Number   " + names, MessageType.None);
                    }
                }
                if (field.Name == nameof(AbilityNodeConfig.BonusExpression) && string.IsNullOrWhiteSpace((string)value)) value = null;
                if (field.Name == nameof(AbilityNodeConfig.Summary))
                {
                    var tokens = Schema(n).Fields.Where(f => f.Field != field).Select(f => "{" + f.Field.Name + "}");
                    EditorGUILayout.HelpBox("留空使用默认摘要。可引用 " + string.Join(" ", tokens), MessageType.None);
                    if (string.IsNullOrWhiteSpace((string)value))
                    {
                        value = null;
                    }
                }
            }
            else
            {
                EditorGUILayout.HelpBox($"不支持的字段 {field.Name} ({field.FieldType.Name})", MessageType.Error);
            }
            if (EditorGUI.EndChangeCheck())
            {
                field.SetValue(n, value);
            }
        }

        private static void Unlink(ref int[] edges, int id)
        {
            if (edges != null && edges.Contains(id))
            {
                edges = edges.Where(child => child != id).ToArray();
            }
        }

        private void InspectNode(AbilityNodeConfig n)
        {
            EditorGUILayout.LabelField(NodeTitle(n), EditorStyles.boldLabel);
            if (Kind(n) == AbilityNodeKind.AddAbilityOverride)
            {
                EditorGUILayout.HelpBox("Buff 生效期间可随时添加覆盖。同一实例在该槽位已有覆盖时，先用 RemoveAbilityOverride 撤销再添加。", MessageType.None);
            }
            else if (Kind(n) == AbilityNodeKind.RemoveAbilityOverride)
            {
                EditorGUILayout.HelpBox("仅撤销当前 Buff 授予的指定槽位覆盖，保留 Buff 和其他效果。没有覆盖时返回失败。", MessageType.None);
            }
            float old = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = 130;
            try
            {
                foreach (var (field, options, label) in Schema(n).Fields)
                {
                    if (options.Port || field.FieldType == typeof(int[]))
                    {
                        continue;
                    }
                    InspectField(n, field, options, label);
                }
            }
            finally { EditorGUIUtility.labelWidth = old; }
        }

        private void DeleteNode(AbilityNodeConfig n)
        {
            for (int callback = 0; callback < Callbacks.Length; ++callback)
            {
                Unlink(ref Sequence(callback), n.Id);
            }
            foreach (var parent in Nodes)
            {
                if (Kind(parent) == AbilityNodeKind.Branch)
                {
                    var children = Edges(parent);
                    for (int i = 0; i < children.Length; ++i)
                    {
                        if (children[i] == n.Id)
                        {
                            children[i] = 0;
                        }
                    }
                }
                else
                {
                    Unlink(ref parent.Children, n.Id);
                }
                foreach (var (port, _) in Schema(parent).Ports)
                {
                    if ((int)port.GetValue(parent) == n.Id)
                    {
                        port.SetValue(parent, 0);
                    }
                }
            }
            ArrayUtility.Remove(ref Nodes, n);
            SelectNode(0);
            GraphChanged();
        }
    }
}
