using System;
using System.Collections.Generic;
using System.Linq;
using Moba.Share.Data;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>英雄、技能和 Buff 编辑共用的选择器。搜索仅匹配 ID、名称和描述。</summary>
    internal sealed class AbilityPicker : SearchPicker<int>
    {
        private AbilityPicker(string kind, IEnumerable<(int Id, string Name, string Description)> items, int currentId, Action<int> select)
            : base(kind, "搜索 ID、名称或描述", items.Select(a => (a.Id, $"{a.Id}   {a.Name}", a.Description)), currentId, select) { }

        internal static void Show(Rect anchor, IEnumerable<AbilityConfig> abilities, int currentId, Action<int> select)
            => UnityEditor.PopupWindow.Show(anchor, new AbilityPicker("技能",
                abilities.Select(a => (a.Id, a.Name, a.Description)), currentId, select));

        internal static void Show(Rect anchor, IEnumerable<BuffConfig> buffs, int currentId, Action<int> select)
            => UnityEditor.PopupWindow.Show(anchor, new AbilityPicker("Buff",
                buffs.Select(b => (b.Id, b.Name, b.Passive ? "技能被动" : $"{b.Duration} 秒    {string.Join(" ", b.Tags ?? Array.Empty<string>())}")), currentId, select));
    }

    internal abstract class SearchPicker<T> : PopupWindowContent
    {
        private const float RowHeight = 54;
        private readonly (T Id, string Label, string Description)[] _items;
        private readonly string _kind, _hint;
        private readonly Action<T> _select;
        private readonly SearchField _search = new();
        private (T Id, string Label, string Description)[] _results;
        private string _query = "";
        private int _index;
        private Vector2 _scroll;

        protected SearchPicker(string kind, string hint, IEnumerable<(T Id, string Label, string Description)> items,
            T currentId, Action<T> select)
        {
            _kind = kind;
            _hint = hint;
            _items = _results = items.ToArray();
            _select = select;
            _index = Math.Max(0, Array.FindIndex(_items, item => EqualityComparer<T>.Default.Equals(item.Id, currentId)));
        }

        public override Vector2 GetWindowSize() => new(460, 382);

        public override void OnOpen()
        {
            _search.SetFocus();
            RevealSelection();
        }

        // 允许间隔字符，例如“贯箭”匹配“贯阵神箭”。多个关键词可分别命中不同字段。
        internal static bool Matches(string text, string term)
        {
            int start = 0;
            foreach (char ch in term)
            {
                int index = text.IndexOf(ch, start);
                if (index < 0)
                {
                    return false;
                }
                start = index + 1;
            }
            return true;
        }

        private void Filter(string query)
        {
            _query = query;
            var terms = query.ToUpperInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            _results = _items.Where(item => terms.All(term => Matches(item.Label.ToUpperInvariant(), term)
                || Matches(item.Description.ToUpperInvariant(), term))).ToArray();
            _index = 0;
            _scroll = Vector2.zero;
        }

        private void RevealSelection()
        {
            float bottom = (_index + 1) * RowHeight;
            _scroll.y = Mathf.Clamp(_scroll.y, bottom - (GetWindowSize().y - 54), _index * RowHeight);
        }

        private void Choose(int index)
        {
            editorWindow.Close();
            _select(_results[index].Id);
            GUIUtility.ExitGUI();
        }

        public override void OnGUI(Rect rect)
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    editorWindow.Close();
                    GUIUtility.ExitGUI();
                }
                if (_results.Length > 0 && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
                {
                    Choose(_index);
                }
                if (_results.Length > 0 && (e.keyCode == KeyCode.UpArrow || e.keyCode == KeyCode.DownArrow))
                {
                    _index = Mathf.Clamp(_index + (e.keyCode == KeyCode.UpArrow ? -1 : 1), 0, _results.Length - 1);
                    RevealSelection();
                    e.Use();
                }
            }

            string query = _search.OnGUI(new Rect(8, 7, rect.width - 16, 19), _query);
            if (query != _query)
            {
                Filter(query);
            }
            GUI.Label(new Rect(8, 28, rect.width - 16, 20), $"{_hint}    ·    {_results.Length} 个{_kind}", EditorStyles.miniLabel);
            if (_results.Length == 0)
            {
                GUI.Label(new Rect(8, 65, rect.width - 16, 24), $"没有匹配的{_kind}", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            var viewport = new Rect(0, 50, rect.width, rect.height - 54);
            var content = new Rect(0, 0, rect.width - 18, _results.Length * RowHeight);
            _scroll = GUI.BeginScrollView(viewport, _scroll, content);
            for (int i = 0; i < _results.Length; i++)
            {
                var item = _results[i];
                var row = new Rect(0, i * RowHeight, content.width, RowHeight);
                if (i == _index)
                {
                    EditorGUI.DrawRect(row, new Color(0.2f, 0.53f, 0.9f, 0.28f));
                }
                GUI.Label(new Rect(10, row.y + 2, row.width - 20, 19), item.Label, EditorStyles.boldLabel);
                GUI.Label(new Rect(10, row.y + 21, row.width - 20, 32), item.Description, EditorStyles.wordWrappedMiniLabel);
                if (GUI.Button(row, new GUIContent("", item.Label + "\n" + item.Description), GUIStyle.none))
                {
                    GUI.EndScrollView();
                    Choose(i);
                }
            }
            GUI.EndScrollView();
        }
    }

    // 每个窗口独立保留筛选和三栏滚动位置。选择和保存仍由窗口管理。
    internal sealed class EditorColumns
    {
        private Vector2 _list, _main, _inspector;
        private string _query = "";
        private string[] _terms = Array.Empty<string>();
        private int _visible;
        private bool _reveal;

        internal void ResetContent()
        {
            _main = _inspector = default;
            GUI.FocusControl(null);
        }

        internal void Reveal()
        {
            _query = "";
            _terms = Array.Empty<string>();
            _reveal = true;
            _main = _inspector = default;
        }

        internal void ResetInspector() => _inspector = default;

        internal void List(float width, string title, Action draw)
        {
            using var panel = new EditorGUILayout.VerticalScope(EditorStyles.helpBox,
                GUILayout.Width(Mathf.Clamp(width * .2f, 190, 260)), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            string query = EditorGUILayout.TextField(_query, EditorStyles.toolbarSearchField);
            if (query != _query)
            {
                _query = query;
                _terms = query.ToUpperInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                _list = default;
            }
            using var scroll = new EditorGUILayout.ScrollViewScope(_list);
            _list = scroll.scrollPosition;
            _visible = 0;
            draw();
            if (_visible == 0) EditorGUILayout.LabelField("没有匹配项", EditorStyles.centeredGreyMiniLabel);
            if (Event.current.type == EventType.Repaint) _reveal = false;
        }

        internal bool Item(string label, bool selected, string hint = null, Texture icon = null)
        {
            if (_terms.Length != 0)
            {
                string text = (label + " " + hint).ToUpperInvariant();
                foreach (string term in _terms)
                    if (!AbilityPicker.Matches(text, term)) return false;
            }
            ++_visible;
            float height = icon || label.Contains("\n") ? 44 : 30;
            var rect = GUILayoutUtility.GetRect(1, height, GUILayout.ExpandWidth(true));
            if (selected)
            {
                EditorGUI.DrawRect(rect, new Color(.19f, .49f, .76f, .32f));
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3, rect.height), new Color(.3f, .7f, 1));
                if (_reveal && Event.current.type == EventType.Repaint) GUI.ScrollTo(rect);
            }
            else if (rect.Contains(Event.current.mousePosition))
            {
                EditorGUI.DrawRect(rect, new Color(.5f, .5f, .5f, .14f));
            }
            if (icon) GUI.DrawTexture(new Rect(rect.x + 6, rect.y + 4, 36, 36), icon, ScaleMode.ScaleToFit);
            var textRect = rect;
            textRect.xMin += icon ? 46 : 8;
            GUI.Label(textRect, label, selected ? EditorStyles.boldLabel : EditorStyles.label);
            return GUI.Button(rect, new GUIContent("", string.IsNullOrEmpty(hint) ? label : label + "\n" + hint), GUIStyle.none) && !selected;
        }

        internal void Main(Action draw)
        {
            using var panel = new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            using var scroll = new EditorGUILayout.ScrollViewScope(_main);
            _main = scroll.scrollPosition;
            DrawFields(150, draw);
        }

        internal void Inspector(float width, Action draw)
        {
            using var panel = new EditorGUILayout.VerticalScope(EditorStyles.helpBox,
                GUILayout.Width(Mathf.Clamp(width * .31f, 310, 460)), GUILayout.ExpandHeight(true));
            EditorGUILayout.LabelField("Inspector", EditorStyles.boldLabel);
            using var scroll = new EditorGUILayout.ScrollViewScope(_inspector);
            _inspector = scroll.scrollPosition;
            DrawFields(120, draw);
        }

        private static void DrawFields(float labelWidth, Action draw)
        {
            float previous = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = labelWidth;
            try { draw(); }
            finally { EditorGUIUtility.labelWidth = previous; }
        }
    }
}
