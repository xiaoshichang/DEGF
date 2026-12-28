using System;
using System.Collections.Generic;
using System.Linq;
using Moba.Share.Data;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Moba.Editor
{
    /// <summary>英雄绑定和技能编辑共用的选择器。搜索仅匹配 ID、名称和描述。</summary>
    internal sealed class AbilityPicker : PopupWindowContent
    {
        private const float RowHeight = 54;
        private readonly AbilityConfig[] _abilities;
        private readonly Action<int> _select;
        private readonly SearchField _search = new();
        private AbilityConfig[] _results;
        private string _query = "";
        private int _index;
        private Vector2 _scroll;

        private AbilityPicker(IEnumerable<AbilityConfig> abilities, int currentId, Action<int> select)
        {
            _abilities = _results = abilities.ToArray();
            _select = select;
            _index = Math.Max(0, Array.FindIndex(_abilities, a => a.Id == currentId));
        }

        internal static void Show(Rect anchor, IEnumerable<AbilityConfig> abilities, int currentId, Action<int> select)
            => UnityEditor.PopupWindow.Show(anchor, new AbilityPicker(abilities, currentId, select));

        public override Vector2 GetWindowSize() => new(460, 382);

        public override void OnOpen()
        {
            _search.SetFocus();
            RevealSelection();
        }

        // 允许间隔字符，例如“贯箭”匹配“贯阵神箭”。多个关键词可分别命中不同字段。
        private static bool Matches(string text, string term)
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
            _results = _abilities.Where(a => terms.All(term => Matches(a.Id.ToString(), term)
                || Matches(a.Name.ToUpperInvariant(), term) || Matches(a.Description.ToUpperInvariant(), term))).ToArray();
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
            GUI.Label(new Rect(8, 28, rect.width - 16, 20), $"搜索 ID、名称或描述    ·    {_results.Length} 个技能", EditorStyles.miniLabel);
            if (_results.Length == 0)
            {
                GUI.Label(new Rect(8, 65, rect.width - 16, 24), "没有匹配的技能", EditorStyles.centeredGreyMiniLabel);
                return;
            }
            var viewport = new Rect(0, 50, rect.width, rect.height - 54);
            var content = new Rect(0, 0, rect.width - 18, _results.Length * RowHeight);
            _scroll = GUI.BeginScrollView(viewport, _scroll, content);
            for (int i = 0; i < _results.Length; i++)
            {
                var ability = _results[i];
                var row = new Rect(0, i * RowHeight, content.width, RowHeight);
                if (i == _index)
                {
                    EditorGUI.DrawRect(row, new Color(0.2f, 0.53f, 0.9f, 0.28f));
                }
                GUI.Label(new Rect(10, row.y + 2, row.width - 20, 19), $"{ability.Id}   {ability.Name}", EditorStyles.boldLabel);
                GUI.Label(new Rect(10, row.y + 21, row.width - 20, 32), ability.Description, EditorStyles.wordWrappedMiniLabel);
                if (GUI.Button(row, new GUIContent("", ability.Description), GUIStyle.none))
                {
                    GUI.EndScrollView();
                    Choose(i);
                }
            }
            GUI.EndScrollView();
        }
    }
}
