using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Moba.Share.Data;
using UnityEditor;
using UnityEngine;
using static Moba.Editor.HeroEditorWindow;

namespace Moba.Editor
{
    public abstract class SkillObjectEditorWindow : EditorWindow
    {
        private long _writeTime;
        private readonly EditorColumns _columns = new();
        private (int Id, string Name)[] _items = Array.Empty<(int, string)>();
        private string _error;
        protected int Id;
        protected string Name;
        protected abstract IEnumerable<(int Id, string Name)> Items();
        protected abstract string FilePath { get; }
        protected abstract void LoadDraft(bool create);
        protected abstract void DrawDraft();
        protected abstract void DrawProperties();
        protected abstract void SaveDraft();

        protected void OnEnable()
        {
            minSize = new Vector2(960, 460);
            saveChangesMessage = "保存配置修改？";
            SelectItem(0);
        }

        protected void SelectItem(int id)
        {
            _columns.Reveal();
            if (id > 0 && id == Id && _writeTime != 0 && hasUnsavedChanges) return;
            LoadItem(id);
        }

        private void LoadItem(int id)
        {
            if (hasUnsavedChanges && !EditorUtility.DisplayDialog("切换配置", "放弃未保存的修改？", "放弃", "取消")) return;
            try
            {
                _items = Items().ToArray();
                if (id == 0) id = _items.FirstOrDefault().Id;
                bool create = id <= 0;
                Id = create ? checked(_items.LastOrDefault().Id + 1) : id;
                _references = Array.Empty<(int, string)>();
                LoadDraft(create);
                if (create) _columns.Reveal();
                _writeTime = create ? 0 : File.GetLastWriteTimeUtc(FilePath).Ticks;
                hasUnsavedChanges = false;
                _error = null;
                Repaint();
            }
            catch (Exception ex)
            {
                Id = 0;
                _error = ex.Message;
            }
        }

        public override void SaveChanges()
        {
            try
            {
                if (File.Exists(FilePath) ? File.GetLastWriteTimeUtc(FilePath).Ticks != _writeTime : _writeTime != 0)
                    throw new IOException("文件已存在或被其他程序修改，请重新打开。");
                SaveDraft();
                _writeTime = File.GetLastWriteTimeUtc(FilePath).Ticks;
                _error = null;
                base.SaveChanges();
                _items = Items().ToArray();
                _columns.Reveal();
            }
            catch (Exception ex) { _error = ex.Message; }
        }

        protected void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Label($"{Id}   {Name}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("新建", EditorStyles.toolbarButton))
                {
                    SelectItem(-1);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("重新加载", EditorStyles.toolbarButton))
                {
                    LoadItem(_writeTime == 0 ? 0 : Id);
                    GUIUtility.ExitGUI();
                }
                if (Id != 0 && GUILayout.Button("保存", EditorStyles.toolbarButton)) SaveChanges();
            }
            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);
            using var body = new EditorGUILayout.HorizontalScope();
            _columns.List(position.width, titleContent.text.Replace("编辑器", "") + " ID", DrawList);
            if (Id == 0) return;
            _columns.Main(DrawMain);
            _columns.Inspector(position.width, DrawInspector);
        }

        private void DrawList()
        {
            if (Id != 0 && _writeTime == 0) _columns.Item($"{Id}   {Name}  ·  新建", true);
            foreach (var item in _items)
            {
                bool selected = _writeTime != 0 && item.Id == Id;
                string label = selected ? $"{Id}   {Name}" + (hasUnsavedChanges ? " *" : "") : $"{item.Id}   {item.Name}";
                if (!_columns.Item(label, selected)) continue;
                LoadItem(item.Id);
                _columns.ResetContent();
                GUIUtility.ExitGUI();
            }
        }

        private void DrawMain()
        {
            EditorGUI.BeginChangeCheck();
            DrawDraft();
            if (EditorGUI.EndChangeCheck()) hasUnsavedChanges = true;
        }

        private void DrawInspector()
        {
            EditorGUI.BeginChangeCheck();
            using (new EditorGUI.DisabledScope(_writeTime != 0))
                Id = Math.Max(1, EditorGUILayout.IntField("ID", Id));
            Name = EditorGUILayout.TextField("名称", Name);
            DrawProperties();
            if (EditorGUI.EndChangeCheck()) hasUnsavedChanges = true;
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("引用此配置的技能", EditorStyles.boldLabel);
            if (_writeTime == 0) EditorGUILayout.LabelField("新配置保存后可在技能图中选择。");
            else if (_references.Length == 0) EditorGUILayout.LabelField("暂无引用", EditorStyles.miniLabel);
            else foreach (var skill in _references)
                if (GUILayout.Button($"{skill.Id}   {skill.Name}", EditorStyles.linkLabel)) AbilityEditorWindow.Open(skill.Id);
        }

        private (int Id, string Name)[] _references = Array.Empty<(int, string)>();

        protected void ReadReferences(Func<AbilityNodeConfig, bool> matches)
        {
            _references = AbilityConfigLoader.LoadAll(DataRoot).Values
                .Where(skill => skill.Graph?.Nodes?.Any(matches) == true)
                .Select(skill => (skill.Id, skill.Name)).ToArray();
        }
    }
}
