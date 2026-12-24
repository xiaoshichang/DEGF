using System;
using System.Linq;
using Moba.Battle;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.BattleRuleFields;

namespace Moba.Editor
{
    /// <summary>行表示当前意图、动作或状态，列表示新操作或受影响的阶段。两个方向互相独立。</summary>
    internal sealed class BattleRuleMatrix
    {
        private static readonly string[] Operations = { "新移动", "新普攻", "新技能", "独立能力", "已有移动" };
        private static readonly string[] Blocks = Enum.GetNames(typeof(BattleBlock));
        private static readonly Color Highlight = new(0.22f, 0.58f, 0.94f, 0.18f);
        private static readonly Color Header = new(0.5f, 0.5f, 0.5f, 0.13f);
        private static readonly GUIStyle Center = new(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleCenter, padding = new RectOffset(), clipping = TextClipping.Clip
        };
        private static readonly GUIStyle Heading = new(Center) { fontStyle = FontStyle.Bold };

        private readonly Rect _rect;
        private readonly float _label, _width, _height, _top;
        private readonly int _columns, _hoverRow, _hoverColumn;

        private BattleRuleMatrix(int rows, int columns, bool status)
        {
            _columns = columns;
            _label = status ? 76 : 120;
            _height = status ? 23 : 27;
            _top = status ? 76 : 30;
            float height = _top + rows * _height;
            _rect = GUILayoutUtility.GetRect(_label + columns * (status ? 30 : 58), 10000, height, height);
            _width = Mathf.Floor(Mathf.Clamp((_rect.width - _label) / columns, status ? 30 : 58, status ? 42 : 106));
            var mouse = Event.current.mousePosition;
            _hoverRow = _hoverColumn = -1;
            if (_rect.Contains(mouse) && mouse.x < _rect.x + _label + columns * _width)
            {
                if (mouse.y >= _rect.y + _top) _hoverRow = (int)((mouse.y - _rect.y - _top) / _height);
                if (mouse.x >= _rect.x + _label) _hoverColumn = (int)((mouse.x - _rect.x - _label) / _width);
            }
        }

        private Rect Cell(int row, int column, Color color = default)
        {
            var rect = new Rect(column < 0 ? _rect.x : _rect.x + _label + column * _width,
                row < 0 ? _rect.y : _rect.y + _top + row * _height,
                (column < 0 ? _label : _width) - 1, (row < 0 ? _top : _height) - 1);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, row < 0 || column < 0 ? Header : new Color(0.5f, 0.5f, 0.5f, 0.06f));
                if (color.a > 0) EditorGUI.DrawRect(rect, color);
                bool x = column >= 0 && column == _hoverColumn;
                bool y = row >= 0 && row == _hoverRow;
                if (x || y) EditorGUI.DrawRect(rect, Highlight);
                if (x && y)
                    EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 2, rect.width, 2), new Color(0.24f, 0.6f, 0.94f));
            }
            return rect;
        }

        internal static BattleRuleMatrix Begin(string title, int rows, bool movement = true)
        {
            var grid = new BattleRuleMatrix(rows, movement ? 5 : 4, false);
            GUI.Label(grid.Cell(-1, -1), title, Heading);
            for (int i = 0; i < grid._columns; i++)
                GUI.Label(grid.Cell(-1, i, i == 4 ? Highlight : default), Operations[i], Heading);
            return grid;
        }

        internal void Label(int row, string title) => GUI.Label(Cell(row, -1), title, Center);

        internal bool Override(int row, string title, bool enabled)
        {
            var label = Cell(row, -1);
            label.xMin += 8;
            bool selected = EditorGUI.ToggleLeft(label, title, enabled);
            if (!selected)
                for (int i = 0; i < _columns; i++) Empty(row, i);
            return selected;
        }

        private void Empty(int row, int col) => GUI.Label(Cell(row, col), "—", EditorStyles.centeredGreyMiniLabel);

        private static Color Tint(string value) => value switch
        {
            "Allow" or "Continue" or "Keep" => new Color(0.16f, 0.72f, 0.49f, 0.23f),
            "Replace" => new Color(0.22f, 0.56f, 0.95f, 0.24f),
            "Interrupt" or "Suspend" or "Clear" => new Color(0.94f, 0.59f, 0.13f, 0.24f),
            "Reject" => new Color(0.91f, 0.29f, 0.28f, 0.24f),
            _ => default
        };

        // 使用 Unity 的 Popup 保留键盘和菜单操作，只替换折叠时的绘制样式。
        private string Select<T>(int row, int col, string value, bool inherit) where T : struct, Enum
        {
            var choices = Enum.GetNames(typeof(T));
            if (typeof(T) == typeof(BattleIntentConflict))
                choices = choices.Where(name => IntentRuleConfig.Supports((BattleOperation)col,
                    Enum.Parse<BattleIntentConflict>(name))).ToArray();
            if (inherit) choices = choices.Prepend("Inherit").ToArray();
            int index = Array.IndexOf(choices, value ?? "Inherit");
            var rect = Cell(row, col, Tint(value));
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            int next = EditorGUI.Popup(rect, index, choices.Select(Title).ToArray(), Center);
            return next == index ? value : choices[next];
        }

        internal void Intent(int row, IntentRuleConfig rule, bool inherit = false)
        {
            rule.Move = Select<BattleIntentConflict>(row, 0, rule.Move, inherit);
            rule.BasicAttack = Select<BattleIntentConflict>(row, 1, rule.BasicAttack, inherit);
            rule.Skill = Select<BattleIntentConflict>(row, 2, rule.Skill, inherit);
            rule.Independent = Select<BattleIntentConflict>(row, 3, rule.Independent, inherit);
            if (_columns == 5) Empty(row, 4);
        }

        internal void Action(int row, ActionRuleConfig rule, bool inherit = false)
        {
            rule.Move = Select<BattleActionConflict>(row, 0, rule.Move, inherit);
            rule.BasicAttack = Select<BattleActionConflict>(row, 1, rule.BasicAttack, inherit);
            rule.Skill = Select<BattleActionConflict>(row, 2, rule.Skill, inherit);
            rule.Independent = Select<BattleActionConflict>(row, 3, rule.Independent, inherit);
            rule.ExistingMovement = Select<BattleExistingMovement>(row, 4, rule.ExistingMovement, inherit);
        }

        private void Value(int row, int col, string value) => GUI.Label(Cell(row, col, Tint(value)), Title(value), Center);

        internal static void Resolved(AbilityConflictRules rules)
        {
            if (rules.ActivationGroup == AbilityActivationGroup.Independent)
            {
                EditorGUILayout.HelpBox("独立请求不占待激活槽。使用时读取当前意图和动作的“独立能力”列。", MessageType.Info);
                return;
            }
            var phases = Enum.GetValues(typeof(AbilityPhase)).Cast<AbilityPhase>().Where(p => rules.TryGetAction(p, out _)).ToArray();
            var grid = Begin("阶段", phases.Length + 1);
            grid.Label(0, "待处理意图");
            for (int col = 0; col < 4; col++) grid.Value(0, col, rules.Intent[(BattleOperation)col].ToString());
            grid.Empty(0, 4);
            for (int i = 0; i < phases.Length; i++)
            {
                rules.TryGetAction(phases[i], out var action);
                grid.Label(i + 1, Title(phases[i].ToString()));
                for (int col = 0; col < 4; col++) grid.Value(i + 1, col, action.Incoming[(BattleOperation)col].ToString());
                grid.Value(i + 1, 4, action.ExistingMovement.ToString());
            }
        }

        private void Group(int start, int count, string name)
        {
            var rect = new Rect(_rect.x + _label + start * _width, _rect.y, count * _width - 1, 21);
            EditorGUI.DrawRect(rect, Header);
            GUI.Label(rect, name, Heading);
        }

        private bool Check(int row, int col, ref string[] keys, string key, string tooltip)
        {
            bool before = keys != null && Array.IndexOf(keys, key) >= 0;
            var rect = Cell(row, col, before ? Highlight : default);
            bool after = GUI.Toggle(rect, before, new GUIContent("", tooltip), GUIStyle.none);
            if (Event.current.type == EventType.Repaint)
            {
                var box = new Rect(Mathf.Floor(rect.center.x - 7), Mathf.Floor(rect.center.y - 8), 16, 16);
                EditorStyles.toggle.Draw(box, GUIContent.none, rect.Contains(Event.current.mousePosition), false, after, false);
            }
            if (before == after) return false;
            keys = after ? (keys ?? Array.Empty<string>()).Append(key).ToArray() : keys.Where(k => k != key).ToArray();
            return true;
        }

        internal static int Status(BattleRulesConfig rules, int selected)
        {
            var actions = rules.ActionRules.OrderBy(a => a.AbilityType).ToArray();
            int basic = actions.Count(a => a.AbilityType == nameof(AbilityType.BasicAttack));
            var tags = rules.StatusRules.SelectMany(s => s.BlockAbilityTags ?? Array.Empty<string>())
                .Distinct().OrderBy(t => t, StringComparer.Ordinal).ToArray();
            int start = Blocks.Length + tags.Length;
            var grid = new BattleRuleMatrix(rules.StatusRules.Length, start + actions.Length, true);
            GUI.Label(grid.Cell(-1, -1), "状态", Heading);
            grid.Group(0, Blocks.Length, "禁止操作");
            if (tags.Length > 0) grid.Group(Blocks.Length, tags.Length, "标签");
            grid.Group(start, basic, "打断普攻");
            grid.Group(start + basic, actions.Length - basic, "打断技能");
            for (int col = 0; col < grid._columns; col++)
            {
                bool isTag = col >= Blocks.Length && col < start;
                string name = col < Blocks.Length ? Blocks[col] : isTag ? tags[col - Blocks.Length] : actions[col - start].Phase;
                string title = name == "Holding" ? "按住" : Title(name);
                string tip = name;
                if (isTag && BattleTagRegistry.TryGet(name, out var tag))
                {
                    title = tag.DisplayName;
                    tip = name + "\n" + tag.Description;
                }
                if (title.Length > 3) title = title.Substring(0, 2) + "…";
                var rect = new Rect(grid._rect.x + grid._label + col * grid._width, grid._rect.y + 22,
                    grid._width - 1, grid._top - 23);
                EditorGUI.DrawRect(rect, col == grid._hoverColumn ? Highlight : Header);
                GUI.Label(rect, new GUIContent(string.Join("\n", title.ToCharArray()), tip), Center);
            }

            for (int i = 0; i < rules.StatusRules.Length; i++)
            {
                var row = rules.StatusRules[i];
                string name = Title(row.Status);
                var rect = grid.Cell(i, -1, selected == i ? Highlight : default);
                EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
                // 切换详情不应把配置标记为已修改。
                bool changed = GUI.changed;
                if (GUI.Button(rect, name, selected == i ? Heading : Center)) selected = i;
                GUI.changed = changed;
                for (int j = 0; j < Blocks.Length; j++)
                    if (grid.Check(i, j, ref row.Block, Blocks[j], $"{name} · 禁止{Title(Blocks[j])}")) selected = i;
                for (int j = 0; j < tags.Length; j++)
                    if (grid.Check(i, Blocks.Length + j, ref row.BlockAbilityTags, tags[j], $"{name} · 禁止 {tags[j]}")) selected = i;
                for (int j = 0; j < actions.Length; j++)
                {
                    var action = actions[j];
                    string key = action.AbilityType + "." + action.Phase;
                    string tip = $"{name} · 打断{Title(action.AbilityType)}{Title(action.Phase)}";
                    if (grid.Check(i, start + j, ref row.Interrupt, key, tip)) selected = i;
                }
            }
            return selected;
        }
    }
}
