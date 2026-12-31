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

        private static readonly GUIStyle Inherited = new(Center)
        {
            normal = { textColor = EditorGUIUtility.isProSkin ? new Color(.69f, .69f, .69f) : new Color(.36f, .36f, .36f) }
        };
        private static readonly GUIStyle Overridden = new(Heading)
        {
            normal = { textColor = EditorGUIUtility.isProSkin ? new Color(.52f, .84f, 1f) : new Color(.02f, .25f, .58f) }
        };

        private readonly Rect _rect;
        private readonly float _label, _width, _height, _top, _lastExtra;
        private readonly int _columns, _hoverRow, _hoverColumn;

        private BattleRuleMatrix(int rows, int columns, bool status, bool skill = false)
        {
            _columns = columns;
            _label = status ? 76 : 120;
            _height = status ? 23 : 27;
            _top = status ? 76 : 30;
            float height = _top + rows * _height;
            // 技能页的 existingMovement 比其他列名更长。
            int minWidth = skill ? 92 : status ? 30 : 58;
            _lastExtra = skill ? 34 : 0;
            _rect = GUILayoutUtility.GetRect(_label + columns * minWidth + _lastExtra, 10000, height, height);
            _width = Mathf.Floor(Mathf.Clamp((_rect.width - _label - _lastExtra) / columns, minWidth, skill ? 160 : status ? 42 : 106));
            var mouse = Event.current.mousePosition;
            _hoverRow = _hoverColumn = -1;
            if (_rect.Contains(mouse) && mouse.x < _rect.x + _label + columns * _width + _lastExtra)
            {
                if (mouse.y >= _rect.y + _top)
                {
                    _hoverRow = (int)((mouse.y - _rect.y - _top) / _height);
                }
                if (mouse.x >= _rect.x + _label)
                {
                    _hoverColumn = Math.Min(columns - 1, (int)((mouse.x - _rect.x - _label) / _width));
                }
            }
        }

        private Rect Cell(int row, int column, Color color = default)
        {
            var rect = new Rect(column < 0 ? _rect.x : _rect.x + _label + column * _width,
                row < 0 ? _rect.y : _rect.y + _top + row * _height,
                (column < 0 ? _label : _width + (column == _columns - 1 ? _lastExtra : 0)) - 1, (row < 0 ? _top : _height) - 1);
            if (Event.current.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(rect, row < 0 || column < 0 ? Header : new Color(0.5f, 0.5f, 0.5f, 0.06f));
                if (color.a > 0)
                {
                    EditorGUI.DrawRect(rect, color);
                }
                bool x = column >= 0 && column == _hoverColumn;
                bool y = row >= 0 && row == _hoverRow;
                if (x || y)
                {
                    EditorGUI.DrawRect(rect, Highlight);
                }
                if (x && y)
                {
                    EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 2, rect.width, 2), new Color(0.24f, 0.6f, 0.94f));
                }
            }
            return rect;
        }

        internal static BattleRuleMatrix Begin(string title, int rows, bool movement = true)
        {
            var grid = new BattleRuleMatrix(rows, movement ? 5 : 4, false);
            GUI.Label(grid.Cell(-1, -1), title, Heading);
            for (int i = 0; i < grid._columns; i++)
            {
                GUI.Label(grid.Cell(-1, i, i == 4 ? Highlight : default), Operations[i], Heading);
            }
            return grid;
        }

        internal void Label(int row, string title) => GUI.Label(Cell(row, -1), title, Center);

        internal bool SelectRow(int row, string title, bool selected)
        {
            var rect = Cell(row, -1, selected ? Highlight : default);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            bool changed = GUI.changed;
            bool clicked = GUI.Button(rect, title, selected ? Heading : Center);
            GUI.changed = changed;
            return clicked;
        }

        private void Empty(int row, int col) => GUI.Label(Cell(row, col),
            new GUIContent("—", "只有进入动作阶段时才处理已有移动，待处理意图不控制移动。"), EditorStyles.centeredGreyMiniLabel);

        private static string Effect<T>(int col, string value, string phase = null) where T : struct, Enum
        {
            if (typeof(T) == typeof(BattleExistingMovement))
            {
                return value switch
                {
                    nameof(BattleExistingMovement.Continue) => "允许沿已按住的方向继续移动。",
                    nameof(BattleExistingMovement.Suspend) => "暂停移动并保留方向。限制解除时，若摇杆仍按住则恢复移动。",
                    nameof(BattleExistingMovement.Clear) => "清除已有移动方向并停步。阶段结束后不会自动恢复原方向。",
                    _ => null
                };
            }

            string input = (BattleOperation)col switch
            {
                BattleOperation.Move => "摇杆起步",
                BattleOperation.BasicAttack => "新普攻",
                BattleOperation.Skill => "新独占技能",
                BattleOperation.Independent => "Independent 能力",
                _ => throw new ArgumentOutOfRangeException(nameof(col))
            };
            if (typeof(T) == typeof(BattleIntentConflict))
            {
                return value switch
                {
                    nameof(BattleIntentConflict.Keep) => $"{input}通过仲裁后，保留原来的待处理意图。",
                    nameof(BattleIntentConflict.Replace) => $"{input}通过仲裁后，替换原有的待处理意图。",
                    nameof(BattleIntentConflict.Clear) => $"{input}通过仲裁后，清除待处理意图。是否打断当前动作由动作规则决定。",
                    nameof(BattleIntentConflict.Reject) => $"拒绝{input}，保留原意图和当前动作。",
                    _ => null
                };
            }
            return value switch
            {
                nameof(BattleActionConflict.Allow) => $"允许{input}，该操作不会打断当前动作。",
                nameof(BattleActionConflict.Interrupt) when phase == nameof(AbilityPhase.Windup) =>
                    $"{input}通过仲裁后，打断前摇，本次施法不会提交。",
                nameof(BattleActionConflict.Interrupt) when phase == nameof(AbilityPhase.Recovery) =>
                    $"{input}通过仲裁后，提前结束后摇。已提交的技能效果保留。",
                nameof(BattleActionConflict.Interrupt) => $"{input}通过仲裁后，打断当前动作。",
                nameof(BattleActionConflict.Reject) => $"拒绝{input}，当前动作继续，原意图不变。",
                _ => null
            };
        }

        private static Color Tint(string value) => value switch
        {
            "Allow" or "Continue" or "Keep" => new Color(0.16f, 0.72f, 0.49f, 0.23f),
            "Replace" => new Color(0.22f, 0.56f, 0.95f, 0.24f),
            "Interrupt" or "Suspend" or "Clear" => new Color(0.94f, 0.59f, 0.13f, 0.24f),
            "Reject" => new Color(0.91f, 0.29f, 0.28f, 0.24f),
            _ => default
        };

        internal static string[] IntentChoices(BattleOperation operation) =>
            Enum.GetNames(typeof(BattleIntentConflict)).Where(name =>
                IntentRuleConfig.Supports(operation, Enum.Parse<BattleIntentConflict>(name))).ToArray();

        // 使用 Unity 的 Popup 保留键盘和菜单操作，只替换折叠时的绘制样式。
        private string Select<T>(int row, int col, string value) where T : struct, Enum
        {
            var choices = typeof(T) == typeof(BattleIntentConflict)
                ? IntentChoices((BattleOperation)col) : Enum.GetNames(typeof(T));
            int index = Array.IndexOf(choices, value);
            var rect = Cell(row, col, Tint(value));
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            int next = EditorGUI.Popup(rect, index, choices.Select(Title).ToArray(), Center);
            if (Event.current.type == EventType.Repaint && rect.Contains(Event.current.mousePosition))
            {
                string tip = Effect<T>(col, value);
                if (col == (int)BattleOperation.BasicAttack && value is "Replace" or "Interrupt")
                {
                    tip += "\n重复普攻同一目标时，保留原请求，不打断当前动作。";
                }
                GUI.Label(rect, new GUIContent("", tip), GUIStyle.none);
            }
            return next == index ? value : choices[next];
        }

        internal void Intent(int row, IntentRuleConfig rule)
        {
            rule.Move = Select<BattleIntentConflict>(row, 0, rule.Move);
            rule.BasicAttack = Select<BattleIntentConflict>(row, 1, rule.BasicAttack);
            rule.Skill = Select<BattleIntentConflict>(row, 2, rule.Skill);
            rule.Independent = Select<BattleIntentConflict>(row, 3, rule.Independent);
            if (_columns == 5)
            {
                Empty(row, 4);
            }
        }

        internal void Action(int row, ActionRuleConfig rule)
        {
            rule.Move = Select<BattleActionConflict>(row, 0, rule.Move);
            rule.BasicAttack = Select<BattleActionConflict>(row, 1, rule.BasicAttack);
            rule.Skill = Select<BattleActionConflict>(row, 2, rule.Skill);
            rule.Independent = Select<BattleActionConflict>(row, 3, rule.Independent);
            rule.ExistingMovement = Select<BattleExistingMovement>(row, 4, rule.ExistingMovement);
        }

        internal static BattleRuleMatrix BeginSkill(int rows)
        {
            var grid = new BattleRuleMatrix(rows, 5, false, true);
            GUI.Label(grid.Cell(-1, -1), new GUIContent("phase", nameof(AbilityPhase)), Heading);
            for (int i = 0; i < 4; ++i)
            {
                GUI.Label(grid.Cell(-1, i), new GUIContent(((BattleOperation)i).ToString(), Operations[i]), Heading);
            }
            GUI.Label(grid.Cell(-1, 4), new GUIContent("existingMovement", nameof(BattleExistingMovement)), Heading);
            grid.Empty(0, 4);
            return grid;
        }

        internal void SkillCell<T>(int row, int col, string value, bool overridden, Action<string> change,
            string phase = null, bool inactive = false) where T : struct, Enum
        {
            var rect = Cell(row, col, overridden ? Highlight : default);
            string tip;
            if (inactive)
            {
                tip = $"本技能当前没有{Title(phase)}阶段，此项不生效。" + (overridden ? "右键可清除覆盖。" : "");
            }
            else
            {
                string scope = phase == null ? "本技能等待执行时" : $"{phase}（{Title(phase)}）";
                tip = $"{scope}\n{Effect<T>(col, value, phase)}";
            }
            GUI.Label(rect, new GUIContent(value ?? "—", tip), overridden ? Overridden : Inherited);
            if (inactive && !overridden)
            {
                return;
            }

            EditorGUIUtility.AddCursorRect(rect, MouseCursor.Link);
            var ev = Event.current;
            if (ev.type != EventType.MouseDown || !rect.Contains(ev.mousePosition))
            {
                return;
            }
            if (ev.button == 1)
            {
                ev.Use();
                if (overridden)
                {
                    change(null);
                }
                return;
            }
            if (ev.button != 0 || inactive)
            {
                return;
            }

            var menu = new GenericMenu();
            foreach (string choice in Enum.GetNames(typeof(T)))
            {
                if (typeof(T) == typeof(BattleIntentConflict) &&
                    !IntentRuleConfig.Supports((BattleOperation)col, Enum.Parse<BattleIntentConflict>(choice)))
                {
                    continue;
                }
                menu.AddItem(new GUIContent(choice), overridden && value == choice, () => change(choice));
            }
            menu.ShowAsContext();
            ev.Use();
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
            if (before == after)
            {
                return false;
            }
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
            if (tags.Length > 0)
            {
                grid.Group(Blocks.Length, tags.Length, "标签");
            }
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
                if (title.Length > 3)
                {
                    title = title.Substring(0, 2) + "…";
                }
                var rect = new Rect(grid._rect.x + grid._label + col * grid._width, grid._rect.y + 22,
                    grid._width - 1, grid._top - 23);
                EditorGUI.DrawRect(rect, col == grid._hoverColumn ? Highlight : Header);
                GUI.Label(rect, new GUIContent(string.Join("\n", title.ToCharArray()), tip), Center);
            }

            for (int i = 0; i < rules.StatusRules.Length; i++)
            {
                var row = rules.StatusRules[i];
                string name = Title(row.Status);
                if (grid.SelectRow(i, name, selected == i)) selected = i;
                for (int j = 0; j < Blocks.Length; j++)
                {
                    if (grid.Check(i, j, ref row.Block, Blocks[j], $"{name} · 禁止{Title(Blocks[j])}"))
                    {
                        selected = i;
                    }
                }
                for (int j = 0; j < tags.Length; j++)
                {
                    if (grid.Check(i, Blocks.Length + j, ref row.BlockAbilityTags, tags[j], $"{name} · 禁止 {tags[j]}"))
                    {
                        selected = i;
                    }
                }
                for (int j = 0; j < actions.Length; j++)
                {
                    var action = actions[j];
                    string key = action.AbilityType + "." + action.Phase;
                    string tip = $"{name} · 打断{Title(action.AbilityType)}{Title(action.Phase)}";
                    if (grid.Check(i, start + j, ref row.Interrupt, key, tip))
                    {
                        selected = i;
                    }
                }
            }
            return selected;
        }
    }
}
