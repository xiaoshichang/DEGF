using System;
using UnityEditor;
using UnityEngine;
using Entry = Moba.Tags.BattleTagDictionary.Entry;
using Node = Moba.Tags.BattleTagDictionary.Node;

namespace Moba.Editor
{
    internal sealed class BattleTagForm : PopupWindowContent
    {
        private readonly string _prefix;
        private readonly Node _existing;
        private readonly Action<Entry> _apply;
        private string _name, _displayName, _description, _error;
        private bool _focus = true;
        private Vector2 _scroll;

        internal BattleTagForm(string prefix, Node existing, Action<Entry> apply)
        {
            _prefix = prefix;
            _existing = existing;
            _apply = apply;
            _name = existing?.Definition.Name ?? "";
            _displayName = existing?.Definition.DisplayName ?? "";
            _description = existing?.Definition.Description ?? "";
        }

        public override Vector2 GetWindowSize() => new(450, 395);

        public override void OnGUI(Rect rect)
        {
            string title = _existing != null ? "修改本级名称" : _prefix.Length == 0 ? "新建根节点" : "添加子标签";
            using var panel = new EditorGUILayout.VerticalScope(new GUIStyle { padding = new RectOffset(12, 12, 10, 10) });
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            EditorGUILayout.Space(4);
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField("本级名称（大写字母开头，仅限英文字母和数字）");
            GUI.SetNextControlName("TagName");
            _name = EditorGUILayout.TextField(_name);
            EditorGUILayout.LabelField("完整路径    " + _prefix + _name,
                EditorStyles.wordWrappedMiniLabel, GUILayout.Height(32));
            _displayName = EditorGUILayout.TextField("显示名称", _displayName);
            EditorGUILayout.LabelField("详细说明", EditorStyles.boldLabel);
            _description = EditorGUILayout.TextArea(_description, new GUIStyle(EditorStyles.textArea) { wordWrap = true }, GUILayout.Height(94));
            if (EditorGUI.EndChangeCheck())
            {
                _error = null;
            }
            if (_focus)
            {
                EditorGUI.FocusTextInControl("TagName");
                _focus = false;
            }
            if (_error != null)
            {
                using var view = new EditorGUILayout.ScrollViewScope(_scroll, GUILayout.Height(66));
                _scroll = view.scrollPosition;
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }
            else if (_existing != null && _existing.Last > _existing.Id)
            {
                EditorGUILayout.HelpBox($"同步修改 {_existing.Last - _existing.Id} 个下级节点的路径。", MessageType.Info);
            }
            GUILayout.FlexibleSpace();
            using var row = new EditorGUILayout.HorizontalScope();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("取消", GUILayout.Width(72), GUILayout.Height(23)))
            {
                editorWindow.Close();
            }
            using var disabled = new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(_name) || string.IsNullOrWhiteSpace(_description));
            if (GUILayout.Button("应用", GUILayout.Width(84), GUILayout.Height(23)))
            {
                try
                {
                    _apply(new Entry { Name = _name, DisplayName = _displayName, Description = _description });
                }
                catch (Exception ex)
                {
                    _error = ex.Message;
                    return;
                }
                editorWindow.Close();
            }
        }
    }
}
